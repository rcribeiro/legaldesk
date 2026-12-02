using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using LegalDesk.Modules.Legal.Infrastructure;
using LegalDesk.Modules.TimeExpense.Domain;
using LegalDesk.Modules.TimeExpense.Infrastructure;
using LegalDesk.Platform.Dashboard.Contracts;
using LegalDesk.Platform.Identity.Contracts;
using LegalDesk.Platform.Tenancy;
using LegalDesk.TestSupport;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace LegalDesk.Host.Api.Tests;

/// <summary>Time Entries: the Tenant Settings they follow, who sees billing details, and the list's billable time and export (docs/specs/time-entries.md, ADR-0044, ADR-0053). Synthetic data only.</summary>
public sealed class TimeEntrySettingsApiTests(DatabaseFixture database) : TimeEntryApiTestBase(database)
{
    [Fact]
    public async Task Tenant_Admins_set_the_billing_increment_and_the_Complementary_Time_Client_whose_Matters_accept_future_days()
    {
        var s = await StartAsync("te_settings");
        await using var _ = s.Factory;
        var ct = TestContext.Current.CancellationToken;

        // Only a Tenant Admin reads or changes Tenant Settings; the defaults apply until one is set (ADR-0044).
        Assert.Equal(HttpStatusCode.Forbidden, (await s.Lawyer.GetAsync("/api/configuration/settings", ct)).StatusCode);
        var settings = await JsonAsync(await s.Admin.GetAsync("/api/configuration/settings", ct), ct);
        Assert.Equal(10, (int)settings["values"]!["timeExpense.billingIncrementMinutes"]!);
        Assert.Null(settings["values"]!["timeExpense.complementaryTimeClientId"]);
        var version = (int)settings["version"]!;

        await AssertProblemAsync(s.Admin.PutAsJsonAsync("/api/configuration/settings", Settings(version, increment: 0), ct), "out-of-range", ct);
        await AssertProblemAsync(s.Admin.PutAsJsonAsync("/api/configuration/settings", Settings(version, increment: 61), ct), "out-of-range", ct);
        await AssertProblemAsync(s.Admin.PutAsJsonAsync("/api/configuration/settings", Settings(version, clientId: Guid.NewGuid().ToString()), ct), "client-not-found", ct);
        // The Vacation Matter must be one of the Complementary Time Client's Matters.
        await AssertProblemAsync(s.Admin.PutAsJsonAsync("/api/configuration/settings", Settings(version, matterId: s.MatterId), ct), "vacation-matter-not-of-client", ct);
        Assert.Equal(HttpStatusCode.Forbidden, (await s.Lawyer.PutAsJsonAsync("/api/configuration/settings", Settings(version, increment: 6), ct)).StatusCode);

        // The firm's own Client, with a vacation Matter.
        var firm = await JsonAsync(await s.Admin.PostAsJsonAsync("/api/clients", new
        {
            person = new { kind = "Company", name = "Escritório Fictício (interno)", taxId = "11444777000161", addresses = new[] { new { street = "Rua Exemplo", municipalityCode = "3550308", main = true } } },
        }, ct), ct, HttpStatusCode.Created);
        var vacation = await JsonAsync(await s.Admin.PostAsJsonAsync("/api/matters", new { clientId = (string)firm["id"]!, title = "Férias", openedOn = "2024-01-02" }, ct), ct, HttpStatusCode.Created);

        var saved = await JsonAsync(await s.Admin.PutAsJsonAsync("/api/configuration/settings",
            Settings(version, increment: 6, clientId: (string)firm["id"]!, matterId: (string)vacation["id"]!), ct), ct);
        Assert.Equal(version + 1, (int)saved["version"]!);
        Assert.Equal(6, (int)saved["values"]!["timeExpense.billingIncrementMinutes"]!);
        // A change based on an older version is refused; the same values again publish nothing new.
        Assert.Equal(HttpStatusCode.Conflict, (await s.Admin.PutAsJsonAsync("/api/configuration/settings", Settings(version, increment: 5), ct)).StatusCode);
        var same = await JsonAsync(await s.Admin.PutAsJsonAsync("/api/configuration/settings", Settings(version + 1, increment: 6, clientId: (string)firm["id"]!, matterId: (string)vacation["id"]!), ct), ct);
        Assert.Equal(version + 1, (int)same["version"]!);

        // Every User reads what the Timesheet needs.
        var forScreen = await s.Lawyer.GetFromJsonAsync<JsonObject>("/api/time-entries/settings", ct);
        Assert.Equal((6, (string)firm["id"]!, (string)vacation["id"]!),
            ((int)forScreen!["incrementMinutes"]!, (string)forScreen["complementaryTimeClientId"]!, (string)forScreen["vacationMatterId"]!));

        // Time rounds up to the new increment: 7 minutes become 12.
        var entry = await JsonAsync(await s.Lawyer.PostAsJsonAsync("/api/time-entries", Entry(s, Today, 7, "Seis em seis"), ct), ct, HttpStatusCode.Created);
        Assert.Equal(12, (int)entry["minutes"]!);

        // Future days only on the Complementary Time Client's Matters (TimesheetFuturo.cs).
        var nextWeek = Today.AddDays(7);
        await JsonAsync(await s.Lawyer.PostAsJsonAsync("/api/time-entries", Entry(s, nextWeek, 480, "Férias programadas") with { matterId = (string)vacation["id"]! }, ct), ct, HttpStatusCode.Created);
        await AssertProblemAsync(s.Lawyer.PostAsJsonAsync("/api/time-entries", Entry(s, nextWeek, 60, "Futuro em cliente"), ct), "future-date", ct);

        // A null value sets a setting back to its default.
        var reset = await JsonAsync(await s.Admin.PutAsJsonAsync("/api/configuration/settings",
            new { basedOn = version + 1, values = new Dictionary<string, object?> { ["timeExpense.billingIncrementMinutes"] = null } }, ct), ct);
        Assert.Equal(10, (int)reset["values"]!["timeExpense.billingIncrementMinutes"]!);
        Assert.Equal((string)firm["id"]!, (string)reset["values"]!["timeExpense.complementaryTimeClientId"]!);
    }

