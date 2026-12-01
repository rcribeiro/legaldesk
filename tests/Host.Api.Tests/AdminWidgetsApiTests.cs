using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Json.Nodes;
using LegalDesk.Modules.TimeExpense.Domain;
using LegalDesk.Modules.TimeExpense.Infrastructure;
using LegalDesk.Platform.Dashboard.Contracts;
using LegalDesk.Platform.DataIssues.Contracts;
using LegalDesk.Platform.Identity.Contracts;
using LegalDesk.Platform.Migration.Contracts;
using LegalDesk.Platform.Tenancy;
using LegalDesk.Platform.Tenancy.Application;
using LegalDesk.TestSupport;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;

namespace LegalDesk.Host.Api.Tests;

/// <summary>
/// The billing-clerk and admin Widgets and the built-in Profile defaults (docs/specs/home-dashboard.md §4, §5; §8 Examples 1, 8,
/// 10, 13, 14; §7 at most two queries per Widget). Synthetic Tenant: Bruno (bruno.lawyer, Advogado) and Carla (no sign-in) are
/// Professionals; Fábio (fabio.billing) acts as Faturista; Ana (ana.admin) as Administrador.
/// </summary>
public sealed class AdminWidgetsApiTests(DatabaseFixture database)
{
    private const string UnbilledFilters = "f=billable:eq:true&f=billingStatus:in:Unbilled&f=onPreBill:eq:false";

    [Fact]
    public async Task Administrador_s_default_Home_Dashboard_has_the_migration_status_and_the_data_issues()
    {
        var s = await StartAsync("aw_default");
        await using var _ = s.Api;
        var ct = TestContext.Current.CancellationToken;

        // Example 1 (Ana).
        var layout = (await s.Admin.GetFromJsonAsync<JsonObject>("/api/dashboard", ct))!;
        Assert.True((bool)layout["isDefault"]!);
        Assert.Equal(["admin.migration-status:M", "admin.data-issues:M"], layout["widgets"]!.AsArray().Select(w => $"{w!["key"]}:{w["size"]}"));

        // Faturista's default is the unbilled time; Advogado's catalogue has no admin Widget.
        Assert.Equal(["time.unbilled:L"], (await s.Fabio.GetFromJsonAsync<JsonObject>("/api/dashboard", ct))!["widgets"]!.AsArray().Select(w => $"{w!["key"]}:{w["size"]}"));
        var lawyerCatalogue = (await s.Lawyer.GetFromJsonAsync<JsonArray>("/api/dashboard/catalogue", ct))!.Select(w => (string)w!["key"]!).ToList();
        Assert.DoesNotContain("admin.data-issues", lawyerCatalogue);
        Assert.DoesNotContain("admin.migration-status", lawyerCatalogue);
        Assert.DoesNotContain("time.unbilled", lawyerCatalogue);
    }

