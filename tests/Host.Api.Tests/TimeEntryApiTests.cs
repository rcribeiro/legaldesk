using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using LegalDesk.Modules.Legal.Domain;
using LegalDesk.Modules.Legal.Infrastructure;
using LegalDesk.Modules.TimeExpense.Domain;
using LegalDesk.Modules.TimeExpense.Infrastructure;
using LegalDesk.Platform.Tenancy;
using LegalDesk.TestSupport;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace LegalDesk.Host.Api.Tests;

/// <summary>Time Entries and Activity Types: recording, editing, deleting and the rules every save follows (docs/specs/time-entries.md, ADR-0034). Synthetic data only.</summary>
public sealed class TimeEntryApiTests(DatabaseFixture database) : TimeEntryApiTestBase(database)
{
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
    public async Task Narrative_suggestions_are_the_timekeepers_own_on_the_matter_and_the_activity_types_default()
    {
        // docs/specs/timesheet-productivity.md §3.5, Acceptance Example 8.
        var s = await StartAsync("te_suggest");
        await using var _ = s.Factory;
        var ct = TestContext.Current.CancellationToken;
        var type = await JsonAsync(await s.Admin.GetAsync($"/api/activity-types/{s.ActivityTypeId}", ct), ct);
        var updated = await JsonAsync(await s.Admin.PutAsJsonAsync($"/api/activity-types/{s.ActivityTypeId}",
            new { version = (int)type["version"]!, name = "Pesquisa", active = true, defaultNarrative = "Pesquisa de jurisprudência" }, ct), ct);
        Assert.Equal("Pesquisa de jurisprudência", (string)updated["defaultNarrative"]!);
        await AssertProblemAsync(s.Admin.PutAsJsonAsync($"/api/activity-types/{s.ActivityTypeId}",
            new { version = (int)updated["version"]!, name = "Pesquisa", active = true, defaultNarrative = new string('x', 4001) }, ct), "too-long", ct);

        await JsonAsync(await s.Lawyer.PostAsJsonAsync("/api/time-entries", Entry(s, Today.AddDays(-3), 30, "Análise do contrato"), ct), ct, HttpStatusCode.Created);
        await JsonAsync(await s.Lawyer.PostAsJsonAsync("/api/time-entries", Entry(s, Today.AddDays(-2), 30, "Reunião com o cliente"), ct), ct, HttpStatusCode.Created);
        await JsonAsync(await s.Lawyer.PostAsJsonAsync("/api/time-entries", Entry(s, Today.AddDays(-1), 30, "Análise do contrato"), ct), ct, HttpStatusCode.Created);
        await JsonAsync(await s.Admin.PostAsJsonAsync("/api/time-entries", Entry(s, Today.AddDays(-1), 30, "Narrativa da Carla") with { professionalId = s.Carla }, ct), ct, HttpStatusCode.Created);

        var mine = await JsonAsync(await s.Lawyer.GetAsync($"/api/time-entries/narrative-suggestions?matterId={s.MatterId}&activityTypeId={s.ActivityTypeId}", ct), ct);
        Assert.Equal(["Análise do contrato", "Reunião com o cliente"], mine["items"]!.AsArray().Select(i => (string)i!));
        Assert.Equal("Pesquisa de jurisprudência", (string)mine["defaultNarrative"]!);
        // Carla's narratives are never Bruno's to see.
        var hers = await JsonAsync(await s.Lawyer.GetAsync($"/api/time-entries/narrative-suggestions?professionalId={s.Carla}&matterId={s.MatterId}", ct), ct);
        Assert.Empty(hers["items"]!.AsArray());
        var asAdmin = await JsonAsync(await s.Admin.GetAsync($"/api/time-entries/narrative-suggestions?professionalId={s.Carla}&matterId={s.MatterId}", ct), ct);
        Assert.Equal(["Narrativa da Carla"], asAdmin["items"]!.AsArray().Select(i => (string)i!));
    }
}
