using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Json.Nodes;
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
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;

namespace LegalDesk.Host.Api.Tests;

/// <summary>
/// The time Widgets and their Datasets (docs/specs/home-dashboard.md §4, §8 Examples 1-7, 9, 22; §7 query counts and batch
/// budget). Today is Wednesday 2026-12-09 in Brasília. Synthetic Tenant: Bruno (bruno.lawyer, 8 h/day since 2026-01) and
/// Carla (no sign-in); Client "Empresa Fictícia Ltda" with Matters "Consultoria Fictícia" and "Contencioso Fictício".
/// </summary>
public sealed class TimeWidgetsApiTests(DatabaseFixture database)
{
    private static readonly DateTimeOffset Wednesday = new(2026, 12, 9, 15, 0, 0, TimeSpan.Zero);

    [Fact]
    public void The_Hours_Target_reads_each_month_s_Professional_Period_and_stops_when_the_Professional_left()
    {
        var category = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;
        var carla = Professional.Create(Guid.NewGuid(), Data(new DateOnly(2026, 12, 1)), new PeriodValues(category, false, 6m), "test", now);
        var december = HoursTarget.ExpectedDays(carla, new(2026, 12, 1), new(2026, 12, 31), HoursTarget.MondayToFriday).ToList();
        Assert.Equal(23, december.Count); // Example 4: 23 working days
        Assert.Equal(138 * 60, december.Sum(d => d.ExpectedMinutes));
        Assert.Empty(HoursTarget.ExpectedDays(carla, new(2026, 11, 23), new(2026, 11, 30), HoursTarget.MondayToFriday)); // before her first period

        // A week across a period change: November at 8 h, December at 7.5 h (450 minutes a day).
        var dora = Professional.Create(Guid.NewGuid(), Data(new DateOnly(2026, 1, 5)), new PeriodValues(category, false, 8m), "test", now);
        dora.Update(Data(new DateOnly(2026, 1, 5)), new PeriodValues(category, false, 7.5m), new DateOnly(2026, 12, 1), "test", now);
        var week = HoursTarget.ExpectedDays(dora, new(2026, 11, 30), new(2026, 12, 6), HoursTarget.MondayToFriday).ToList();
        Assert.Equal([480m, 450m, 450m, 450m, 450m], week.Select(d => d.ExpectedMinutes));

        // Nothing expected before the day the Professional started, though the first period starts on the 1st (I-08).
        var ana = Professional.Create(Guid.NewGuid(), Data(new DateOnly(2026, 11, 26)), new PeriodValues(category, false, 8m), "test", now);
        Assert.Equal([new DateOnly(2026, 11, 26), new DateOnly(2026, 11, 27), new DateOnly(2026, 11, 30)],
            HoursTarget.ExpectedDays(ana, new(2026, 11, 1), new(2026, 11, 30), HoursTarget.MondayToFriday).Select(d => d.Day));

        // The same through the Office calendars every screen and the reminders use, with a real holiday (20/11, dated).
        var bia = Professional.Create(Guid.NewGuid(), Data(new DateOnly(2026, 11, 12)), new PeriodValues(category, false, 8m), "test", now);
        var calendars = new LegalDesk.Platform.Calendar.Contracts.BusinessCalendars(
            new LegalDesk.Platform.Calendar.Contracts.BusinessCalendar([new(new DateOnly(2026, 11, 20), false, "Consciência Negra")]));
        Assert.Equal(
            [new DateOnly(2026, 11, 12), new DateOnly(2026, 11, 13), new DateOnly(2026, 11, 16), new DateOnly(2026, 11, 17), new DateOnly(2026, 11, 18), new DateOnly(2026, 11, 19)],
            HoursTarget.ExpectedDays(bia, new(2026, 11, 1), new(2026, 11, 20), calendars).Select(d => d.Day));

        // Nothing expected after the day the Professional left.
        dora.Deactivate(new DateOnly(2026, 12, 2), "Saiu", "test", now);
        Assert.Equal(2, HoursTarget.ExpectedDays(dora, new(2026, 12, 1), new(2026, 12, 31), HoursTarget.MondayToFriday).Count());

        Assert.Equal(440, HoursTarget.WholeMinutes(439.5m)); // half up
        Assert.Equal(0m, HoursTarget.Missing(480m, 510m));
    }