    [Fact]
    public async Task Unbilled_time_counts_billable_Unbilled_entries_off_any_Pre_bill_exactly_as_the_list_does()
    {
        QueryCounter.Start();
        var s = await StartAsync("aw_unbilled");
        await using var _ = s.Api;
        var ct = TestContext.Current.CancellationToken;
        var other = await ClientWithMatterAsync(s, "Outra Empresa Fictícia Ltda", "45723174000110", "Parecer Fictício", ct);
        await SeedEntriesAsync(s, other, ct);
        // A reviewer cut Carla's 1:30 to 1:00 of Billable Time (ADR-0053 §1): the Widget sums what will be billed.
        await using (var scope = s.Api.Services.CreateTenantScope(TenantOf(s)))
        {
            await scope.ServiceProvider.GetRequiredService<TimeExpenseDbContext>().TimeEntries.Where(e => e.MatterId == Guid.Parse(other))
                .ExecuteUpdateAsync(u => u.SetProperty(e => e.BillableMinutesSet, 60), ct);
        }

        // Example 8: every Professional's billable, Unbilled entries not on a Pre-bill, by Client, and the number of Matters.
        var unbilled = (await BatchAsync(s.Fabio, ct, new { key = "time.unbilled" }))["time.unbilled"];
        var data = unbilled["data"]!;
        Assert.Equal("minutes", (string)data["unit"]!);
        Assert.Equal(240m, (decimal)data["total"]!);
        Assert.Equal(3, (int)data["count"]!);
        Assert.Equal(["Empresa Fictícia Ltda:180", "Outra Empresa Fictícia Ltda:60"], data["categories"]!.AsArray().Select(c => $"{c!["label"]}:{(decimal)c["value"]!}"));
        Assert.Equal($"/time-entries?range=all&professionalId=all&{UnbilledFilters}", (string)unbilled["link"]!);

        // Scope parity: the list with the link's filters shows the same total to Fábio.
        var list = (await s.Fabio.GetFromJsonAsync<JsonObject>($"/api/time-entries?pageSize=1&{UnbilledFilters}", ct))!;
        Assert.Equal((270, 240), ((int)list["totals"]!["minutes"]!, (int)list["totals"]!["billableMinutes"]!));
        Assert.Equal(3, (int)list["total"]!);
        Assert.InRange(QueryCounter.Of("aw_unbilled", "time.unbilled"), 1, 2);

        // For Bruno (no view-all) it isn't offered; the rest of his batch still returns.
        var bruno = await BatchAsync(s.Lawyer, ct, new { key = "time.unbilled" }, new { key = "time.my-hours-by-matter" });
        Assert.Equal("widget-not-available", (string)bruno["time.unbilled"]["error"]!);
        Assert.Null(bruno["time.my-hours-by-matter"]["error"]);
    }

    [Fact]
    public async Task Unbilled_time_disappears_when_Faturista_loses_view_all_and_comes_back_in_place()
    {
        var s = await StartAsync("aw_lost");
        await using var _ = s.Api;
        var ct = TestContext.Current.CancellationToken;
        var category = (string)(await s.Admin.GetFromJsonAsync<JsonArray>("/api/professional-categories", ct))![0]!["id"]!;
        await ProfessionalAsync(s.Admin, category, "Fábio Fictício", "71428793860", "FF", "fabio.billing", ct); // so he also has "my hours"
        var saved = await JsonAsync(await s.Fabio.PutAsJsonAsync("/api/dashboard", new
        {
            version = 0,
            widgets = new object[] { new { key = "time.unbilled", size = "M" }, new { key = "time.my-hours-by-matter", size = "M" } },
        }, ct), ct);
        Assert.Equal(1, (int)saved["version"]!);

        // Example 10.
        await SetFaturistaPermissionsAsync(s, without: Permissions.TimeEntriesViewAll, ct);
        var narrowed = (await s.Fabio.GetFromJsonAsync<JsonObject>("/api/dashboard", ct))!;
        Assert.Equal(["time.my-hours-by-matter"], narrowed["widgets"]!.AsArray().Select(w => (string)w!["key"]!));
        Assert.Equal("widget-not-available", (string)(await BatchAsync(s.Fabio, ct, new { key = "time.unbilled" }))["time.unbilled"]["error"]!);

        await SetFaturistaPermissionsAsync(s, without: null, ct);
        var restored = (await s.Fabio.GetFromJsonAsync<JsonObject>("/api/dashboard", ct))!;
        Assert.Equal(["time.unbilled", "time.my-hours-by-matter"], restored["widgets"]!.AsArray().Select(w => (string)w!["key"]!));
    }

