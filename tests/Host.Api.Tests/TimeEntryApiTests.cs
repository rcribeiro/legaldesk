using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using LegalDesk.Modules.Legal.Domain;
using LegalDesk.Modules.Legal.Infrastructure;
using LegalDesk.Modules.TimeExpense.Domain;
using LegalDesk.Modules.TimeExpense.Infrastructure;
using LegalDesk.Platform.Dashboard.Contracts;
using LegalDesk.Platform.Identity.Contracts;
using LegalDesk.Platform.Tenancy;
using LegalDesk.Platform.Tenancy.Application;
using LegalDesk.TestSupport;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace LegalDesk.Host.Api.Tests;

/// <summary>Time Entries and Activity Types (docs/specs/time-entries.md, ADR-0034). Synthetic data only.</summary>
public sealed class TimeEntryApiTests(DatabaseFixture database)
{
    /// <summary>Noon of the real day in Brasília, frozen for the whole run, so no test straddles midnight.</summary>
    private static readonly DateTimeOffset Noon = new(
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo")).DateTime).ToDateTime(new TimeOnly(12, 0)),
        TimeSpan.FromHours(-3));

    private static readonly DateOnly Today = DateOnly.FromDateTime(Noon.DateTime);

    /// <summary>The server's clock in these tests: always <see cref="Noon"/>.</summary>
    private sealed class FixedClock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => Noon.ToUniversalTime();
    }

    [Fact]
    public async Task Activity_types_are_a_Tenant_Admin_list_with_unique_names()
    {
        var s = await StartAsync("te_types");
        await using var _ = s.Factory;
        var ct = TestContext.Current.CancellationToken;

        Assert.Equal(HttpStatusCode.Forbidden, (await s.Lawyer.PostAsJsonAsync("/api/activity-types", new { name = "Audiência" }, ct)).StatusCode);
        var hearing = await JsonAsync(await s.Admin.PostAsJsonAsync("/api/activity-types", new { name = "Audiência" }, ct), ct, HttpStatusCode.Created);
        await AssertProblemAsync(s.Admin.PostAsJsonAsync("/api/activity-types", new { name = "audiência" }, ct), "duplicate-name", ct);
        await AssertProblemAsync(s.Admin.PostAsJsonAsync("/api/activity-types", new { name = " " }, ct), "required", ct);

        var id = (string)hearing["id"]!;
        var off = await JsonAsync(await s.Admin.PutAsJsonAsync($"/api/activity-types/{id}", new { version = (int)hearing["version"]!, name = "Audiência", active = false }, ct), ct);
        Assert.False((bool)off["active"]!);
        Assert.Equal(HttpStatusCode.Conflict, (await s.Admin.PutAsJsonAsync($"/api/activity-types/{id}", new { version = (int)hearing["version"]!, name = "X" }, ct)).StatusCode);
        Assert.DoesNotContain((await s.Lawyer.GetFromJsonAsync<JsonArray>("/api/activity-types?active=true", ct))!, t => (string)t!["id"]! == id);
    }

    [Fact]
    public async Task A_User_records_their_own_time_rounded_up_to_the_billing_increment_and_sees_the_totals()
    {
        var s = await StartAsync("te_record");
        await using var _ = s.Factory;
        var ct = TestContext.Current.CancellationToken;

        var yesterday = Today.AddDays(-1);
        var created = await JsonAsync(await s.Lawyer.PostAsJsonAsync("/api/time-entries", Entry(s, yesterday, 65, "Análise do contrato fictício"), ct), ct, HttpStatusCode.Created);
        Assert.Equal(70, (int)created["minutes"]!); // 65 minutes, rounded up to the 10-minute increment (RN-200)
        Assert.Equal(s.Bruno, (string)created["professional"]!["id"]!);
        // How it is billed isn't shown to a lawyer (time-entries.view-billing, access-by-permission §3.3); the Administrator sees it.
        Assert.Equal((null, null), (created["billedAs"]?.ToJsonString(), (string?)created["billingStatus"]));
        var asAdmin = await JsonAsync(await s.Admin.GetAsync($"/api/time-entries/{(string)created["id"]!}", ct), ct);
        Assert.Equal(s.Bruno, (string)asAdmin["billedAs"]!["id"]!); // billed as the worker
        Assert.Equal("Unbilled", (string)asAdmin["billingStatus"]!);
        Assert.False((bool)created["locked"]!);
        Assert.Equal("Consultoria Fictícia", (string)created["matter"]!["title"]!);

        // Marking time non-billable is a billing action (ADR-0053 §7): the Tenant Admin does it.
        var meeting = await JsonAsync(await s.Admin.PostAsJsonAsync("/api/time-entries", Entry(s, yesterday, 30, "Reunião"), ct), ct, HttpStatusCode.Created);
        await NonBillableAsync(s, (string)meeting["id"]!, ct);
        await JsonAsync(await s.Lawyer.PostAsJsonAsync("/api/time-entries", Entry(s, Today, 60, "Petição"), ct), ct, HttpStatusCode.Created);

        var week = await s.Lawyer.GetFromJsonAsync<JsonObject>($"/api/time-entries?from={Today.AddDays(-6):yyyy-MM-dd}&to={Today:yyyy-MM-dd}", ct);
        Assert.Equal(3, (int)week!["total"]!);
        // Billable Time of billable entries: only for Profiles that see it (docs/specs/time-review-by-matter.md §3.2 rule 7).
        Assert.Equal((160, null), ((int)week["totals"]!["minutes"]!, (int?)week["totals"]!["billableMinutes"]));
        var all = await s.Admin.GetFromJsonAsync<JsonObject>($"/api/time-entries?from={Today.AddDays(-6):yyyy-MM-dd}&to={Today:yyyy-MM-dd}&professionalId={s.Bruno}", ct);
        Assert.Equal(130, (int)all!["totals"]!["billableMinutes"]!);
        Assert.Equal(
            [($"{yesterday:yyyy-MM-dd}", 100), ($"{Today:yyyy-MM-dd}", 60)],
            week["days"]!.AsArray().Select(d => ((string)d!["date"]!, (int)d["minutes"]!)));
        Assert.Equal($"{Today:yyyy-MM-dd}", (string)week["items"]![0]!["workedOn"]!); // newest first

        // The settings the screen needs to enter durations (ADR-0034).
        var settings = await s.Lawyer.GetFromJsonAsync<JsonObject>("/api/time-entries/settings", ct);
        Assert.Equal((10, "HM"), ((int)settings!["incrementMinutes"]!, (string)settings["display"]!));
    }

    [Fact]
    public async Task A_User_records_and_sees_only_their_own_Professionals_time_and_a_Tenant_Admin_anyones()
    {
        var s = await StartAsync("te_who");
        await using var _ = s.Factory;
        var ct = TestContext.Current.CancellationToken;

        var forCarla = Entry(s, Today, 60, "Pesquisa") with { professionalId = s.Carla };
        var refused = await s.Lawyer.PostAsJsonAsync("/api/time-entries", forCarla, ct);
        Assert.Equal(HttpStatusCode.Forbidden, refused.StatusCode);
        Assert.Contains("not-your-professional", await refused.Content.ReadAsStringAsync(ct), StringComparison.Ordinal);

        var carlas = await JsonAsync(await s.Admin.PostAsJsonAsync("/api/time-entries", forCarla, ct), ct, HttpStatusCode.Created);
        await JsonAsync(await s.Lawyer.PostAsJsonAsync("/api/time-entries", Entry(s, Today, 30, "Própria"), ct), ct, HttpStatusCode.Created);

        // A User without a Professional records nothing and sees nothing.
        var nobody = s.Factory.CreateClient().As("carla.semlogin", "te_who", "user");
        Assert.Equal(HttpStatusCode.Forbidden, (await nobody.PostAsJsonAsync("/api/time-entries", Entry(s, Today, 30, "X"), ct)).StatusCode);
        Assert.Equal(0, (int)(await nobody.GetFromJsonAsync<JsonObject>("/api/time-entries", ct))!["total"]!);

        // The lawyer sees only Bruno's entry, even when asking for Carla's; another's entry reads as not found.
        Assert.Equal(1, (int)(await s.Lawyer.GetFromJsonAsync<JsonObject>("/api/time-entries", ct))!["total"]!);
        Assert.Equal(0, (int)(await s.Lawyer.GetFromJsonAsync<JsonObject>($"/api/time-entries?professionalId={s.Carla}", ct))!["total"]!);
        Assert.Equal(HttpStatusCode.NotFound, (await s.Lawyer.GetAsync($"/api/time-entries/{(string)carlas["id"]!}", ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await s.Lawyer.DeleteAsync($"/api/time-entries/{(string)carlas["id"]!}", ct)).StatusCode);

        // The Tenant Admin sees everyone's, and filters by Professional or Client.
        Assert.Equal(2, (int)(await s.Admin.GetFromJsonAsync<JsonObject>("/api/time-entries", ct))!["total"]!);
        Assert.Equal(1, (int)(await s.Admin.GetFromJsonAsync<JsonObject>($"/api/time-entries?professionalId={s.Carla}", ct))!["total"]!);
        Assert.Equal(2, (int)(await s.Admin.GetFromJsonAsync<JsonObject>($"/api/time-entries?clientId={s.ClientId}", ct))!["total"]!);
        Assert.Equal(0, (int)(await s.Admin.GetFromJsonAsync<JsonObject>($"/api/time-entries?clientId={Guid.NewGuid()}", ct))!["total"]!);
    }

    [Fact]
    public async Task Blocked_and_closed_Matters_inactive_records_future_days_and_more_than_24_hours_a_day_are_refused()
    {
        var s = await StartAsync("te_rules");
        await using var _ = s.Factory;
        var ct = TestContext.Current.CancellationToken;

        await AssertProblemAsync(s.Lawyer.PostAsJsonAsync("/api/time-entries", Entry(s, Today.AddDays(1), 60, "Amanhã"), ct), "future-date", ct);
        await AssertProblemAsync(s.Lawyer.PostAsJsonAsync("/api/time-entries", Entry(s, Today, 0, "Nada"), ct), "invalid-duration", ct);
        await AssertProblemAsync(s.Lawyer.PostAsJsonAsync("/api/time-entries", Entry(s, Today, 30, " "), ct), "required", ct);

        // At most 24 hours per Professional per calendar day (RN-187), whatever the Matter.
        var day = Today.AddDays(-2);
        var long1 = await JsonAsync(await s.Lawyer.PostAsJsonAsync("/api/time-entries", Entry(s, day, 1400, "Longo dia"), ct), ct, HttpStatusCode.Created);
        await AssertProblemAsync(s.Lawyer.PostAsJsonAsync("/api/time-entries", Entry(s, day, 50, "Excede"), ct), "day-over-24h", ct);
        await JsonAsync(await s.Lawyer.PostAsJsonAsync("/api/time-entries", Entry(s, day, 40, "Completa 24 h"), ct), ct, HttpStatusCode.Created);
        // Editing an entry doesn't count it twice.
        await JsonAsync(await s.Lawyer.PutAsJsonAsync($"/api/time-entries/{(string)long1["id"]!}", Entry(s, day, 1400, "Longo dia revisto") with { version = (int)long1["version"]! }, ct), ct);

        // An inactive Activity Type can't be used (RN-191).
        var old = await JsonAsync(await s.Admin.PostAsJsonAsync("/api/activity-types", new { name = "Antiga", active = false }, ct), ct, HttpStatusCode.Created);
        await AssertProblemAsync(s.Lawyer.PostAsJsonAsync("/api/time-entries", Entry(s, Today, 30, "X") with { activityTypeId = (string)old["id"]! }, ct), "activity-type-inactive", ct);

        // A Matter with time entries blocked refuses new entries and deleting old ones (CasoBloqueado).
        var entry = await JsonAsync(await s.Lawyer.PostAsJsonAsync("/api/time-entries", Entry(s, Today, 30, "Antes do bloqueio"), ct), ct, HttpStatusCode.Created);
        await JsonAsync(await s.Admin.PostAsJsonAsync($"/api/matters/{s.MatterId}/block-time-entries", new { reason = "Cliente inadimplente" }, ct), ct);
        await AssertProblemAsync(s.Lawyer.PostAsJsonAsync("/api/time-entries", Entry(s, Today, 30, "Bloqueado"), ct), "matter-time-entries-blocked", ct);
        await AssertProblemAsync(s.Lawyer.DeleteAsync($"/api/time-entries/{(string)entry["id"]!}?version={(int)entry["version"]!}", ct), "matter-time-entries-blocked", ct);
        await JsonAsync(await s.Admin.PostAsJsonAsync($"/api/matters/{s.MatterId}/unblock-time-entries", new { reason = "Regularizado" }, ct), ct);

        // A closed Matter accepts time up to its close date only (CasoEncerrado, tolerance 0 days).
        var closedOn = Today.AddDays(-10);
        await JsonAsync(await s.Admin.PostAsJsonAsync($"/api/matters/{s.MatterId}/close", new { reason = "Concluído", on = closedOn.ToString("yyyy-MM-dd") }, ct), ct);
        await AssertProblemAsync(s.Lawyer.PostAsJsonAsync("/api/time-entries", Entry(s, closedOn.AddDays(1), 30, "Depois"), ct), "matter-closed", ct);
        // A profile with the exemption "record in a closed Matter" may (ADR-0036): the Administrator here.
        await JsonAsync(await s.Admin.PostAsJsonAsync("/api/time-entries", Entry(s, closedOn.AddDays(1), 30, "Lançamento tardio autorizado"), ct), ct, HttpStatusCode.Created);
        await JsonAsync(await s.Lawyer.PostAsJsonAsync("/api/time-entries", Entry(s, closedOn, 30, "No dia do encerramento"), ct), ct, HttpStatusCode.Created);

        // An inactive Professional can't record time (LancamentoProfissionalInativo).
        var carla = await JsonAsync(await s.Admin.GetAsync($"/api/professionals/{s.Carla}", ct), ct);
        await JsonAsync(await s.Admin.PostAsJsonAsync($"/api/professionals/{s.Carla}/deactivate", new { reason = "Saiu", on = Today.ToString("yyyy-MM-dd"), version = (int)carla["version"]! }, ct), ct);
        await AssertProblemAsync(s.Admin.PostAsJsonAsync("/api/time-entries", Entry(s, closedOn, 30, "X") with { professionalId = s.Carla }, ct), "professional-inactive", ct);
    }

    [Fact]
    public async Task Entries_are_edited_with_their_version_duplicated_and_deleted_unless_billed()
    {
        var s = await StartAsync("te_edit");
        await using var _ = s.Factory;
        var ct = TestContext.Current.CancellationToken;

        var entry = await JsonAsync(await s.Lawyer.PostAsJsonAsync("/api/time-entries", Entry(s, Today.AddDays(-3), 90, "Rascunho de parecer"), ct), ct, HttpStatusCode.Created);
        var id = (string)entry["id"]!;
        var edited = await JsonAsync(await s.Lawyer.PutAsJsonAsync($"/api/time-entries/{id}", Entry(s, Today.AddDays(-3), 120, "Parecer fictício") with { version = (int)entry["version"]!, note = "Interno" }, ct), ct);
        Assert.Equal((120, "Parecer fictício", "Interno"), ((int)edited["minutes"]!, (string)edited["narrative"]!, (string)edited["note"]!));
        Assert.Equal(HttpStatusCode.Conflict, (await s.Lawyer.PutAsJsonAsync($"/api/time-entries/{id}", Entry(s, Today, 30, "X") with { version = (int)entry["version"]! }, ct)).StatusCode);

        // Duplicate to today (LegalDesk 12 "Replicar"): same Matter, time and narrative.
        var copy = await JsonAsync(await s.Lawyer.PostAsJsonAsync($"/api/time-entries/{id}/duplicate", new { }, ct), ct, HttpStatusCode.Created);
        Assert.Equal(($"{Today:yyyy-MM-dd}", 120, "Parecer fictício"), ((string)copy["workedOn"]!, (int)copy["minutes"]!, (string)copy["narrative"]!));
        Assert.NotEqual(id, (string)copy["id"]!);

        Assert.Equal(HttpStatusCode.NoContent, (await s.Lawyer.DeleteAsync($"/api/time-entries/{(string)copy["id"]!}?version={(int)copy["version"]!}", ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await s.Lawyer.GetAsync($"/api/time-entries/{(string)copy["id"]!}", ct)).StatusCode);

        // A billed entry (migrated from the legacy system) can't be changed or deleted (RN-158).
        await using (var scope = s.Factory.Services.CreateTenantScope("te_edit"))
        {
            await scope.ServiceProvider.GetRequiredService<TimeExpenseDbContext>().TimeEntries.Where(e => e.Id == Guid.Parse(id))
                .ExecuteUpdateAsync(u => u.SetProperty(e => e.BillingStatus, BillingStatus.Billed), ct);
        }

        var billed = await JsonAsync(await s.Lawyer.GetAsync($"/api/time-entries/{id}", ct), ct);
        Assert.True((bool)billed["locked"]!);
        await AssertProblemAsync(s.Lawyer.PutAsJsonAsync($"/api/time-entries/{id}", Entry(s, Today, 30, "X") with { version = (int)billed["version"]! }, ct), "entry-locked", ct);
        await AssertProblemAsync(s.Lawyer.DeleteAsync($"/api/time-entries/{id}?version={(int)billed["version"]!}", ct), "entry-locked", ct);

        // Deleting needs the version read.
        var other = await JsonAsync(await s.Lawyer.PostAsJsonAsync("/api/time-entries", Entry(s, Today, 30, "Sem versão"), ct), ct, HttpStatusCode.Created);
        await AssertProblemAsync(s.Lawyer.DeleteAsync($"/api/time-entries/{(string)other["id"]!}", ct), "required", ct);
    }

    [Fact]
    public async Task Concurrent_saves_for_one_Professional_never_exceed_24_hours_a_day()
    {
        var s = await StartAsync("te_race");
        await using var _ = s.Factory;
        var ct = TestContext.Current.CancellationToken;

        // Five saves of 10 hours at once on one day: the Professional's row is locked while each sums the day, so two pass.
        var day = Today.AddDays(-1);
        var responses = await Task.WhenAll(Enumerable.Range(1, 5).Select(i =>
            s.Factory.CreateClient().As("bruno.lawyer", "te_race", "user").PostAsJsonAsync("/api/time-entries", Entry(s, day, 600, $"Paralelo {i}"), ct)));
        Assert.Equal(2, responses.Count(r => r.StatusCode == HttpStatusCode.Created));
        Assert.All(responses.Where(r => r.StatusCode != HttpStatusCode.Created), r => Assert.Equal(HttpStatusCode.UnprocessableEntity, r.StatusCode));
        var total = await s.Lawyer.GetFromJsonAsync<JsonObject>($"/api/time-entries?from={day:yyyy-MM-dd}&to={day:yyyy-MM-dd}", ct);
        Assert.Equal(1200, (int)total!["totals"]!["minutes"]!);
    }

    [Fact]
    public async Task Entries_can_not_leave_a_blocked_Matter_and_others_entries_are_not_found()
    {
        var s = await StartAsync("te_more");
        await using var _ = s.Factory;
        var ct = TestContext.Current.CancellationToken;

        // Moving an entry off a Matter with time entries blocked is a change to that Matter's entries: refused (RN-137).
        var entry = await JsonAsync(await s.Lawyer.PostAsJsonAsync("/api/time-entries", Entry(s, Today, 30, "No caso bloqueado"), ct), ct, HttpStatusCode.Created);
        var second = await JsonAsync(await s.Admin.PostAsJsonAsync("/api/matters", new { clientId = s.ClientId, title = "Outro caso fictício", openedOn = "2024-01-02" }, ct), ct, HttpStatusCode.Created);
        await JsonAsync(await s.Admin.PostAsJsonAsync($"/api/matters/{s.MatterId}/block-time-entries", new { reason = "Suspenso" }, ct), ct);
        await AssertProblemAsync(s.Lawyer.PutAsJsonAsync($"/api/time-entries/{(string)entry["id"]!}",
            Entry(s, Today, 30, "Mudado") with { version = (int)entry["version"]!, matterId = (string)second["id"]! }, ct), "matter-time-entries-blocked", ct);

        // A closed Matter without a close date accepts time, as LegalDesk 12 does (CasoEncerrado.cs:47-48).
        await using (var scope = s.Factory.Services.CreateTenantScope("te_more"))
        {
            await scope.ServiceProvider.GetRequiredService<LegalDbContext>().Matters.Where(m => m.Id == Guid.Parse((string)second["id"]!))
                .ExecuteUpdateAsync(u => u.SetProperty(m => m.Status, OpenStatus.Closed).SetProperty(m => m.ClosedOn, (DateOnly?)null), ct);
        }

        await JsonAsync(await s.Lawyer.PostAsJsonAsync("/api/time-entries", Entry(s, Today, 30, "Encerrado sem data") with { matterId = (string)second["id"]! }, ct), ct, HttpStatusCode.Created);

        // Another Professional's entry is not found for a User: reading, editing, duplicating or deleting it.
        var carlas = await JsonAsync(await s.Admin.PostAsJsonAsync("/api/time-entries", Entry(s, Today, 30, "Da Carla") with { professionalId = s.Carla, matterId = (string)second["id"]! }, ct), ct, HttpStatusCode.Created);
        var id = (string)carlas["id"]!;
        Assert.Equal(HttpStatusCode.NotFound, (await s.Lawyer.PutAsJsonAsync($"/api/time-entries/{id}", Entry(s, Today, 30, "X") with { version = (int)carlas["version"]! }, ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await s.Lawyer.PostAsJsonAsync($"/api/time-entries/{id}/duplicate", new { }, ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await s.Lawyer.DeleteAsync($"/api/time-entries/{id}?version={(int)carlas["version"]!}", ct)).StatusCode);
    }

    [Fact]
    public async Task The_timesheet_never_changes_whether_time_is_billable_or_who_it_is_billed_as()
    {
        var s = await StartAsync("te_billable");
        await using var _ = s.Factory;
        var ct = TestContext.Current.CancellationToken;

        // ADR-0053 §7: a new entry is billable and billed as its worker, sent or not; another value is refused.
        var sent = await JsonAsync(await s.Lawyer.PostAsJsonAsync("/api/time-entries", Entry(s, Today, 30, "Pesquisa"), ct), ct, HttpStatusCode.Created);
        var seen = await JsonAsync(await s.Admin.GetAsync($"/api/time-entries/{(string)sent["id"]!}", ct), ct); // billed-as needs view-billing
        Assert.Equal((true, s.Bruno), ((bool)seen["billable"]!, (string)seen["billedAs"]!["id"]!));
        await AssertProblemAsync(s.Admin.PostAsJsonAsync("/api/time-entries", Entry(s, Today, 30, "Não cobrável", billable: false), ct), "billable-on-review", ct);
        var id = (string)sent["id"]!;
        await AssertProblemAsync(s.Admin.PutAsJsonAsync($"/api/time-entries/{id}", Entry(s, Today, 30, "Pesquisa") with { version = (int)sent["version"]!, billedAsProfessionalId = s.Carla }, ct),
            "billed-as-on-review", ct);

        // A billing action makes it non-billable; the worker's later edits keep it, sent or not; Duplicate copies it.
        var marked = await NonBillableAsync(s, id, ct);
        var edited = await JsonAsync(await s.Lawyer.PutAsJsonAsync($"/api/time-entries/{id}", Entry(s, Today, 40, "Pesquisa revista", billable: false) with { version = (int)marked["version"]! }, ct), ct);
        Assert.False((bool)edited["billable"]!);
        await AssertProblemAsync(s.Lawyer.PutAsJsonAsync($"/api/time-entries/{id}", Entry(s, Today, 40, "Pesquisa revista") with { version = (int)edited["version"]! }, ct), "billable-on-review", ct);
        var copy = await JsonAsync(await s.Lawyer.PostAsJsonAsync($"/api/time-entries/{id}/duplicate", new { }, ct), ct, HttpStatusCode.Created);
        Assert.False((bool)copy["billable"]!);
    }

    /// <summary>Marks an entry non-billable through the billing action (the Tenant Admin holds <c>billing-review-any</c>).</summary>
    private static async Task<JsonObject> NonBillableAsync(Setup s, string id, CancellationToken ct)
    {
        var current = await JsonAsync(await s.Admin.GetAsync($"/api/time-entries/{id}", ct), ct);
        var result = await JsonAsync(await s.Admin.PostAsJsonAsync("/api/time-entries/billing-review", new
        {
            action = "set-billable",
            items = new[] { new { id, version = (int)current["version"]!, billable = false } },
        }, ct), ct);
        Assert.True((bool)result["results"]![0]!["ok"]!, result.ToJsonString());
        return await JsonAsync(await s.Admin.GetAsync($"/api/time-entries/{id}", ct), ct);
    }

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
    public async Task The_Daily_Hour_Limit_is_the_Category_of_the_entrys_month_and_holds_under_concurrent_saves()
    {
        var s = await StartAsync("te_limit");
        await using var _ = s.Factory;
        var ct = TestContext.Current.CancellationToken;

        // Trainees record at most 6 hours a day; Bruno is a trainee from this month, an associate (no limit) before.
        var trainee = await JsonAsync(await s.Admin.PostAsJsonAsync("/api/professional-categories", new { code = "EST", name = "Estagiário", dailyLimitMinutes = 360 }, ct), ct, HttpStatusCode.Created);
        Assert.Equal(360, (int)trainee["dailyLimitMinutes"]!);
        await AssertProblemAsync(s.Admin.PostAsJsonAsync("/api/professional-categories", new { code = "X", name = "X", dailyLimitMinutes = 1441 }, ct), "invalid-daily-limit", ct);
        var bruno = await JsonAsync(await s.Admin.GetAsync($"/api/professionals/{s.Bruno}", ct), ct);
        var monthStart = new DateOnly(Today.Year, Today.Month, 1);
        await JsonAsync(await s.Admin.PutAsJsonAsync($"/api/professionals/{s.Bruno}", new
        {
            version = (int)bruno["version"]!,
            initials = "BF",
            startedOn = "2024-01-02",
            login = "bruno.lawyer",
            period = new { officeId = await StaffReferences.OfficeAsync(s.Admin), practiceGroupId = await StaffReferences.PracticeGroupAsync(s.Admin), categoryId = (string)trainee["id"]!, partner = false, dailyHours = 6m, effectiveFrom = monthStart.ToString("yyyy-MM-dd") },
        }, ct), ct);

        await JsonAsync(await s.Lawyer.PostAsJsonAsync("/api/time-entries", Entry(s, monthStart, 300, "Pesquisa"), ct), ct, HttpStatusCode.Created);
        await AssertProblemAsync(s.Lawyer.PostAsJsonAsync("/api/time-entries", Entry(s, monthStart, 70, "Excede o limite"), ct), "over-daily-hour-limit", ct);
        await JsonAsync(await s.Lawyer.PostAsJsonAsync("/api/time-entries", Entry(s, monthStart, 60, "Completa 6 h"), ct), ct, HttpStatusCode.Created);

        // A migrated day already over the limit: an edit that adds no time is accepted; one that adds time is refused.
        var legacyDay = monthStart.AddDays(2) <= Today ? monthStart.AddDays(2) : monthStart;
        if (legacyDay != monthStart)
        {
            var over = await JsonAsync(await s.Admin.PostAsJsonAsync("/api/time-entries", Entry(s, legacyDay, 300, "Migrado"), ct), ct, HttpStatusCode.Created);
            await using (var scope = s.Factory.Services.CreateTenantScope("te_limit"))
            {
                await scope.ServiceProvider.GetRequiredService<TimeExpenseDbContext>().TimeEntries.Where(e => e.Id == Guid.Parse((string)over["id"]!))
                    .ExecuteUpdateAsync(u => u.SetProperty(e => e.WorkedMinutes, 420), ct);
            }

            over = await JsonAsync(await s.Lawyer.GetAsync($"/api/time-entries/{(string)over["id"]!}", ct), ct);
            over = await JsonAsync(await s.Lawyer.PutAsJsonAsync($"/api/time-entries/{(string)over["id"]!}", Entry(s, legacyDay, 420, "Migrado, revisto") with { version = (int)over["version"]! }, ct), ct);
            Assert.Equal(420, (int)over["minutes"]!);
            await AssertProblemAsync(s.Lawyer.PutAsJsonAsync($"/api/time-entries/{(string)over["id"]!}", Entry(s, legacyDay, 430, "Mais") with { version = (int)over["version"]! }, ct), "over-daily-hour-limit", ct);
        }

        // Last month Bruno was an associate: the month's Category applies, not today's (LegalDesk 12 reads today's).
        var lastMonth = monthStart.AddDays(-1);
        await JsonAsync(await s.Lawyer.PostAsJsonAsync("/api/time-entries", Entry(s, lastMonth, 600, "Mês anterior"), ct), ct, HttpStatusCode.Created);

        // Concurrent saves can't pass the limit together: the Professional's row is locked while each sums the day.
        var day = monthStart.AddDays(1) <= Today ? monthStart.AddDays(1) : monthStart;
        var already = (int)(await s.Lawyer.GetFromJsonAsync<JsonObject>($"/api/time-entries?from={day:yyyy-MM-dd}&to={day:yyyy-MM-dd}", ct))!["totals"]!["minutes"]!;
        var responses = await Task.WhenAll(Enumerable.Range(1, 4).Select(i =>
            s.Factory.CreateClient().As("bruno.lawyer", "te_limit", "user").PostAsJsonAsync("/api/time-entries", Entry(s, day, 120, $"Paralelo {i}"), ct)));
        var total = (int)(await s.Lawyer.GetFromJsonAsync<JsonObject>($"/api/time-entries?from={day:yyyy-MM-dd}&to={day:yyyy-MM-dd}", ct))!["totals"]!["minutes"]!;
        Assert.True(total <= 360, $"{total} minutes recorded");
        Assert.Equal(already + 120 * responses.Count(r => r.StatusCode == HttpStatusCode.Created), total);

        // Profiles granting time-entries.over-daily-cap (ADR-0036) are exempt: Administrador and Faturista record past it for
        // Bruno; Bruno, as Advogado, stays held to it.
        var profiles = (await s.Admin.GetFromJsonAsync<JsonArray>("/api/access/profiles", ct))!;
        string ProfileId(string key) => (string)profiles.Single(p => (string?)p!["builtInKey"] == key)!["id"]!;
        await JsonAsync(await s.Admin.PutAsJsonAsync("/api/access/users/bruno.lawyer/profiles", new { profileIds = new[] { ProfileId("lawyer") } }, ct), ct);
        await JsonAsync(await s.Admin.PutAsJsonAsync("/api/access/users/fatima.billing/profiles", new { profileIds = new[] { ProfileId("billing-clerk") } }, ct), ct);
        var billing = s.Factory.CreateClient().As("fatima.billing", "te_limit", "user");
        await AssertProblemAsync(s.Lawyer.PostAsJsonAsync("/api/time-entries", Entry(s, monthStart, 10, "Advogado"), ct), "over-daily-hour-limit", ct);
        await JsonAsync(await s.Admin.PostAsJsonAsync("/api/time-entries", Entry(s, monthStart, 30, "Administrador"), ct), ct, HttpStatusCode.Created);
        await JsonAsync(await billing.PostAsJsonAsync("/api/time-entries", Entry(s, monthStart, 30, "Faturista"), ct), ct, HttpStatusCode.Created);
        // The 24-hour day has no exemption.
        await AssertProblemAsync(billing.PostAsJsonAsync("/api/time-entries", Entry(s, monthStart, 1440, "Dia inteiro"), ct), "day-over-24h", ct);
    }

    [Fact]
    public async Task Stored_minutes_never_change_unless_the_time_is_changed()
    {
        var s = await StartAsync("te_keep");
        await using var _ = s.Factory;
        var ct = TestContext.Current.CancellationToken;

        // A migrated 65-minute entry (no longer a multiple of the increment): editing its narrative keeps 65.
        var entry = await JsonAsync(await s.Lawyer.PostAsJsonAsync("/api/time-entries", Entry(s, Today, 70, "Migrado"), ct), ct, HttpStatusCode.Created);
        var id = Guid.Parse((string)entry["id"]!);
        await using (var scope = s.Factory.Services.CreateTenantScope("te_keep"))
        {
            await scope.ServiceProvider.GetRequiredService<TimeExpenseDbContext>().TimeEntries.Where(e => e.Id == id)
                .ExecuteUpdateAsync(u => u.SetProperty(e => e.WorkedMinutes, 65), ct);
        }

        entry = await JsonAsync(await s.Lawyer.GetAsync($"/api/time-entries/{id}", ct), ct);
        entry = await JsonAsync(await s.Lawyer.PutAsJsonAsync($"/api/time-entries/{id}", Entry(s, Today, 65, "Migrado, revisto") with { version = (int)entry["version"]! }, ct), ct);
        Assert.Equal(65, (int)entry["minutes"]!);

        // After the increment changes to 15, an entry saved under 10 keeps 70 when another field is edited; retyped time rounds.
        var other = await JsonAsync(await s.Lawyer.PostAsJsonAsync("/api/time-entries", Entry(s, Today, 70, "Sob 10"), ct), ct, HttpStatusCode.Created);
        var version = (int)(await JsonAsync(await s.Admin.GetAsync("/api/configuration/settings", ct), ct))["version"]!;
        await JsonAsync(await s.Admin.PutAsJsonAsync("/api/configuration/settings", Settings(version, increment: 15), ct), ct);
        other = await JsonAsync(await s.Lawyer.PutAsJsonAsync($"/api/time-entries/{(string)other["id"]!}", Entry(s, Today, 70, "Sob 10, revisto") with { version = (int)other["version"]! }, ct), ct);
        Assert.Equal(70, (int)other["minutes"]!);
        other = await JsonAsync(await s.Lawyer.PutAsJsonAsync($"/api/time-entries/{(string)other["id"]!}", Entry(s, Today, 71, "Retipado") with { version = (int)other["version"]! }, ct), ct);
        Assert.Equal(75, (int)other["minutes"]!);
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
        int Column(string key) => headers.FindIndex(h => h == key);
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
        Assert.DoesNotContain("billable_minutes", csv.Split("\r\n")[0], StringComparison.Ordinal);
        Assert.DoesNotContain("billing_status", csv.Split("\r\n")[0], StringComparison.Ordinal);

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
        Assert.Contains("billable_minutes", (await s.Lawyer.ExportStringAsync("time-entries", day, ct)).Split("\r\n")[0], StringComparison.Ordinal);
        Assert.Equal(90m, (await MeasureAsync(Permissions.TimeEntriesViewBilling)).Rows.Sum(r => r.Measures[0]));
    }

    private static object Settings(int basedOn, int? increment = null, string? clientId = null, string? matterId = null)
    {
        var values = new Dictionary<string, object?>();
        if (increment is not null)
        {
            values["timeExpense.billingIncrementMinutes"] = increment;
        }

        if (clientId is not null)
        {
            values["timeExpense.complementaryTimeClientId"] = clientId;
        }

        if (matterId is not null)
        {
            values["timeExpense.vacationMatterId"] = matterId;
        }

        return new { basedOn, values };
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
        var column = Array.FindIndex(lines[0].TrimStart('\uFEFF').Split(';'), h => h.Trim('"') == "minutes"); // by name, not position
        Assert.True(column >= 0, lines[0]);
        var minutes = rows.Select(r => int.Parse(r.Split(';')[column].Trim('"'), System.Globalization.CultureInfo.InvariantCulture)).ToList();
        Assert.Equal(minutes.Order().ToList(), minutes);
        Assert.Contains("Bruno Fictício", rows[^1], StringComparison.Ordinal); // every page is described, the last one too
    }

    /// <summary>Monday of the week two weeks before this one: every day of it and of the week after is in the past.</summary>
    private static DateOnly MondayTwoWeeksAgo => Today.AddDays(-((int)Today.DayOfWeek + 6) % 7 - 14);

    [Fact]
    public async Task An_entry_is_repeated_on_the_business_days_of_a_range_each_day_saved_or_refused_on_its_own()
    {
        // docs/specs/timesheet-productivity.md §3.2 and Acceptance Example 4.
        var s = await StartAsync("te_repeat");
        await using var _ = s.Factory;
        var ct = TestContext.Current.CancellationToken;
        var monday = MondayTwoWeeksAgo;
        await JsonAsync(await s.Admin.PostAsJsonAsync("/api/firm-holidays", new { date = monday.AddDays(2), name = "Feriado fictício" }, ct), ct, HttpStatusCode.Created);
        await JsonAsync(await s.Admin.PostAsJsonAsync("/api/firm-holidays", new { date = monday.AddDays(3), name = "Meio expediente fictício", hoursOff = 4 }, ct), ct, HttpStatusCode.Created);
        var source = (string)(await JsonAsync(await s.Lawyer.PostAsJsonAsync("/api/time-entries", Entry(s, monday, 60, "Acompanhamento processual"), ct), ct, HttpStatusCode.Created))["id"]!;

        // Monday to the next Tuesday: not the source day, the holiday or the weekend; the half day counts.
        var batch = await JsonAsync(await s.Lawyer.PostAsJsonAsync($"/api/time-entries/{source}/repeat", new { from = monday, to = monday.AddDays(8) }, ct), ct);
        var days = batch["items"]!.AsArray().Select(i => DateOnly.Parse((string)i!["workedOn"]!, System.Globalization.CultureInfo.InvariantCulture)).ToList();
        Assert.Equal([monday.AddDays(1), monday.AddDays(3), monday.AddDays(4), monday.AddDays(7), monday.AddDays(8)], days);
        Assert.All(batch["items"]!.AsArray(), i => Assert.True((bool)i!["ok"]!));
        Assert.Equal(5, (int)batch["created"]!);

        // Copies are marked: a list filter and an export column.
        var range = $"from={monday:yyyy-MM-dd}&to={monday.AddDays(8):yyyy-MM-dd}";
        Assert.Equal(5, (int)(await s.Lawyer.GetFromJsonAsync<JsonObject>($"/api/time-entries?{range}&f=copied:eq:true", ct))!["total"]!);
        Assert.Equal(1, (int)(await s.Lawyer.GetFromJsonAsync<JsonObject>($"/api/time-entries?{range}&f=copied:eq:false", ct))!["total"]!);
        Assert.Contains("copied", (await s.Lawyer.ExportStringAsync("time-entries", range, ct)).Split("\r\n")[0], StringComparison.Ordinal);

        // Only Tuesdays; weekends on request.
        var tuesdays = await JsonAsync(await s.Lawyer.PostAsJsonAsync($"/api/time-entries/{source}/repeat", new { from = monday, to = monday.AddDays(8), weekdays = new[] { 2 } }, ct), ct);
        Assert.Equal(2, tuesdays["items"]!.AsArray().Count);
        var weekend = await JsonAsync(await s.Lawyer.PostAsJsonAsync($"/api/time-entries/{source}/repeat", new { from = monday.AddDays(5), to = monday.AddDays(6), includeNonBusinessDays = true }, ct), ct);
        Assert.Equal(2, (int)weekend["created"]!);

        // A future day is refused while the others are saved.
        var mixed = await JsonAsync(await s.Lawyer.PostAsJsonAsync($"/api/time-entries/{source}/repeat", new { from = Today.AddDays(-1), to = Today.AddDays(1), includeNonBusinessDays = true }, ct), ct);
        Assert.Equal(2, (int)mixed["created"]!);
        var refused = mixed["items"]!.AsArray().Single(i => !(bool)i!["ok"]!)!;
        Assert.Equal(Today.AddDays(1).ToString("yyyy-MM-dd"), (string)refused["workedOn"]!);
        Assert.Equal("future-date", (string)refused["problems"]![0]!["code"]!);

        await AssertProblemAsync(s.Lawyer.PostAsJsonAsync($"/api/time-entries/{source}/repeat", new { from = monday.AddDays(-70), to = monday }, ct), "range-too-long", ct);
        await AssertProblemAsync(s.Lawyer.PostAsJsonAsync($"/api/time-entries/{source}/repeat", new { from = monday.AddDays(5), to = monday.AddDays(6) }, ct), "no-days", ct);
        await AssertProblemAsync(s.Lawyer.PostAsJsonAsync($"/api/time-entries/{source}/repeat", new { from = monday, to = monday, weekdays = new[] { 8 } }, ct), "invalid-weekday", ct);
        Assert.Equal(HttpStatusCode.NotFound, (await s.Lawyer.PostAsJsonAsync($"/api/time-entries/{Guid.NewGuid()}/repeat", new { from = monday, to = monday.AddDays(1) }, ct)).StatusCode);
    }

    [Fact]
    [QueryBudget("POST /api/time-entries/{id}/repeat (62 days)")]
    public async Task Repeating_over_62_days_reads_the_reference_data_once_and_answers_only_ids()
    {
        // docs/specs/timesheet-productivity.md §4: a batch reads the Professional, Matter, Activity Type and Cut-off once.
        var s = await StartAsync("te_repeat_budget");
        await using var _ = s.Factory;
        var ct = TestContext.Current.CancellationToken;
        var source = (string)(await JsonAsync(await s.Admin.PostAsJsonAsync("/api/time-entries", Entry(s, Today.AddDays(-70), 10, "Rotina fictícia"), ct), ct, HttpStatusCode.Created))["id"]!;
        var request = new HttpRequestMessage(HttpMethod.Post, $"/api/time-entries/{source}/repeat")
        {
            Content = JsonContent.Create(new { from = Today.AddDays(-62), to = Today.AddDays(-1), includeNonBusinessDays = true }),
        };
        var batch = await JsonAsync(await s.Admin.MeasuredAsync("POST /api/time-entries/{id}/repeat (62 days)", request, ct), ct);
        Assert.Equal(62, (int)batch["created"]!);
    }

    [Fact]
    public async Task A_repeat_reports_days_closed_by_the_cutoff_and_after_a_closed_matters_close_date()
    {
        var s = await StartAsync("te_repeat_rules");
        await using var _ = s.Factory;
        var ct = TestContext.Current.CancellationToken;
        var source = (string)(await JsonAsync(await s.Lawyer.PostAsJsonAsync("/api/time-entries", Entry(s, Today.AddDays(-1), 30, "Rotina fictícia"), ct), ct, HttpStatusCode.Created))["id"]!;

        // A rolling close of 3 business days: the older days of the range are refused, the recent ones saved.
        var settings = await JsonAsync(await s.Admin.GetAsync("/api/configuration/settings", ct), ct);
        await JsonAsync(await s.Admin.PutAsJsonAsync("/api/configuration/settings", new
        {
            basedOn = (int)settings["version"]!,
            values = new Dictionary<string, object?> { ["timeExpense.cutoff.rollingBusinessDays"] = 3 },
        }, ct), ct);
        var cut = await JsonAsync(await s.Lawyer.PostAsJsonAsync($"/api/time-entries/{source}/repeat", new { from = Today.AddDays(-14), to = Today, includeNonBusinessDays = true }, ct), ct);
        var items = cut["items"]!.AsArray();
        Assert.Contains(items, i => (bool)i!["ok"]!);
        Assert.Contains(items, i => !(bool)i!["ok"]! && (string)i!["problems"]![0]!["code"]! == "period-closed");

        // The Matter closes two days ago: later days come back as matter-closed.
        await JsonAsync(await s.Admin.PostAsJsonAsync($"/api/matters/{s.MatterId}/close", new { reason = "Concluído", on = Today.AddDays(-2).ToString("yyyy-MM-dd") }, ct), ct);
        var closed = await JsonAsync(await s.Lawyer.PostAsJsonAsync($"/api/time-entries/{source}/repeat", new { from = Today.AddDays(-2), to = Today, includeNonBusinessDays = true }, ct), ct);
        var codes = closed["items"]!.AsArray().Where(i => !(bool)i!["ok"]!).SelectMany(i => i!["problems"]!.AsArray().Select(p => (string)p!["code"]!)).ToList();
        Assert.Contains("matter-closed", codes);
    }

    [Fact]
    public async Task An_entry_is_copied_to_several_matters_each_saved_or_refused_on_its_own()
    {
        // docs/specs/timesheet-productivity.md §3.4, Acceptance Example 6.
        var s = await StartAsync("te_copy_matters");
        await using var _ = s.Factory;
        var ct = TestContext.Current.CancellationToken;
        async Task<string> MatterAsync(string title) =>
            (string)(await JsonAsync(await s.Admin.PostAsJsonAsync("/api/matters", new { clientId = s.ClientId, title, openedOn = "2024-01-02" }, ct), ct, HttpStatusCode.Created))["id"]!;
        var second = await MatterAsync("Contencioso Fictício");
        var blocked = await MatterAsync("Caso bloqueado fictício");
        await JsonAsync(await s.Admin.PostAsJsonAsync($"/api/matters/{blocked}/block-time-entries", new { reason = "Suspenso" }, ct), ct);
        var source = (string)(await JsonAsync(await s.Lawyer.PostAsJsonAsync("/api/time-entries", Entry(s, Today.AddDays(-1), 90, "Reunião fictícia"), ct), ct, HttpStatusCode.Created))["id"]!;

        // 90 minutes split in two: 45 each, rounded up to 50; the blocked Matter is refused and the rest saved.
        var batch = await JsonAsync(await s.Lawyer.PostAsJsonAsync($"/api/time-entries/{source}/copy-to-matters", new
        {
            items = new object[]
            {
                new { matterId = second, minutes = 45 },
                new { matterId = blocked, minutes = 45 },
                new { matterId = s.MatterId, minutes = 45, narrative = "Reunião fictícia (parte 2)" },
            },
        }, ct), ct);
        var items = batch["items"]!.AsArray();
        Assert.Equal(2, (int)batch["created"]!);
        var refused = items.Single(i => !(bool)i!["ok"]!)!;
        Assert.Equal((blocked, "matter-time-entries-blocked"), ((string)refused["matterId"]!, (string)refused["problems"]![0]!["code"]!));
        var copy = await JsonAsync(await s.Lawyer.GetAsync($"/api/time-entries/{(string)items.First(i => (string)i!["matterId"]! == second)!["entryId"]!}", ct), ct);
        Assert.Equal((50, "Reunião fictícia", true), ((int)copy["minutes"]!, (string)copy["narrative"]!, (bool)copy["copied"]!));

        await AssertProblemAsync(s.Lawyer.PostAsJsonAsync($"/api/time-entries/{source}/copy-to-matters", new { items = new object[] { new { matterId = second }, new { matterId = second } } }, ct), "duplicate-matter", ct);
        await AssertProblemAsync(s.Lawyer.PostAsJsonAsync($"/api/time-entries/{source}/copy-to-matters", new { items = Array.Empty<object>() }, ct), "required", ct);
        await AssertProblemAsync(s.Lawyer.PostAsJsonAsync($"/api/time-entries/{source}/copy-to-matters",
            new { items = Enumerable.Range(0, 51).Select(_ => new { matterId = Guid.NewGuid() }).ToArray() }, ct), "too-many", ct);
    }

    [Fact]
    public async Task A_retried_copy_with_the_same_idempotency_key_answers_the_saved_copies_and_copies_only_the_rest()
    {
        // docs/specs/timesheet-productivity.md §3.2, §3.4: a network retry doesn't duplicate; a refused row is tried again.
        var s = await StartAsync("te_copy_idempotent");
        await using var _ = s.Factory;
        var ct = TestContext.Current.CancellationToken;
        var second = (string)(await JsonAsync(await s.Admin.PostAsJsonAsync("/api/matters", new { clientId = s.ClientId, title = "Consultivo Fictício", openedOn = "2024-01-02" }, ct), ct, HttpStatusCode.Created))["id"]!;
        var blocked = (string)(await JsonAsync(await s.Admin.PostAsJsonAsync("/api/matters", new { clientId = s.ClientId, title = "Bloqueado Fictício", openedOn = "2024-01-02" }, ct), ct, HttpStatusCode.Created))["id"]!;
        await JsonAsync(await s.Admin.PostAsJsonAsync($"/api/matters/{blocked}/block-time-entries", new { reason = "Suspenso" }, ct), ct);
        var source = (string)(await JsonAsync(await s.Lawyer.PostAsJsonAsync("/api/time-entries", Entry(s, Today.AddDays(-1), 60, "Parecer fictício"), ct), ct, HttpStatusCode.Created))["id"]!;
        var key = Guid.NewGuid().ToString();
        async Task<JsonNode> CopyAsync()
        {
            var request = new HttpRequestMessage(HttpMethod.Post, $"/api/time-entries/{source}/copy-to-matters")
            {
                Content = JsonContent.Create(new { items = new object[] { new { matterId = second }, new { matterId = blocked } } }),
            };
            request.Headers.Add("Idempotency-Key", key);
            return await JsonAsync(await s.Lawyer.SendAsync(request, ct), ct);
        }

        var first = await CopyAsync();
        var copied = (string)first["items"]!.AsArray().Single(i => (bool)i!["ok"]!)!["entryId"]!;
        await JsonAsync(await s.Admin.PostAsJsonAsync($"/api/matters/{blocked}/unblock-time-entries", new { reason = "Retomado" }, ct), ct);

        // The retry answers the same copy for the second Matter and now saves the one that was refused.
        var retry = await CopyAsync();
        Assert.Equal(2, (int)retry["created"]!);
        Assert.Equal(copied, (string)retry["items"]!.AsArray().Single(i => (string)i!["matterId"]! == second)!["entryId"]!);
        var day = Today.AddDays(-1).ToString("yyyy-MM-dd");
        var list = await JsonAsync(await s.Lawyer.GetAsync($"/api/time-entries?from={day}&to={day}&matterId={second}", ct), ct);
        Assert.Single(list["items"]!.AsArray());

        // Repeat with a key: a retry answers the same days.
        var repeat = new { from = Today.AddDays(-4), to = Today.AddDays(-2), includeNonBusinessDays = true };
        async Task<JsonNode> RepeatAsync()
        {
            var request = new HttpRequestMessage(HttpMethod.Post, $"/api/time-entries/{source}/repeat") { Content = JsonContent.Create(repeat) };
            request.Headers.Add("Idempotency-Key", key);
            return await JsonAsync(await s.Lawyer.SendAsync(request, ct), ct);
        }

        var ids = (await RepeatAsync())["items"]!.AsArray().Select(i => (string)i!["entryId"]!).ToList();
        Assert.Equal(ids, (await RepeatAsync())["items"]!.AsArray().Select(i => (string)i!["entryId"]!).ToList());
    }

    [Fact]
    [QueryBudget("POST /api/time-entries/{id}/copy-to-matters (10 matters)")]
    public async Task Copying_to_10_matters_reads_them_once()
    {
        // docs/specs/timesheet-productivity.md §4: the Matters are read once for the batch; each copy then saves.
        var s = await StartAsync("te_copy_matters_budget");
        await using var _ = s.Factory;
        var ct = TestContext.Current.CancellationToken;
        var matters = new List<string>();
        for (var i = 0; i < 10; i++)
        {
            matters.Add((string)(await JsonAsync(await s.Admin.PostAsJsonAsync("/api/matters", new { clientId = s.ClientId, title = $"Caso fictício {i}", openedOn = "2024-01-02" }, ct), ct, HttpStatusCode.Created))["id"]!);
        }

        var source = (string)(await JsonAsync(await s.Admin.PostAsJsonAsync("/api/time-entries", Entry(s, Today.AddDays(-1), 60, "Rotina fictícia"), ct), ct, HttpStatusCode.Created))["id"]!;
        var request = new HttpRequestMessage(HttpMethod.Post, $"/api/time-entries/{source}/copy-to-matters")
        {
            Content = JsonContent.Create(new { items = matters.Select(m => new { matterId = m }).ToArray() }),
        };
        request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
        var batch = await JsonAsync(await s.Admin.MeasuredAsync("POST /api/time-entries/{id}/copy-to-matters (10 matters)", request, ct), ct);
        Assert.Equal(10, (int)batch["created"]!);
    }

    [Fact]
    public async Task A_week_is_copied_to_the_same_weekdays_of_another_and_a_holiday_comes_back_to_retry()
    {
        // docs/specs/timesheet-productivity.md §3.2 and Acceptance Example 5.
        var s = await StartAsync("te_copy_week");
        await using var _ = s.Factory;
        var ct = TestContext.Current.CancellationToken;
        var target = MondayTwoWeeksAgo;
        var source = target.AddDays(-7);
        await JsonAsync(await s.Admin.PostAsJsonAsync("/api/firm-holidays", new { date = target.AddDays(2), name = "Feriado fictício" }, ct), ct, HttpStatusCode.Created);
        await JsonAsync(await s.Lawyer.PostAsJsonAsync("/api/time-entries", Entry(s, source, 60, "Reunião semanal"), ct), ct, HttpStatusCode.Created);
        await JsonAsync(await s.Lawyer.PostAsJsonAsync("/api/time-entries", Entry(s, source.AddDays(2), 30, "Pesquisa"), ct), ct, HttpStatusCode.Created);

        var batch = await JsonAsync(await s.Lawyer.PostAsJsonAsync("/api/time-entries/copy-week", new { professionalId = s.Bruno, fromWeek = source, toWeek = target }, ct), ct);
        Assert.Equal(1, (int)batch["created"]!);
        var items = batch["items"]!.AsArray();
        Assert.Equal(target.ToString("yyyy-MM-dd"), (string)items.Single(i => (bool)i!["ok"]!)!["workedOn"]!);
        Assert.Equal("not-business-day", (string)items.Single(i => !(bool)i!["ok"]!)!["problems"]![0]!["code"]!);

        await AssertProblemAsync(s.Lawyer.PostAsJsonAsync("/api/time-entries/copy-week", new { professionalId = s.Bruno, fromWeek = source.AddDays(1), toWeek = target }, ct), "not-a-monday", ct);
        await AssertProblemAsync(s.Lawyer.PostAsJsonAsync("/api/time-entries/copy-week", new { professionalId = s.Bruno, fromWeek = source, toWeek = source }, ct), "same-week", ct);
        await AssertProblemAsync(s.Lawyer.PostAsJsonAsync("/api/time-entries/copy-week", new { professionalId = s.Bruno, fromWeek = source.AddDays(-28), toWeek = target }, ct), "nothing-to-copy", ct);
        // Carla's week is not Bruno's to see: nothing he can copy.
        await AssertProblemAsync(s.Lawyer.PostAsJsonAsync("/api/time-entries/copy-week", new { professionalId = s.Carla, fromWeek = source, toWeek = target }, ct), "nothing-to-copy", ct);
    }

    [Fact]
    [QueryBudget("GET /api/time-entries/month")]
    public async Task The_month_calendar_reads_a_month_in_a_fixed_number_of_queries()
    {
        // docs/specs/timesheet-productivity.md §4: one grouped query for the month's days, whatever the number of entries.
        var s = await StartAsync("te_month_budget");
        await using var _ = s.Factory;
        var ct = TestContext.Current.CancellationToken;
        for (var day = 3; day <= 7; day++)
        {
            await JsonAsync(await s.Lawyer.PostAsJsonAsync("/api/time-entries", Entry(s, new DateOnly(2025, 3, day), 60, "Rotina fictícia"), ct), ct, HttpStatusCode.Created);
        }

        var request = new HttpRequestMessage(HttpMethod.Get, "/api/time-entries/month?month=2025-03");
        var month = await JsonAsync(await s.Lawyer.MeasuredAsync("GET /api/time-entries/month", request, ct), ct);
        Assert.NotNull(month["days"]);
    }

    [Fact]
    public async Task The_month_calendar_shows_each_days_time_target_approvals_and_holidays()
    {
        // docs/specs/timesheet-productivity.md §3.7, Acceptance Example 11 (on March 2025: Bruno's 8 hours a day).
        var s = await StartAsync("te_month");
        await using var _ = s.Factory;
        var ct = TestContext.Current.CancellationToken;
        await JsonAsync(await s.Admin.PostAsJsonAsync("/api/firm-holidays", new { date = new DateOnly(2025, 3, 5), name = "Feriado fictício" }, ct), ct, HttpStatusCode.Created);
        await JsonAsync(await s.Lawyer.PostAsJsonAsync("/api/time-entries", Entry(s, new DateOnly(2025, 3, 10), 360, "Pesquisa fictícia"), ct), ct, HttpStatusCode.Created);

        var month = await JsonAsync(await s.Lawyer.GetAsync("/api/time-entries/month?month=2025-03", ct), ct);
        var days = month["days"]!.AsArray().ToDictionary(d => (string)d!["day"]!, d => d!);
        Assert.Equal(31, days.Count);
        Assert.Equal((360, 480, 1, 0), ((int)days["2025-03-10"]!["minutes"]!, (int)days["2025-03-10"]!["expectedMinutes"]!, (int)days["2025-03-10"]!["pending"]!, (int)days["2025-03-10"]!["rejected"]!));
        Assert.Equal(("Feriado fictício", 0), ((string)days["2025-03-05"]!["holiday"]!, (int)days["2025-03-05"]!["expectedMinutes"]!));
        Assert.Equal(0, (int)days["2025-03-08"]!["expectedMinutes"]!); // Saturday

        // Carla's month is not Bruno's to see; a bad month is refused.
        Assert.Equal(HttpStatusCode.NotFound, (await s.Lawyer.GetAsync($"/api/time-entries/month?month=2025-03&professionalId={s.Carla}", ct)).StatusCode);
        await AssertProblemAsync(s.Lawyer.GetAsync("/api/time-entries/month?month=2025-3", ct), "invalid-month", ct);
    }

    [Fact]
    public async Task A_scheduled_vacation_fills_its_business_days_and_follows_changes_and_cancelation()
    {
        // docs/specs/timesheet-productivity.md §3.9, Acceptance Example 12 (Bruno: 8 hours a day).
        var s = await StartAsync("te_vacation");
        await using var _ = s.Factory;
        var ct = TestContext.Current.CancellationToken;
        var monday = Today.AddDays(7 - ((int)Today.DayOfWeek + 6) % 7 + 14); // a Monday in three weeks
        await AssertProblemAsync(s.Lawyer.PostAsJsonAsync("/api/scheduled-vacations", new { from = monday, to = monday.AddDays(4) }, ct), "vacation-matter-not-set", ct);

        var firm = await JsonAsync(await s.Admin.PostAsJsonAsync("/api/clients", new
        {
            person = new { kind = "Company", name = "Escritório Fictício (interno)", taxId = "11444777000161", addresses = new[] { new { street = "Rua Exemplo", municipalityCode = "3550308", main = true } } },
        }, ct), ct, HttpStatusCode.Created);
        var vacationMatter = (string)(await JsonAsync(await s.Admin.PostAsJsonAsync("/api/matters", new { clientId = (string)firm["id"]!, title = "Férias", openedOn = "2024-01-02" }, ct), ct, HttpStatusCode.Created))["id"]!;
        var vacationType = (string)(await JsonAsync(await s.Admin.PostAsJsonAsync("/api/activity-types", new { name = "Férias" }, ct), ct, HttpStatusCode.Created))["id"]!;
        var settings = await JsonAsync(await s.Admin.GetAsync("/api/configuration/settings", ct), ct);
        await JsonAsync(await s.Admin.PutAsJsonAsync("/api/configuration/settings", new
        {
            basedOn = (int)settings["version"]!,
            values = new Dictionary<string, object?>
            {
                ["timeExpense.complementaryTimeClientId"] = (string)firm["id"]!,
                ["timeExpense.vacationMatterId"] = vacationMatter,
                ["timeExpense.vacationActivityTypeId"] = vacationType,
            },
        }, ct), ct);
        await JsonAsync(await s.Admin.PostAsJsonAsync("/api/firm-holidays", new { date = monday.AddDays(2), name = "Feriado fictício" }, ct), ct, HttpStatusCode.Created);

        // Two weeks: 10 weekdays less the holiday; 8 hours each.
        var created = await JsonAsync(await s.Lawyer.PostAsJsonAsync("/api/scheduled-vacations", new { from = monday, to = monday.AddDays(13) }, ct), ct, HttpStatusCode.Created);
        var days = created["days"]!.AsArray();
        Assert.Equal(9, days.Count(d => (bool)d!["ok"]!));
        var range = $"from={monday:yyyy-MM-dd}&to={monday.AddDays(13):yyyy-MM-dd}";
        var list = await s.Lawyer.GetFromJsonAsync<JsonObject>($"/api/time-entries?{range}", ct);
        Assert.Equal((9, 9 * 480L), ((int)list!["total"]!, (long)list["totals"]!["minutes"]!));
        var vacation = created["vacation"]!;

        // Shortened to the first week: the second week's entries go.
        var shorter = await JsonAsync(await s.Lawyer.PutAsJsonAsync($"/api/scheduled-vacations/{(string)vacation["id"]!}",
            new { version = (int)vacation["version"]!, from = monday, to = monday.AddDays(4) }, ct), ct);
        Assert.Empty(shorter["days"]!.AsArray()); // nothing refused
        Assert.Equal(4, (int)(await s.Lawyer.GetFromJsonAsync<JsonObject>($"/api/time-entries?{range}", ct))!["total"]!);

        // Canceled: every entry goes.
        await JsonAsync(await s.Lawyer.PostAsJsonAsync($"/api/scheduled-vacations/{(string)vacation["id"]!}/cancel",
            new { version = (int)shorter["vacation"]!["version"]! }, ct), ct);
        Assert.Equal(0, (int)(await s.Lawyer.GetFromJsonAsync<JsonObject>($"/api/time-entries?{range}", ct))!["total"]!);

        // Carla's vacations are not Bruno's to schedule.
        Assert.Equal(HttpStatusCode.Forbidden, (await s.Lawyer.PostAsJsonAsync("/api/scheduled-vacations", new { professionalId = s.Carla, from = monday, to = monday }, ct)).StatusCode);
    }

    private sealed record Setup(
        WebApplicationFactory<Program> Factory, HttpClient Admin, HttpClient Lawyer, string Bruno, string Carla, string ClientId, string MatterId, string ActivityTypeId);

    private sealed record EntryRequest(
        int? version, string professionalId, string matterId, string activityTypeId, string workedOn, int minutes, string narrative, string? note, bool billable,
        string? billedAsProfessionalId = null);

    private static EntryRequest Entry(Setup s, DateOnly day, int minutes, string narrative, bool billable = true) =>
        new(null, s.Bruno, s.MatterId, s.ActivityTypeId, day.ToString("yyyy-MM-dd"), minutes, narrative, null, billable);

    /// <summary>
    /// A Tenant with a Category, two Professionals (Bruno, linked to the lawyer's sign-in, and Carla, without one), a Client, a
    /// Matter and an Activity Type.
    /// </summary>
    private async Task<Setup> StartAsync(string tenant)
    {
        var ct = TestContext.Current.CancellationToken;
        var factory = new ApiFactory(database).WithWebHostBuilder(b => b.ConfigureTestServices(services => services.AddSingleton<TimeProvider>(new FixedClock())));
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<TenantProvisioner>().ProvisionAsync(tenant, $"Synthetic Firm {tenant}", ct);
        }

        var admin = factory.CreateClient().As("ana.admin", tenant, "tenant-admin", "user");
        var lawyer = factory.CreateClient().As("bruno.lawyer", tenant, "user");
        var category = (string)(await JsonAsync(await admin.PostAsJsonAsync("/api/professional-categories", new { code = "ADV", name = "Advogado" }, ct), ct, HttpStatusCode.Created))["id"]!;

        async Task<string> ProfessionalAsync(string name, string cpf, string initials, string? login)
        {
            var person = (string)(await JsonAsync(await admin.PostAsJsonAsync("/api/persons", new { kind = "Individual", name, taxId = cpf }, ct), ct, HttpStatusCode.Created))["id"]!;
            var professional = await JsonAsync(await admin.PostAsJsonAsync("/api/professionals",
                new { personId = person, initials, startedOn = "2024-01-02", login, period = new { officeId = await StaffReferences.OfficeAsync(admin), practiceGroupId = await StaffReferences.PracticeGroupAsync(admin), categoryId = category, partner = false, dailyHours = 8m } }, ct), ct, HttpStatusCode.Created);
            return (string)professional["id"]!;
        }

        var bruno = await ProfessionalAsync("Bruno Fictício", "39053344705", "BF", "bruno.lawyer");
        var carla = await ProfessionalAsync("Carla Fictícia", "11144477735", "CF", null);
        var client = await JsonAsync(await admin.PostAsJsonAsync("/api/clients", new
        {
            person = new { kind = "Company", name = "Empresa Fictícia Ltda", taxId = "11222333000181", addresses = new[] { new { street = "Rua Exemplo", municipalityCode = "3550308", main = true } } },
        }, ct), ct, HttpStatusCode.Created);
        var matter = await JsonAsync(await admin.PostAsJsonAsync("/api/matters", new { clientId = (string)client["id"]!, title = "Consultoria Fictícia", openedOn = "2024-01-02" }, ct), ct, HttpStatusCode.Created);
        var type = (string)(await JsonAsync(await admin.PostAsJsonAsync("/api/activity-types", new { name = "Pesquisa" }, ct), ct, HttpStatusCode.Created))["id"]!;
        return new Setup(factory, admin, lawyer, bruno, carla, (string)client["id"]!, (string)matter["id"]!, type);
    }

    private static async Task AssertProblemAsync(Task<HttpResponseMessage> call, string code, CancellationToken ct)
    {
        var response = await call;
        var body = await response.Content.ReadAsStringAsync(ct);
        Assert.True(response.StatusCode == HttpStatusCode.UnprocessableEntity, $"{response.StatusCode}: {body}");
        Assert.Contains($"\"{code}\"", body, StringComparison.Ordinal);
    }

    private static async Task<JsonObject> JsonAsync(HttpResponseMessage response, CancellationToken ct, HttpStatusCode expected = HttpStatusCode.OK)
    {
        var body = await response.Content.ReadAsStringAsync(ct);
        Assert.True(response.StatusCode == expected, $"{response.StatusCode}: {body}");
        return JsonNode.Parse(body)!.AsObject();
    }
}