    [Fact]
    public async Task Bruno_gets_his_Profile_default_and_his_hours_against_the_target()
    {
        var s = await StartAsync("tw_target");
        await using var _ = s.Api;
        var ct = TestContext.Current.CancellationToken;
        await RecordAsync(s, ct, (new(2026, 12, 7), 480), (new(2026, 12, 8), 390), (new(2026, 12, 9), 120));

        // Example 1.
        var layout = (await s.Lawyer.GetFromJsonAsync<JsonObject>("/api/dashboard", ct))!;
        Assert.True((bool)layout["isDefault"]!);
        Assert.Equal(["time.my-hours-target", "time.missing-time", "time.my-hours-by-matter"], layout["widgets"]!.AsArray().Select(w => (string)w!["key"]!));
        Assert.DoesNotContain("time.my-hours-target", (await s.Admin.GetFromJsonAsync<JsonArray>("/api/dashboard/catalogue", ct))!.Select(w => (string)w!["key"]!));

        // Example 2: this week.
        var week = (await BatchAsync(s.Lawyer, ct, new { key = "time.my-hours-target" }))["time.my-hours-target"]["data"]!;
        Assert.Equal(990, (int)week["recordedMinutes"]!);
        Assert.Equal(2400, (int)week["targetMinutes"]!);
        Assert.Equal(1440, (int)week["targetToDateMinutes"]!);
        Assert.Equal("behind", (string)week["status"]!);
        Assert.Equal(450, (int)week["behindMinutes"]!);
        Assert.Equal("2026-12-07", (string)week["from"]!);

        // Example 3: this month.
        var month = (await BatchAsync(s.Lawyer, ct, new { key = "time.my-hours-target", settings = new { period = "month" } }))["time.my-hours-target"];
        Assert.Equal(184 * 60, (int)month["data"]!["targetMinutes"]!);
        Assert.Equal(56 * 60, (int)month["data"]!["targetToDateMinutes"]!);
        Assert.Equal("/time-entries?from=2026-12-01&to=2026-12-31", (string)month["link"]!);

        // Example 9: nothing in the request chooses whose hours.
        var forged = await BatchAsync(s.Lawyer, ct, new { key = "time.my-hours-target", settings = new { professionalId = s.Carla } });
        Assert.Equal("invalid-setting", (string)forged["time.my-hours-target"]["error"]!);
    }

    [Fact]
    public async Task Missing_Time_lists_past_working_days_of_the_open_window_newest_first()
    {
        var s = await StartAsync("tw_missing");
        await using var _ = s.Api;
        var ct = TestContext.Current.CancellationToken;
        await RecordAsync(s, ct,
            (new(2026, 12, 1), 420), (new(2026, 12, 3), 480), (new(2026, 12, 4), 480), (new(2026, 12, 5), 60),
            (new(2026, 12, 7), 480), (new(2026, 12, 8), 390), (new(2026, 12, 9), 120));

        // Example 5: today and weekends are left out.
        var data = (await BatchAsync(s.Lawyer, ct, new { key = "time.missing-time" }))["time.missing-time"]["data"]!;
        Assert.Equal(["2026-12-08", "2026-12-02", "2026-12-01"], data["days"]!.AsArray().Select(d => (string)d!["day"]!));
        Assert.Equal([90, 480, 60], data["days"]!.AsArray().Select(d => (int)d!["missingMinutes"]!));
        Assert.Equal("/time-entries?from=2026-12-02&day=2026-12-02", (string)data["days"]![1]!["link"]!);
        Assert.Equal(0, (int)data["more"]!);

        // Example 6: on the 1st, the whole previous month (Bruno recorded nothing in November: 21 days, 8 shown).
        s.Time.Now = new DateTimeOffset(2026, 12, 1, 15, 0, 0, TimeSpan.Zero);
        var november = (await BatchAsync(s.Lawyer, ct, new { key = "time.missing-time" }))["time.missing-time"]["data"]!;
        Assert.Equal("2026-11-30", (string)november["days"]![0]!["day"]!);
        Assert.Equal(8, november["days"]!.AsArray().Count);
        Assert.Equal(21 - 8, (int)november["more"]!);
    }