    [Fact]
    [ScopeParity("data-issues")]
    public async Task Data_issues_count_the_open_issues_by_kind_as_the_Data_Issues_list_does()
    {
        QueryCounter.Start();
        var s = await StartAsync("aw_issues");
        await using var _ = s.Api;
        var ct = TestContext.Current.CancellationToken;
        Guid[] accepted;
        await using (var scope = s.Api.Services.CreateTenantScope("aw_issues"))
        {
            var issues = scope.ServiceProvider.GetRequiredService<IDataIssues>();
            var persons = Enumerable.Range(0, 8).Select(_ => Guid.NewGuid()).ToArray();
            await issues.SyncMigrationIssuesAsync("person", persons, [
                .. persons.Take(5).Select((id, i) => new DataIssueInput("person", id, "invalid-cpf", $"p-{i}", "000")),
                new DataIssueInput("person", persons[5], "possible-duplicate-person", "p-5", null),
                new DataIssueInput("person", persons[6], "truncated-name", "p-6", null),
                new DataIssueInput("person", persons[7], "truncated-street", "p-7", null),
            ], ct);
            accepted = persons.Skip(3).Take(2).ToArray();
        }

        foreach (var issue in (await s.Admin.GetFromJsonAsync<JsonObject>("/api/data-issues?pageSize=100", ct))!["items"]!.AsArray()
            .Where(i => accepted.Contains(Guid.Parse((string)i!["issue"]!["recordId"]!))))
        {
            Assert.Equal(HttpStatusCode.NoContent, (await s.Admin.PostAsJsonAsync($"/api/data-issues/{issue!["issue"]!["id"]}/accept", new { reason = "Conferido" }, ct)).StatusCode);
        }

        // Example 13: 3 open invalid-cpf, 1 open possible duplicate, 2 accepted: 4 open in two bars; plus two truncated codes,
        // which share a wording on the Data Issues screen, in one bar.
        var widget = (await BatchAsync(s.Admin, ct, new { key = "admin.data-issues" }))["admin.data-issues"];
        var data = widget["data"]!;
        Assert.True((decimal)data["total"]! == 6m, widget.ToJsonString());
        Assert.Equal(["person:invalid-cpf:3", "person:truncated:2", "person:possible-duplicate-person:1"], data["categories"]!.AsArray().Select(c => $"{c!["key"]}:{(decimal)c["value"]!}"));
        var truncated = (string)data["categories"]![1]!["link"]!;
        Assert.Equal("/data-issues?entity=person&status=Open&f=code:startsWith:truncated-", truncated);
        Assert.Equal(2, (int)(await s.Admin.GetFromJsonAsync<JsonObject>($"/api{truncated}", ct))!["total"]!); // the link shows the bar's count
        Assert.Equal("/data-issues?entity=person&status=Open&code=invalid-cpf", (string)data["categories"]![0]!["link"]!);
        Assert.Equal("/data-issues?status=Open", (string)widget["link"]!);
        Assert.InRange(QueryCounter.Of("aw_issues", "admin.data-issues"), 1, 2);

        // Scope parity: the Dataset counts what the list counts, per kind and in total, for each status.
        await using var check = s.Api.Services.CreateTenantScope("aw_issues");
        var access = await AccessOfAsync(check.ServiceProvider, "ana.admin", "aw_issues", ct);
        var dataset = check.ServiceProvider.GetServices<IDataset>().Single(d => d.Key == "data-issues");
        foreach (var status in new[] { "Open", "Accepted" })
        {
            var list = (await s.Admin.GetFromJsonAsync<JsonObject>($"/api/data-issues?status={status}&pageSize=1", ct))!;
            var rows = await dataset.QueryAsync(new DatasetQuery([new("entity"), new("code")], [DatasetMeasure.Count], [new("status", [status])]), access, ct);
            Assert.Equal((int)list["total"]!, (int)rows.Rows.Sum(r => r.Measures[0]));
            Assert.Equal(
                list["counts"]!.AsArray().Select(c => $"{c!["entity"]}:{c["code"]}:{c["count"]}").Order(),
                rows.Rows.Select(r => $"{r.Dimensions[0].Key}:{r.Dimensions[1].Key}:{r.Measures[0]}").Order());
        }

        // Grouped by the day raised (all today) and by status.
        var byDay = await dataset.QueryAsync(new DatasetQuery([new("createdOn", DateGrain.Month), new("status")], [DatasetMeasure.Count]), access, ct);
        Assert.Equal(8m, byDay.Rows.Sum(r => r.Measures[0]));
        Assert.Equal(2, byDay.Rows.Count);

        // Bruno (Advogado) has no data-issues.manage: no rows, and the Widget isn't his.
        var lawyerAccess = await AccessOfAsync(check.ServiceProvider, "bruno.lawyer", "aw_issues", ct);
        Assert.Empty((await dataset.QueryAsync(new DatasetQuery([], [DatasetMeasure.Count]), lawyerAccess, ct)).Rows);
        Assert.Equal("widget-not-available", (string)(await BatchAsync(s.Lawyer, ct, new { key = "admin.data-issues" }))["admin.data-issues"]["error"]!);
    }