    [Fact]
    public async Task Settings_change_only_through_the_settings_endpoint_or_an_explicit_rollback_and_every_change_is_audited()
    {
        var s = await StartAsync("te_settings_audit");
        await using var _ = s.Factory;
        var ct = TestContext.Current.CancellationToken;
        const string Increment = "timeExpense.billingIncrementMinutes";

        // v1: a configuration without settings (an empty draft published).
        var draft = await JsonAsync(await s.Admin.GetAsync("/api/configuration/draft", ct), ct);
        await JsonAsync(await s.Admin.PostAsJsonAsync("/api/configuration/draft/publish", new { revision = (int)draft["revision"]! }, ct), ct);
        // v2: the increment set to 6.
        await JsonAsync(await s.Admin.PutAsJsonAsync("/api/configuration/settings", Settings(1, increment: 6), ct), ct);

        // v3: a draft that drops the settings is published; the settings stay.
        draft = await JsonAsync(await s.Admin.GetAsync("/api/configuration/draft", ct), ct);
        await JsonAsync(await s.Admin.PutAsJsonAsync("/api/configuration/draft",
            new { revision = (int)draft["revision"]!, document = new { customFields = Array.Empty<object>(), layouts = Array.Empty<object>() } }, ct), ct);
        draft = await JsonAsync(await s.Admin.GetAsync("/api/configuration/draft", ct), ct);
        await JsonAsync(await s.Admin.PostAsJsonAsync("/api/configuration/draft/publish", new { revision = (int)draft["revision"]! }, ct), ct);
        Assert.Equal(6, (int)(await JsonAsync(await s.Admin.GetAsync("/api/configuration/settings", ct), ct))["values"]![Increment]!);

        // v4: rolling back to v1 keeps the settings; v5: with includeSettings it restores v1's (the default).
        await JsonAsync(await s.Admin.PostAsJsonAsync("/api/configuration/versions/1/rollback", new { }, ct), ct);
        Assert.Equal(6, (int)(await JsonAsync(await s.Admin.GetAsync("/api/configuration/settings", ct), ct))["values"]![Increment]!);
        await JsonAsync(await s.Admin.PostAsJsonAsync("/api/configuration/versions/1/rollback", new { includeSettings = true }, ct), ct);
        Assert.Equal(10, (int)(await JsonAsync(await s.Admin.GetAsync("/api/configuration/settings", ct), ct))["values"]![Increment]!);

        // The audit: v2 set 6, v5 set it back to the default; nothing else changed settings.
        var history = (await s.Admin.GetFromJsonAsync<JsonArray>("/api/configuration/settings/history", ct))!;
        Assert.Equal([(5, Increment, "6", (string?)null), (2, Increment, (string?)null, "6")],
            history.Select(h => ((int)h!["version"]!, (string)h["key"]!, (string?)h["before"], (string?)h["after"])));
        Assert.Equal(HttpStatusCode.Forbidden, (await s.Lawyer.GetAsync("/api/configuration/settings/history", ct)).StatusCode);
    }