    [Fact]
    public async Task Missing_Time_starts_at_the_first_open_day_of_the_Cut_off_reopened_by_unlocks_and_skips_Firm_Holidays()
    {
        var s = await StartAsync("tw_cutoff");
        await using var _ = s.Api;
        var ct = TestContext.Current.CancellationToken;
        await RecordAsync(s, ct,
            (new(2026, 12, 1), 420), (new(2026, 12, 3), 480), (new(2026, 12, 4), 480), (new(2026, 12, 5), 60),
            (new(2026, 12, 7), 480), (new(2026, 12, 8), 390), (new(2026, 12, 9), 120));
        var settings = await JsonAsync(await s.Admin.GetAsync("/api/configuration/settings", ct), ct);
        await JsonAsync(await s.Admin.PutAsJsonAsync("/api/configuration/settings",
            new { basedOn = (int)settings["version"]!, values = new Dictionary<string, object?> { ["timeExpense.cutoff.weekly"] = "monday" } }, ct), ct);

        // Example 19: a weekly cut-off (Monday to Sunday, no tolerance): on Wednesday 2026-12-09 the open period starts on
        // Monday 2026-12-07, so only 2026-12-08 is listed; 2026-12-01 and 2026-12-02 are closed and left out.
        var data = (await BatchAsync(s.Lawyer, ct, new { key = "time.missing-time" }))["time.missing-time"]["data"]!;
        Assert.Equal(["2026-12-08"], data["days"]!.AsArray().Select(d => (string)d!["day"]!));
        void ForgetWidgetResults() => ((MemoryCache)s.Api.Services.GetRequiredService<IMemoryCache>()).Clear(); // results are cached for 60 s

        // A Cut-off Unlock of the week from 2026-11-30 for Bruno, valid until 2026-12-11: the window starts on 2026-11-30, so
        // 2026-12-01 and 2026-12-02 are listed again (and Monday 2026-11-30, with nothing recorded).
        await JsonAsync(await s.Admin.PostAsJsonAsync("/api/cutoff-unlocks",
            new { professionalId = s.Bruno, from = "2026-11-30", to = "2026-12-06", until = "2026-12-11T18:00", reason = "Semana em viagem" }, ct), ct, HttpStatusCode.Created);
        ForgetWidgetResults();
        data = (await BatchAsync(s.Lawyer, ct, new { key = "time.missing-time" }))["time.missing-time"]["data"]!;
        Assert.Equal(["2026-12-08", "2026-12-02", "2026-12-01", "2026-11-30"], data["days"]!.AsArray().Select(d => (string)d!["day"]!));

        // A Firm Holiday is no working day: Tuesday 2026-12-08 drops out of Missing Time and of the Hours Target.
        await JsonAsync(await s.Admin.PostAsJsonAsync("/api/firm-holidays", new { date = "2026-12-08", name = "Feriado municipal fictício" }, ct), ct, HttpStatusCode.Created);
        ForgetWidgetResults();
        data = (await BatchAsync(s.Lawyer, ct, new { key = "time.missing-time" }))["time.missing-time"]["data"]!;
        Assert.Equal(["2026-12-02", "2026-12-01", "2026-11-30"], data["days"]!.AsArray().Select(d => (string)d!["day"]!));
    }