    [Fact]
    [ScopeParity("migration-runs")]
    public async Task Migration_status_shows_the_latest_scan_and_Pre_load_and_their_acceptance()
    {
        QueryCounter.Start();
        var s = await StartAsync("aw_migration");
        await using var _ = s.Api;
        var ct = TestContext.Current.CancellationToken;
        void Forget() => ((MemoryCache)s.Api.Services.GetRequiredService<IMemoryCache>()).Clear(); // results are cached for 60 s

        var empty = (await BatchAsync(s.Admin, ct, new { key = "admin.migration-status" }))["admin.migration-status"];
        Assert.Empty(empty["data"]!["runs"]!.AsArray());
        Assert.Equal("/migration-report", (string)empty["link"]!);

        // Example 14: a scan with problems, then a clean Pre-load not yet accepted.
        await RunAsync(s, MigrationRunKind.ReadinessScan, problems: 2, ct);
        var preload = await RunAsync(s, MigrationRunKind.PreLoad, problems: 0, ct);
        Forget();
        var before = QueryCounter.Of("aw_migration", "admin.migration-status");
        var runs = (await BatchAsync(s.Admin, ct, new { key = "admin.migration-status" }))["admin.migration-status"]["data"]!["runs"]!.AsArray();
        Assert.Equal(["readiness-scan:problems:5:2:1", "pre-load:ready-for-acceptance:5:0:1"],
            runs.Select(r => $"{r!["kind"]}:{r["status"]}:{r["migrated"]}:{r["leftBehind"]}:{r["warnings"]}"));
        Assert.Equal(2, QueryCounter.Of("aw_migration", "admin.migration-status") - before); // the runs, then three summaries

        // Accepted: with the name typed and when.
        await JsonAsync(await s.Admin.PostAsJsonAsync($"/api/migration/runs/{preload}/acceptance", new { name = "Ana Fictícia" }, ct), ct);
        Forget();
        var signed = (await BatchAsync(s.Admin, ct, new { key = "admin.migration-status" }))["admin.migration-status"]["data"]!["runs"]![1]!;
        Assert.Equal(("accepted", "Ana Fictícia"), ((string)signed["status"]!, (string)signed["acceptedBy"]!));
        Assert.NotNull((string?)signed["acceptedAt"]);

        // A newer Pre-load that left rows behind replaces it.
        await RunAsync(s, MigrationRunKind.PreLoad, problems: 1, ct);
        Forget();
        var latest = (await BatchAsync(s.Admin, ct, new { key = "admin.migration-status" }))["admin.migration-status"]["data"]!["runs"]![1]!;
        Assert.Equal(("problems", 1L), ((string)latest["status"]!, (long)latest["leftBehind"]!));

        // Scope parity: the Dataset has one row per run the report lists; Bruno sees none.
        await using var check = s.Api.Services.CreateTenantScope("aw_migration");
        var dataset = check.ServiceProvider.GetServices<IDataset>().Single(d => d.Key == "migration-runs");
        var report = (await s.Admin.GetFromJsonAsync<JsonObject>("/api/migration/report", ct))!;
        var all = await dataset.QueryAsync(new DatasetQuery([new("run")], [DatasetMeasure.Count]), await AccessOfAsync(check.ServiceProvider, "ana.admin", "aw_migration", ct), ct);
        Assert.Equal(report["runs"]!.AsArray().Select(r => (string)r!["id"]!).Order(), all.Rows.Select(r => r.Dimensions[0].Key).Order());
        Assert.Empty((await dataset.QueryAsync(new DatasetQuery([], [DatasetMeasure.Count]), await AccessOfAsync(check.ServiceProvider, "bruno.lawyer", "aw_migration", ct), ct)).Rows);
        Assert.Equal(HttpStatusCode.Forbidden, (await s.Lawyer.GetAsync("/api/migration/report", ct)).StatusCode);
    }