    [Fact]
    public async Task A_stale_Vacation_Matter_is_a_warning_and_does_not_block_other_settings()
    {
        var s = await StartAsync("te_settings_stale");
        await using var _ = s.Factory;
        var ct = TestContext.Current.CancellationToken;

        await JsonAsync(await s.Admin.PutAsJsonAsync("/api/configuration/settings", Settings(0, clientId: s.ClientId, matterId: s.MatterId), ct), ct);

        // The Matter moves to another Client behind the settings' back (a damaged copy, a manual fix).
        var other = await JsonAsync(await s.Admin.PostAsJsonAsync("/api/clients", new
        {
            person = new { kind = "Company", name = "Outra Fictícia Ltda", taxId = "11444777000161", addresses = new[] { new { street = "Rua Exemplo", municipalityCode = "3550308", main = true } } },
        }, ct), ct, HttpStatusCode.Created);
        await using (var scope = s.Factory.Services.CreateTenantScope("te_settings_stale"))
        {
            await scope.ServiceProvider.GetRequiredService<LegalDbContext>().Matters.Where(m => m.Id == Guid.Parse(s.MatterId))
                .ExecuteUpdateAsync(u => u.SetProperty(m => m.ClientId, Guid.Parse((string)other["id"]!)), ct);
        }

        var settings = await JsonAsync(await s.Admin.GetAsync("/api/configuration/settings", ct), ct);
        Assert.Contains(settings["warnings"]!.AsArray(), w => (string)w!["code"]! == "vacation-matter-not-of-client");
        // Changing the increment isn't blocked by it.
        var saved = await JsonAsync(await s.Admin.PutAsJsonAsync("/api/configuration/settings", Settings((int)settings["version"]!, increment: 6), ct), ct);
        Assert.Equal(6, (int)saved["values"]!["timeExpense.billingIncrementMinutes"]!);
        // A future day on the Matter, now another Client's, is refused: it no longer belongs to the Complementary Time Client.
        await AssertProblemAsync(s.Lawyer.PostAsJsonAsync("/api/time-entries", Entry(s, Today.AddDays(3), 60, "Futuro"), ct), "future-date", ct);
    }