    [Fact]
    public async Task Hours_by_Matter_show_the_longest_first_and_fold_the_rest_into_Outros()
    {
        var s = await StartAsync("tw_matters");
        await using var _ = s.Api;
        var ct = TestContext.Current.CancellationToken;
        var contencioso = await MatterAsync(s, "Contencioso Fictício", ct);
        await RecordAsync(s, ct, (new(2026, 12, 1), 360), (new(2026, 12, 2), 240));
        await RecordAsync(s with { MatterId = contencioso }, ct, (new(2026, 12, 3), 390));

        // Example 7.
        var bars = (await BatchAsync(s.Lawyer, ct, new { key = "time.my-hours-by-matter" }))["time.my-hours-by-matter"];
        var categories = bars["data"]!["categories"]!.AsArray();
        Assert.Equal(["Consultoria Fictícia", "Contencioso Fictício"], categories.Select(c => (string)c!["label"]!));
        Assert.Equal([600m, 390m], categories.Select(c => (decimal)c!["value"]!));
        Assert.Equal("minutes", (string)bars["data"]!["unit"]!);
        Assert.Equal($"/time-entries?from=2026-12-01&to=2026-12-31&matterId={s.MatterId}", (string)categories[0]!["link"]!);

        // With 9 Matters: 7 bars and Outros, and the total is the month's minutes.
        var other = s with { Lawyer = s.Api.CreateClient().As("eva.lawyer", "tw_matters", "user") };
        other = other with { Bruno = await ProfessionalAsync(s, "Eva Fictícia", "52998224725", "EF", "eva.lawyer", ct) };
        for (var i = 0; i < 9; i++)
        {
            var matter = await MatterAsync(s, $"Caso Fictício {i}", ct);
            await RecordAsync(other with { MatterId = matter }, ct, (new(2026, 12, 2 + (i % 5)), 30 + (i * 10)));
        }

        var nine = (await BatchAsync(other.Lawyer, ct, new { key = "time.my-hours-by-matter" }))["time.my-hours-by-matter"]["data"]!;
        Assert.Equal(8, nine["categories"]!.AsArray().Count);
        Assert.Equal("__others__", (string)nine["categories"]![7]!["key"]!);
        Assert.Equal(9, (int)nine["count"]!);
        Assert.Equal(Enumerable.Range(0, 9).Sum(i => 30 + (i * 10)), (decimal)nine["total"]!);
        Assert.Equal((decimal)nine["total"]!, nine["categories"]!.AsArray().Sum(c => (decimal)c!["value"]!));
    }

    [Fact]
    public async Task Each_time_Widget_runs_at_most_two_queries_and_the_month_s_days_are_queried_once_per_batch()
    {
        QueryCounter.Start();
        var s = await StartAsync("tw_queries");
        await using var _ = s.Api;
        var ct = TestContext.Current.CancellationToken;
        await RecordAsync(s, ct, (new(2026, 12, 1), 420), (new(2026, 12, 8), 390));

        // Example 22: "Minhas horas x meta" (month) and "Timesheets atrasados" share the professional-days query.
        // The Tenant's calendar (Firm Holidays) is cached like its configuration: loaded once, then shared by every Widget.
        Assert.Equal(HttpStatusCode.OK, (await s.Lawyer.GetAsync("/api/business-days?from=2026-12-01&to=2026-12-31", ct)).StatusCode);
        await BatchAsync(s.Lawyer, ct, new { key = "time.my-hours-target", settings = new { period = "month" } }, new { key = "time.missing-time" });
        Assert.Equal(2, QueryCounter.Of("tw_queries", "time.my-hours-target") + QueryCounter.Of("tw_queries", "time.missing-time"));

        await BatchAsync(s.Lawyer, ct, new { key = "time.my-hours-by-matter" });
        Assert.InRange(QueryCounter.Of("tw_queries", "time.my-hours-by-matter"), 1, 2);
    }