    [Fact]
    public async Task A_clean_Pre_load_is_ready_for_acceptance_only_when_the_report_would_let_it_be_signed()
    {
        var s = await StartAsync("aw_blocked");
        await using var _ = s.Api;
        var ct = TestContext.Current.CancellationToken;
        void Forget() => ((MemoryCache)s.Api.Services.GetRequiredService<IMemoryCache>()).Clear();
        async Task<Dictionary<string, string>> StatusesAsync()
        {
            Forget();
            return (await BatchAsync(s.Admin, ct, new { key = "admin.migration-status" }))["admin.migration-status"]["data"]!["runs"]!.AsArray()
                .ToDictionary(r => (string)r!["kind"]!, r => (string)r!["status"]!);
        }

        // (B) A newer Pre-load started and hasn't finished: the clean one can't be signed (run-in-progress).
        var clean = await RunAsync(s, MigrationRunKind.PreLoad, problems: 0, ct);
        Assert.Equal("ready-for-acceptance", (await StatusesAsync())["pre-load"]);
        await using (var scope = s.Api.Services.CreateTenantScope(TenantOf(s)))
        {
            await scope.ServiceProvider.GetRequiredService<IMigrationRunLog>().StartAsync(MigrationRunKind.PreLoad, ct);
        }

        Assert.Equal("run-in-progress", (await StatusesAsync())["pre-load"]);
        var report = (await s.Admin.GetFromJsonAsync<JsonObject>($"/api/migration/runs/{clean}", ct))!;
        Assert.Equal("run-in-progress", (string)report["acceptBlockedBy"]!);

        // (A) A Delta finished after it: the Pre-load's report is replaced (newer-run); the clean Delta can be signed.
        await RunAsync(s, MigrationRunKind.Delta, problems: 0, ct);
        var statuses = await StatusesAsync();
        Assert.Equal(("newer-run", "ready-for-acceptance"), (statuses["pre-load"], statuses["delta"]));
        Assert.Equal("newer-run", (string)(await s.Admin.GetFromJsonAsync<JsonObject>($"/api/migration/runs/{clean}", ct))!["acceptBlockedBy"]!);
    }

    /// <summary>
    /// Bruno: 2:00 and 1:00 billable Unbilled on two Matters of the first Client, 0:30 not billable, 0:45 billed, 0:15 on a
    /// Pre-bill; Carla: 1:30 billable Unbilled on the other Client's Matter. Unbilled: 4:30 on 3 Matters.
    /// </summary>
    private static async Task SeedEntriesAsync(Setup s, string otherMatter, CancellationToken ct)
    {
        var second = await MatterAsync(s, "Contencioso Fictício", ct);
        await RecordAsync(s, s.Bruno, s.MatterId, 120, true, ct);
        await RecordAsync(s, s.Bruno, second, 60, true, ct);
        await RecordAsync(s, s.Bruno, s.MatterId, 30, false, ct);
        var billed = await RecordAsync(s, s.Bruno, s.MatterId, 45, true, ct);
        var onPreBill = await RecordAsync(s, s.Bruno, second, 15, true, ct);
        await RecordAsync(s, s.Carla, otherMatter, 90, true, ct);

        await using var scope = s.Api.Services.CreateTenantScope(TenantOf(s));
        var db = scope.ServiceProvider.GetRequiredService<TimeExpenseDbContext>();
        foreach (var (id, status, preBill) in new[] { (billed, BillingStatus.Billed, false), (onPreBill, BillingStatus.Unbilled, true) })
        {
            var entry = await db.TimeEntries.SingleAsync(e => e.Id == Guid.Parse(id), ct);
            entry.ApplyLegacy(new TimeEntryData(entry.ProfessionalId, entry.MatterId, entry.ActivityTypeId, entry.WorkedOn, entry.WorkedMinutes, "Trabalho fictício", null, true),
                entry.ProfessionalId, status, false, preBill, DateTimeOffset.UtcNow);
        }

        await db.SaveChangesAsync(ct);
    }