    [Fact]
    public async Task Billable_time_is_listed_filtered_sorted_totalled_and_exported_beside_worked_time() // Example 22
    {
        var s = await StartAsync("te_billable_time");
        await using var _ = s.Factory;
        var ct = TestContext.Current.CancellationToken;

        var cut = await JsonAsync(await s.Lawyer.PostAsJsonAsync("/api/time-entries", Entry(s, Today, 120, "Cortado"), ct), ct, HttpStatusCode.Created);
        var above = await JsonAsync(await s.Lawyer.PostAsJsonAsync("/api/time-entries", Entry(s, Today, 60, "Mínimo cobrado"), ct), ct, HttpStatusCode.Created);
        await JsonAsync(await s.Lawyer.PostAsJsonAsync("/api/time-entries", Entry(s, Today, 110, "Acompanha"), ct), ct, HttpStatusCode.Created);
        var notBillable = await JsonAsync(await s.Admin.PostAsJsonAsync("/api/time-entries", Entry(s, Today, 200, "Não cobrável"), ct), ct, HttpStatusCode.Created);
        await NonBillableAsync(s, (string)notBillable["id"]!, ct);
        Assert.Null(cut["billableMinutes"]); // Bruno doesn't see Billable Time (no view-billing)
        var seen = await JsonAsync(await s.Admin.GetAsync($"/api/time-entries/{(string)cut["id"]!}", ct), ct);
        Assert.Equal((120, false), ((int)seen["billableMinutes"]!, (bool)seen["billableMinutesSet"]!)); // follows the worked time

        // A reviewer's Billable Time (the billing action ships with the Billing Review): 120 cut to 90, 60 raised to 150.
        await using (var scope = s.Factory.Services.CreateTenantScope("te_billable_time"))
        {
            var db = scope.ServiceProvider.GetRequiredService<TimeExpenseDbContext>();
            await db.TimeEntries.Where(e => e.Id == Guid.Parse((string)cut["id"]!)).ExecuteUpdateAsync(u => u.SetProperty(e => e.BillableMinutesSet, 90), ct);
            await db.TimeEntries.Where(e => e.Id == Guid.Parse((string)above["id"]!)).ExecuteUpdateAsync(u => u.SetProperty(e => e.BillableMinutesSet, 150), ct);
        }

        var day = $"from={Today:yyyy-MM-dd}&to={Today:yyyy-MM-dd}";
        var all = await s.Admin.GetFromJsonAsync<JsonObject>($"/api/time-entries?{day}&sort=-billableMinutes", ct);
        // Worked Time of every entry; Billable Time of the billable ones (the non-billable 200 counts for neither billing total).
        Assert.Equal((490, 90 + 150 + 110), ((int)all!["totals"]!["minutes"]!, (int)all["totals"]!["billableMinutes"]!));
        Assert.Equal(["Não cobrável:200", "Mínimo cobrado:150", "Acompanha:110", "Cortado:90"],
            all["items"]!.AsArray().Select(e => $"{(string)e!["narrative"]!}:{(int)e["billableMinutes"]!}"));
        Assert.True((bool)all["items"]![1]!["billableMinutesSet"]!);

        var over = await s.Admin.GetFromJsonAsync<JsonObject>($"/api/time-entries?{day}&f=billableMinutes:gt:100&f=billable:eq:true", ct);
        Assert.Equal(["Acompanha", "Mínimo cobrado"], over!["items"]!.AsArray().Select(e => (string)e!["narrative"]!).Order(StringComparer.Ordinal));

        // A worker's correction of the worked time doesn't move a set Billable Time.
        cut = await JsonAsync(await s.Lawyer.GetAsync($"/api/time-entries/{(string)cut["id"]!}", ct), ct);
        cut = await JsonAsync(await s.Lawyer.PutAsJsonAsync($"/api/time-entries/{(string)cut["id"]!}", Entry(s, Today, 130, "Cortado") with { version = (int)cut["version"]! }, ct), ct);
        cut = await JsonAsync(await s.Admin.GetAsync($"/api/time-entries/{(string)cut["id"]!}", ct), ct);
        Assert.Equal((130, 90), ((int)cut["minutes"]!, (int)cut["billableMinutes"]!));

        var csv = await s.Admin.ExportStringAsync("time-entries", day, ct);
        var lines = csv.Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
        var headers = lines[0].TrimStart('\uFEFF').Split(';').Select(h => h.Trim('"')).ToList();
        int Column(string key) => headers.FindIndex(h => h == ExportClient.Default.Header(key));
        Assert.True(Column("minutes") >= 0 && Column("billable_minutes") >= 0, lines[0]);
        var cutRow = lines.Single(l => l.Contains("Cortado", StringComparison.Ordinal)).Split(';');
        Assert.Equal(("130", "90"), (cutRow[Column("minutes")].Trim('"'), cutRow[Column("billable_minutes")].Trim('"')));

    }