    [Fact]
    [ScopeParity("time-entries")]
    [ScopeParity("professional-days")]
    public async Task The_time_Datasets_count_exactly_what_the_time_entries_list_shows_each_User()
    {
        var s = await StartAsync("tw_parity");
        await using var _ = s.Api;
        var ct = TestContext.Current.CancellationToken;
        await RecordAsync(s, ct, (new(2026, 12, 1), 420), (new(2026, 12, 2), 60));
        await RecordAsync(s with { Bruno = s.Carla }, ct, (new(2026, 12, 1), 300), (new(2026, 12, 4), 30));

        // Fábio acts as Faturista (time-entries.view-all); Bruno as Advogado (his own time only).
        var profiles = (await s.Admin.GetFromJsonAsync<JsonArray>("/api/access/profiles", ct))!;
        var clerk = (string)profiles.Single(p => (string?)p!["builtInKey"] == BuiltInProfiles.BillingClerk)!["id"]!;
        Assert.True((await s.Admin.PutAsJsonAsync("/api/access/users/fabio.billing/profiles", new { profileIds = new[] { clerk } }, ct)).IsSuccessStatusCode);
        var fabio = s.Api.CreateClient().As("fabio.billing", "tw_parity", "user");

        foreach (var (login, client) in new[] { ("bruno.lawyer", s.Lawyer), ("fabio.billing", fabio) })
        {
            var list = (await client.GetFromJsonAsync<JsonObject>("/api/time-entries?from=2026-12-01&to=2026-12-31&pageSize=1", ct))!;
            await using var scope = s.Api.Services.CreateTenantScope("tw_parity");
            var access = await scope.ServiceProvider.GetRequiredService<IAccess>().OfAsync(
                new ClaimsPrincipal(new ClaimsIdentity([new Claim(LegalDeskClaims.UserName, login), new Claim(LegalDeskClaims.Tenant, "tw_parity")], "test", LegalDeskClaims.UserName, LegalDeskClaims.Roles)), ct);
            var datasets = scope.ServiceProvider.GetServices<IDataset>().ToDictionary(d => d.Key);
            var period = new DateRange(new(2026, 12, 1), new(2026, 12, 31));

            var entries = await datasets["time-entries"].QueryAsync(new DatasetQuery([], [DatasetMeasure.Count, DatasetMeasure.Sum("minutes")], Period: period), access, ct);
            Assert.Equal((int)list["total"]!, (int)entries.Rows.Sum(r => r.Measures[0]));
            Assert.Equal((int)list["totals"]!["minutes"]!, (int)entries.Rows.Sum(r => r.Measures[1]));

            var days = await datasets["professional-days"].QueryAsync(new DatasetQuery([], [DatasetMeasure.Sum("recordedMinutes")], Period: period), access, ct);
            Assert.Equal((int)list["totals"]!["minutes"]!, (int)days.Rows.Sum(r => r.Measures[0]));
        }
    }

    [Fact]
    public async Task On_a_medium_Tenant_each_time_Widget_still_runs_at_most_two_queries()
    {
        QueryCounter.Start();
        var s = await StartAsync("tw_budget");
        await using var _ = s.Api;
        var ct = TestContext.Current.CancellationToken;
        await SeedMediumTenantAsync(s, ct);

        // The Tenant's calendar (Firm Holidays) is cached like its configuration: loaded once, then shared by every Widget.
        Assert.Equal(HttpStatusCode.OK, (await s.Lawyer.GetAsync("/api/business-days?from=2026-12-01&to=2026-12-31", ct)).StatusCode);
        // Warm the server with another User's batch; Bruno's then starts with a cold cache. The wall-clock budget (spec §7)
        // is the nightly performance run's: here the structure is checked, which is what keeps it.
        var gil = await LawyerWithProfessionalAsync(s, "gil.lawyer", "Gil Fictício", "71428793860", "GF", ct);
        await BatchAsync(gil, ct, new { key = "time.my-hours-target", settings = new { period = "month" } }, new { key = "time.my-hours-by-matter" });
        var lines = await BatchAsync(s.Lawyer, ct,
            new { key = "time.my-hours-target", settings = new { period = "month" } }, new { key = "time.missing-time" }, new { key = "time.my-hours-by-matter" });
        Assert.All(lines.Values, l => Assert.Null(l["error"]));
        Assert.Equal(2, QueryCounter.Of("tw_budget", "time.my-hours-target") + QueryCounter.Of("tw_budget", "time.missing-time") - 2); // 2 for Gil's, 2 shared for Bruno's
        Assert.InRange(QueryCounter.Of("tw_budget", "time.my-hours-by-matter"), 2, 4); // at most 2 per run, two runs
    }