    private static async Task<string> RecordAsync(Setup s, string professional, string matter, int minutes, bool billable, CancellationToken ct)
    {
        var id = (string)(await JsonAsync(await s.Admin.PostAsJsonAsync("/api/time-entries", new
        {
            professionalId = professional,
            matterId = matter,
            activityTypeId = s.ActivityTypeId,
            workedOn = "2026-11-24",
            minutes,
            narrative = "Trabalho fictício",
        }, ct), ct, HttpStatusCode.Created))["id"]!;
        if (!billable)
        {
            await BillingActions.NonBillableAsync(s.Admin, id, ct); // a billing action, never the Timesheet (ADR-0053 §7)
        }

        return id;
    }

    private static async Task<Guid> RunAsync(Setup s, string kind, int problems, CancellationToken ct)
    {
        var report = new PreloadReport();
        var client = report.For("client");
        client.AddRead(5 + problems);
        client.AddCreated(4);
        client.CountUpdated();
        client.Warning("branch-code", "c-1");
        for (var i = 0; i < problems; i++)
        {
            client.Problem("temporary-code", $"c-temp-{i}");
        }

        await using var scope = s.Api.Services.CreateTenantScope(TenantOf(s));
        var log = scope.ServiceProvider.GetRequiredService<IMigrationRunLog>();
        var id = await log.StartAsync(kind, ct);
        await log.FinishAsync(id, report, [new("branch-code", "spec:clients-matters")], ct);
        await Task.Delay(5, ct); // distinct start times
        return id;
    }

    private static async Task SetFaturistaPermissionsAsync(Setup s, string? without, CancellationToken ct)
    {
        var profile = (await s.Admin.GetFromJsonAsync<JsonArray>("/api/access/profiles", ct))!.Single(p => (string?)p!["builtInKey"] == BuiltInProfiles.BillingClerk)!;
        var permissions = new HashSet<string>(profile["permissions"]!.AsArray().Select(p => (string)p!)) { Permissions.TimeEntriesViewAll };
        if (without is not null)
        {
            permissions.Remove(without);
        }

        await JsonAsync(await s.Admin.PutAsJsonAsync($"/api/access/profiles/{(string)profile["id"]!}", new
        {
            version = (int)profile["version"]!,
            name = (string)profile["name"]!,
            description = (string?)profile["description"],
            isDefault = (bool)profile["isDefault"]!,
            permissions,
        }, ct), ct);
    }

    private static async Task<AccessSnapshot> AccessOfAsync(IServiceProvider services, string login, string tenant, CancellationToken ct) =>
        await services.GetRequiredService<IAccess>().OfAsync(
            new ClaimsPrincipal(new ClaimsIdentity(
                [new Claim(LegalDeskClaims.UserName, login), new Claim(LegalDeskClaims.Tenant, tenant), .. login == "ana.admin" ? [new Claim(LegalDeskClaims.Roles, "tenant-admin")] : Array.Empty<Claim>()],
                "test", LegalDeskClaims.UserName, LegalDeskClaims.Roles)), ct);

    private static async Task<Dictionary<string, JsonObject>> BatchAsync(HttpClient client, CancellationToken ct, params object[] widgets)
    {
        var response = await client.PostAsJsonAsync("/api/dashboard/data", new { widgets }, ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadAsStringAsync(ct)).Split('\n', StringSplitOptions.RemoveEmptyEntries)
            .Select(l => JsonNode.Parse(l)!.AsObject())
            .ToDictionary(l => (string)l["key"]!);
    }

    private static string TenantOf(Setup s) => s.Admin.DefaultRequestHeaders.GetValues("X-Test-Tenant").Single();

    private static async Task<string> MatterAsync(Setup s, string title, CancellationToken ct) =>
        (string)(await JsonAsync(await s.Admin.PostAsJsonAsync("/api/matters", new { clientId = s.ClientId, title, openedOn = "2024-01-02" }, ct), ct, HttpStatusCode.Created))["id"]!;

    private static async Task<string> ClientWithMatterAsync(Setup s, string name, string cnpj, string title, CancellationToken ct)
    {
        var client = await JsonAsync(await s.Admin.PostAsJsonAsync("/api/clients", new
        {
            person = new { kind = "Company", name, taxId = cnpj, addresses = new[] { new { street = "Rua Exemplo", municipalityCode = "3550308", main = true } } },
        }, ct), ct, HttpStatusCode.Created);
        return (string)(await JsonAsync(await s.Admin.PostAsJsonAsync("/api/matters", new { clientId = (string)client["id"]!, title, openedOn = "2024-01-02" }, ct), ct, HttpStatusCode.Created))["id"]!;
    }