    [Fact]
    public async Task Billing_details_are_hidden_on_the_server_from_a_lawyer_until_a_Profile_shows_them()
    {
        var s = await StartAsync("te_billable_hidden");
        await using var _ = s.Factory;
        var ct = TestContext.Current.CancellationToken;
        var day = $"from={Today:yyyy-MM-dd}&to={Today:yyyy-MM-dd}";
        var entry = await JsonAsync(await s.Lawyer.PostAsJsonAsync("/api/time-entries", Entry(s, Today, 120, "Cortado"), ct), ct, HttpStatusCode.Created);
        await using (var scope = s.Factory.Services.CreateTenantScope("te_billable_hidden"))
        {
            await scope.ServiceProvider.GetRequiredService<TimeExpenseDbContext>().TimeEntries.Where(e => e.Id == Guid.Parse((string)entry["id"]!))
                .ExecuteUpdateAsync(u => u.SetProperty(e => e.BillableMinutesSet, 90), ct);
        }

        // Bruno (Advogado: no view-billing) gets no billing detail anywhere, only the plain billable flag
        // (docs/specs/access-by-permission.md §3.3, example 8).
        Assert.Null(entry["billableMinutes"]);
        var mine = await JsonAsync(await s.Lawyer.GetAsync($"/api/time-entries/{(string)entry["id"]!}", ct), ct);
        Assert.Equal((120, null, null), ((int)mine["minutes"]!, (int?)mine["billableMinutes"], (bool?)mine["billableMinutesSet"]));
        Assert.True((bool)mine["billable"]!);
        Assert.Equal((null, null, null, null), ((string?)mine["billingStatus"], (bool?)mine["onPreBill"], (bool?)mine["reviewed"], mine["billedAs"]?.ToJsonString()));
        var list = await JsonAsync(await s.Lawyer.GetAsync($"/api/time-entries?{day}", ct), ct);
        Assert.Equal((120, null), ((int)list["totals"]!["minutes"]!, (int?)list["totals"]!["billableMinutes"]));
        Assert.Null(list["items"]![0]!["billableMinutes"]);
        foreach (var query in new[] { "f=billableMinutes:gt:60", "sort=-billableMinutes", "f=billingStatus:in:Billed", "sort=billingStatus", "f=onPreBill:eq:true" })
        {
            var refused = await s.Lawyer.GetAsync($"/api/time-entries?{day}&{query}", ct);
            Assert.Equal(HttpStatusCode.UnprocessableEntity, refused.StatusCode);
            Assert.Contains("\"field-not-permitted\"", await refused.Content.ReadAsStringAsync(ct), StringComparison.Ordinal);
        }

        var export = await s.Lawyer.PostAsJsonAsync("/api/exports", new { list = "time-entries", query = $"{day}&sort=-billableMinutes" }, ct);
        Assert.NotEqual(HttpStatusCode.Created, export.StatusCode);
        Assert.Contains("\"field-not-permitted\"", await export.Content.ReadAsStringAsync(ct), StringComparison.Ordinal);
        var csv = await s.Lawyer.ExportStringAsync("time-entries", day, ct);
        Assert.DoesNotContain(ExportClient.H("billable_minutes"), csv.Split("\r\n")[0], StringComparison.Ordinal);
        Assert.DoesNotContain(ExportClient.H("billing_status"), csv.Split("\r\n")[0], StringComparison.Ordinal);

        async Task<DatasetResult> MeasureAsync(params string[] permissions)
        {
            await using var scope = s.Factory.Services.CreateTenantScope("te_billable_hidden");
            var dataset = scope.ServiceProvider.GetServices<IDataset>().Single(d => d.Key == "time-entries");
            var access = new AccessSnapshot("bruno.lawyer", null, [], new HashSet<string>([Permissions.TimeEntriesRecord, .. permissions]), false);
            return await dataset.QueryAsync(new DatasetQuery([], [DatasetMeasure.Sum("billableMinutes")]), access, ct);
        }

        await Assert.ThrowsAsync<DatasetQueryException>(() => MeasureAsync());

        // A Profile with view-own-billable-time: Bruno sees the Billable Time of his own entries, nothing else of billing
        // (no filter, sort, total, export column or chart by it). The Administrator's entry stays without it.
        async Task GiveAsync(params string[] permissions)
        {
            var created = await JsonAsync(await s.Admin.PostAsJsonAsync("/api/access/profiles",
                new { name = $"Teste {string.Join('+', permissions)}", permissions = permissions.Prepend(Permissions.TimeEntriesRecord).ToArray() }, ct), ct, HttpStatusCode.Created);
            await JsonAsync(await s.Admin.PutAsJsonAsync("/api/access/users/bruno.lawyer/profiles",
                new { version = await WorkGroupTeam.VersionAsync(s.Admin, "bruno.lawyer", ct), profileIds = new[] { (string)created["id"]! } }, ct), ct);
        }

        await GiveAsync(Permissions.TimeEntriesViewOwnBillableTime);
        mine = await JsonAsync(await s.Lawyer.GetAsync($"/api/time-entries/{(string)entry["id"]!}", ct), ct);
        Assert.Equal((90, true, null), ((int)mine["billableMinutes"]!, (bool)mine["billableMinutesSet"]!, (string?)mine["billingStatus"]));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await s.Lawyer.GetAsync($"/api/time-entries?{day}&sort=-billableMinutes", ct)).StatusCode);
        Assert.Null((await JsonAsync(await s.Lawyer.GetAsync($"/api/time-entries?{day}", ct), ct))["totals"]!["billableMinutes"]);
        await Assert.ThrowsAsync<DatasetQueryException>(() => MeasureAsync(Permissions.TimeEntriesViewOwnBillableTime));

        // A Profile with view-billing: he sees, filters, sorts and exports every billing detail, and the Dataset answers.
        await GiveAsync(Permissions.TimeEntriesViewBilling);
        mine = await JsonAsync(await s.Lawyer.GetAsync($"/api/time-entries/{(string)entry["id"]!}", ct), ct);
        Assert.Equal("Unbilled", (string?)mine["billingStatus"]);
        Assert.Equal((90, true), ((int)mine["billableMinutes"]!, (bool)mine["billableMinutesSet"]!));
        list = await JsonAsync(await s.Lawyer.GetAsync($"/api/time-entries?{day}&f=billableMinutes:gt:60&sort=-billableMinutes", ct), ct);
        Assert.Equal((1, 90), ((int)list["total"]!, (int)list["totals"]!["billableMinutes"]!));
        Assert.Contains(ExportClient.H("billable_minutes"), (await s.Lawyer.ExportStringAsync("time-entries", day, ct)).Split("\r\n")[0], StringComparison.Ordinal);
        Assert.Equal(90m, (await MeasureAsync(Permissions.TimeEntriesViewBilling)).Rows.Sum(r => r.Measures[0]));
    }

    [Fact]
    public async Task The_export_holds_every_entry_once_in_the_list_order_across_pages()
    {
        var s = await StartAsync("te_export_pages");
        await using var _ = s.Factory;
        var ct = TestContext.Current.CancellationToken;

        // More than one page (ListPages.Size), written straight to the table: the export reads one ordered query, never OFFSET pages.
        const int Count = 2_150;
        await using (var scope = s.Factory.Services.CreateTenantScope("te_export_pages"))
        {
            var db = scope.ServiceProvider.GetRequiredService<TimeExpenseDbContext>();
            var now = DateTimeOffset.UtcNow;
            for (var i = 0; i < Count; i++)
            {
                db.TimeEntries.Add(TimeEntry.Create(new TimeEntryData(
                    Guid.Parse(s.Bruno), Guid.Parse(s.MatterId), Guid.Parse(s.ActivityTypeId), new DateOnly(2025, 1, 1).AddDays(i % 300), 10 + i % 7,
                    $"Entrada sintética {i:D5}", null, true), "test", now));
            }

            await db.SaveChangesAsync(ct);
        }

        var csv = await s.Admin.ExportStringAsync("time-entries", "sort=minutes,-workedOn", ct);
        var lines = csv.Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
        var rows = lines.Skip(1).ToList();
        Assert.Equal(Count, rows.Count);
        Assert.Equal(Count, rows.Distinct(StringComparer.Ordinal).Count());
        var column = Array.FindIndex(lines[0].TrimStart('\uFEFF').Split(';'), h => h.Trim('"') == ExportClient.Default.Header("minutes")); // by name, not position
        Assert.True(column >= 0, lines[0]);
        var minutes = rows.Select(r => int.Parse(r.Split(';')[column].Trim('"'), System.Globalization.CultureInfo.InvariantCulture)).ToList();
        Assert.Equal(minutes.Order().ToList(), minutes);
        Assert.Contains("Bruno Fictício", rows[^1], StringComparison.Ordinal); // every page is described, the last one too
    }
}