    [Fact]
    public async Task Two_partners_and_a_billing_clerk_who_all_see_everyone_s_time_each_get_their_own_hours()
    {
        var s = await StartAsync("tw_mine");
        await using var _ = s.Api;
        var ct = TestContext.Current.CancellationToken;
        var profiles = (await s.Admin.GetFromJsonAsync<JsonArray>("/api/access/profiles", ct))!;
        string ProfileId(string key) => (string)profiles.Single(p => (string?)p!["builtInKey"] == key)!["id"]!;
        await AssignAsync(s, "bruno.lawyer", ProfileId(BuiltInProfiles.Partner), ct);
        var paula = await LawyerWithProfessionalAsync(s, "paula.partner", "Paula Fictícia", "52998224725", "PF", ct);
        await AssignAsync(s, "paula.partner", ProfileId(BuiltInProfiles.Partner), ct);
        var fabio = await LawyerWithProfessionalAsync(s, "fabio.billing", "Fábio Fictício", "71428793860", "FF", ct);
        await AssignAsync(s, "fabio.billing", ProfileId(BuiltInProfiles.BillingClerk), ct);
        var ids = await ProfessionalIdsAsync(s, ct);
        await RecordAsync(s, ct, (new(2026, 12, 1), 60));
        await RecordAsync(s with { Bruno = ids["PF"] }, ct, (new(2026, 12, 1), 120));
        await RecordAsync(s with { Bruno = ids["FF"] }, ct, (new(2026, 12, 1), 180));

        foreach (var (client, minutes) in new[] { (s.Lawyer, 60m), (paula, 120m), (fabio, 180m) })
        {
            var lines = await BatchAsync(client, ct, new { key = "time.my-hours-by-matter" }, new { key = "time.my-hours-target", settings = new { period = "month" } });
            Assert.Equal(minutes, (decimal)lines["time.my-hours-by-matter"]["data"]!["total"]!);
            Assert.Equal((int)minutes, (int)lines["time.my-hours-target"]["data"]!["recordedMinutes"]!);
        }
    }

    private static async Task AssignAsync(Setup s, string login, string profileId, CancellationToken ct) =>
        await JsonAsync(await s.Admin.PutAsJsonAsync($"/api/access/users/{login}/profiles", new { profileIds = new[] { profileId } }, ct), ct);

    private static async Task<Dictionary<string, string>> ProfessionalIdsAsync(Setup s, CancellationToken ct)
    {
        await using var scope = s.Api.Services.CreateTenantScope(TenantOf(s));
        var db = scope.ServiceProvider.GetRequiredService<TimeExpenseDbContext>();
        return await db.Professionals.ToDictionaryAsync(p => p.Initials, p => p.Id.ToString(), ct);
    }

    private static string TenantOf(Setup s) => s.Lawyer.DefaultRequestHeaders.GetValues("X-Test-Tenant").Single();

    /// <summary>A User linked to a new Professional (8 h/day since 2026-01), signed in with the user role.</summary>
    private static async Task<HttpClient> LawyerWithProfessionalAsync(Setup s, string login, string name, string cpf, string initials, CancellationToken ct)
    {
        await ProfessionalAsync(s, name, cpf, initials, login, ct);
        return s.Api.CreateClient().As(login, TenantOf(s), "user");
    }