    private static async Task<string> ProfessionalAsync(HttpClient admin, string category, string name, string cpf, string initials, string? login, CancellationToken ct)
    {
        var person = (string)(await JsonAsync(await admin.PostAsJsonAsync("/api/persons", new { kind = "Individual", name, taxId = cpf }, ct), ct, HttpStatusCode.Created))["id"]!;
        return (string)(await JsonAsync(await admin.PostAsJsonAsync("/api/professionals",
            new { personId = person, initials, startedOn = "2026-01-05", login, period = new { officeId = await StaffReferences.OfficeAsync(admin), practiceGroupId = await StaffReferences.PracticeGroupAsync(admin), categoryId = category, partner = false, dailyHours = 8m } }, ct), ct, HttpStatusCode.Created))["id"]!;
    }

    private sealed record Setup(
        WebApplicationFactory<Program> Api, HttpClient Admin, HttpClient Lawyer, HttpClient Fabio, string Bruno, string Carla, string ClientId, string MatterId, string ActivityTypeId);

    private async Task<Setup> StartAsync(string tenant)
    {
        var ct = TestContext.Current.CancellationToken;
        var api = new ApiFactory(database);
        await using (var scope = api.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<TenantProvisioner>().ProvisionAsync(tenant, $"Synthetic Firm {tenant}", ct);
        }

        var admin = api.CreateClient().As("ana.admin", tenant, "tenant-admin", "user");
        var lawyer = api.CreateClient().As("bruno.lawyer", tenant, "user");
        var fabio = api.CreateClient().As("fabio.billing", tenant, "user");
        var profiles = (await admin.GetFromJsonAsync<JsonArray>("/api/access/profiles", ct))!;
        var clerk = (string)profiles.Single(p => (string?)p!["builtInKey"] == BuiltInProfiles.BillingClerk)!["id"]!;
        await JsonAsync(await admin.PutAsJsonAsync("/api/access/users/fabio.billing/profiles", new { profileIds = new[] { clerk } }, ct), ct);

        var category = (string)(await JsonAsync(await admin.PostAsJsonAsync("/api/professional-categories", new { code = "ADV", name = "Advogado" }, ct), ct, HttpStatusCode.Created))["id"]!;
        var bruno = await ProfessionalAsync(admin, category, "Bruno Fictício", "39053344705", "BF", "bruno.lawyer", ct);
        var carla = await ProfessionalAsync(admin, category, "Carla Fictícia", "11144477735", "CF", null, ct);
        var client = await JsonAsync(await admin.PostAsJsonAsync("/api/clients", new
        {
            person = new { kind = "Company", name = "Empresa Fictícia Ltda", taxId = "11222333000181", addresses = new[] { new { street = "Rua Exemplo", municipalityCode = "3550308", main = true } } },
        }, ct), ct, HttpStatusCode.Created);
        var matter = await JsonAsync(await admin.PostAsJsonAsync("/api/matters", new { clientId = (string)client["id"]!, title = "Consultoria Fictícia", openedOn = "2024-01-02" }, ct), ct, HttpStatusCode.Created);
        var type = (string)(await JsonAsync(await admin.PostAsJsonAsync("/api/activity-types", new { name = "Pesquisa" }, ct), ct, HttpStatusCode.Created))["id"]!;
        return new Setup(api, admin, lawyer, fabio, bruno, carla, (string)client["id"]!, (string)matter["id"]!, type);
    }

    private static async Task<JsonObject> JsonAsync(HttpResponseMessage response, CancellationToken ct, HttpStatusCode expected = HttpStatusCode.OK)
    {
        var body = await response.Content.ReadAsStringAsync(ct);
        Assert.True(response.StatusCode == expected, $"{response.StatusCode}: {body}");
        return JsonNode.Parse(body)!.AsObject();
    }
}