    /// <summary>30 Professionals with three entries a working day over three months: about 5,700 Time Entries.</summary>
    private static async Task SeedMediumTenantAsync(Setup s, CancellationToken ct)
    {
        await using var scope = s.Api.Services.CreateTenantScope("tw_budget");
        var db = scope.ServiceProvider.GetRequiredService<TimeExpenseDbContext>();
        var category = db.Categories.Select(c => c.Id).First();
        var now = DateTimeOffset.UtcNow;
        var people = new List<Guid> { Guid.Parse(s.Bruno), Guid.Parse(s.Carla) };
        for (var i = 0; i < 28; i++)
        {
            var p = Professional.Create(Guid.Parse(s.PersonId), new ProfessionalData($"M{i:00}", null, null, false, new DateOnly(2026, 1, 5), null, null, null),
                new PeriodValues(category, false, 8m), "seed", now);
            db.Professionals.Add(p);
            people.Add(p.Id);
        }

        await db.SaveChangesAsync(ct);
        for (var day = new DateOnly(2026, 9, 1); day <= new DateOnly(2026, 12, 9); day = day.AddDays(1))
        {
            if (!HoursTarget.MondayToFriday(day))
            {
                continue;
            }

            foreach (var professional in people)
            {
                for (var k = 0; k < 3; k++)
                {
                    db.TimeEntries.Add(TimeEntry.Create(new TimeEntryData(professional, Guid.Parse(s.MatterId), Guid.Parse(s.ActivityTypeId), day, 150, "Trabalho fictício", null, true), "seed", now));
                }
            }

            await db.SaveChangesAsync(ct);
            db.ChangeTracker.Clear();
        }
    }

    private static ProfessionalData Data(DateOnly startedOn) => new("XX", null, null, false, startedOn, null, null, null);

    private static async Task<Dictionary<string, JsonObject>> BatchAsync(HttpClient client, CancellationToken ct, params object[] widgets)
    {
        var response = await client.PostAsJsonAsync("/api/dashboard/data", new { widgets }, ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadAsStringAsync(ct)).Split('\n', StringSplitOptions.RemoveEmptyEntries)
            .Select(l => JsonNode.Parse(l)!.AsObject())
            .ToDictionary(l => (string)l["key"]!);
    }

    private static async Task RecordAsync(Setup s, CancellationToken ct, params (DateOnly Day, int Minutes)[] entries)
    {
        foreach (var (day, minutes) in entries)
        {
            var response = await s.Admin.PostAsJsonAsync("/api/time-entries", new
            {
                professionalId = s.Bruno,
                matterId = s.MatterId,
                activityTypeId = s.ActivityTypeId,
                workedOn = day.ToString("yyyy-MM-dd"),
                minutes,
                narrative = "Trabalho fictício",
                billable = true,
            }, ct);
            Assert.True(response.StatusCode == HttpStatusCode.Created, await response.Content.ReadAsStringAsync(ct));
        }
    }

    private static async Task<string> MatterAsync(Setup s, string title, CancellationToken ct) =>
        (string)(await JsonAsync(await s.Admin.PostAsJsonAsync("/api/matters", new { clientId = s.ClientId, title, openedOn = "2024-01-02" }, ct), ct, HttpStatusCode.Created))["id"]!;

    private static async Task<string> ProfessionalAsync(Setup s, string name, string cpf, string initials, string? login, CancellationToken ct)
    {
        var person = (string)(await JsonAsync(await s.Admin.PostAsJsonAsync("/api/persons", new { kind = "Individual", name, taxId = cpf }, ct), ct, HttpStatusCode.Created))["id"]!;
        var professional = await JsonAsync(await s.Admin.PostAsJsonAsync("/api/professionals",
            new { personId = person, initials, startedOn = "2026-01-05", login, period = new { officeId = await StaffReferences.OfficeAsync(s.Admin), practiceGroupId = await StaffReferences.PracticeGroupAsync(s.Admin), categoryId = s.CategoryId, partner = false, dailyHours = 8m } }, ct), ct, HttpStatusCode.Created);
        return (string)professional["id"]!;
    }

    private sealed record Setup(
        WebApplicationFactory<Program> Api, FixedTime Time, HttpClient Admin, HttpClient Lawyer, string Bruno, string Carla, string ClientId, string MatterId,
        string ActivityTypeId, string CategoryId, string PersonId);

    /// <summary>Today is whatever the test says (Brasília is UTC-3, so 15:00 UTC is midday).</summary>
    internal sealed class FixedTime(DateTimeOffset now) : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = now;

        public override DateTimeOffset GetUtcNow() => Now;
    }

    private async Task<Setup> StartAsync(string tenant)
    {
        var ct = TestContext.Current.CancellationToken;
        var time = new FixedTime(Wednesday);
        var api = new ApiFactory(database).WithWebHostBuilder(b => b.ConfigureTestServices(services => services.AddSingleton<TimeProvider>(time)));
        await using (var scope = api.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<TenantProvisioner>().ProvisionAsync(tenant, $"Synthetic Firm {tenant}", ct);
        }

        var admin = api.CreateClient().As("ana.admin", tenant, "tenant-admin", "user");
        var lawyer = api.CreateClient().As("bruno.lawyer", tenant, "user");
        var category = (string)(await JsonAsync(await admin.PostAsJsonAsync("/api/professional-categories", new { code = "ADV", name = "Advogado" }, ct), ct, HttpStatusCode.Created))["id"]!;
        var partial = new Setup(api, time, admin, lawyer, "", "", "", "", "", category, "");
        var brunoPerson = (string)(await JsonAsync(await admin.PostAsJsonAsync("/api/persons", new { kind = "Individual", name = "Bruno Fictício", taxId = "39053344705" }, ct), ct, HttpStatusCode.Created))["id"]!;
        var bruno = (string)(await JsonAsync(await admin.PostAsJsonAsync("/api/professionals",
            new { personId = brunoPerson, initials = "BF", startedOn = "2026-01-05", login = "bruno.lawyer", period = new { officeId = await StaffReferences.OfficeAsync(admin), practiceGroupId = await StaffReferences.PracticeGroupAsync(admin), categoryId = category, partner = false, dailyHours = 8m } }, ct), ct, HttpStatusCode.Created))["id"]!;
        var carla = await ProfessionalAsync(partial, "Carla Fictícia", "11144477735", "CF", null, ct);
        var client = await JsonAsync(await admin.PostAsJsonAsync("/api/clients", new
        {
            person = new { kind = "Company", name = "Empresa Fictícia Ltda", taxId = "11222333000181", addresses = new[] { new { street = "Rua Exemplo", municipalityCode = "3550308", main = true } } },
        }, ct), ct, HttpStatusCode.Created);
        var matter = await JsonAsync(await admin.PostAsJsonAsync("/api/matters", new { clientId = (string)client["id"]!, title = "Consultoria Fictícia", openedOn = "2024-01-02" }, ct), ct, HttpStatusCode.Created);
        var type = (string)(await JsonAsync(await admin.PostAsJsonAsync("/api/activity-types", new { name = "Pesquisa" }, ct), ct, HttpStatusCode.Created))["id"]!;
        return new Setup(api, time, admin, lawyer, bruno, carla, (string)client["id"]!, (string)matter["id"]!, type, category, brunoPerson);
    }

    private static async Task<JsonObject> JsonAsync(HttpResponseMessage response, CancellationToken ct, HttpStatusCode expected = HttpStatusCode.OK)
    {
        var body = await response.Content.ReadAsStringAsync(ct);
        Assert.True(response.StatusCode == expected, $"{response.StatusCode}: {body}");
        return JsonNode.Parse(body)!.AsObject();
    }
}
