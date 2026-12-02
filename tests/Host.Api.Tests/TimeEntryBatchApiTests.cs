using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using LegalDesk.TestSupport;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace LegalDesk.Host.Api.Tests;

/// <summary>Time Entries in batches: repeat, copy a week, copy to Matters, the month calendar and Scheduled Vacations (docs/specs/timesheet-productivity.md). Synthetic data only.</summary>
public sealed class TimeEntryBatchApiTests(DatabaseFixture database) : TimeEntryApiTestBase(database)
{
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
        Assert.Contains(ExportClient.H("copied"), (await s.Lawyer.ExportStringAsync("time-entries", range, ct)).Split("\r\n")[0], StringComparison.Ordinal);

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
        // Not billable ("Effect"): time off is never billed.
        Assert.All(list["items"]!.AsArray(), e => Assert.False((bool)e!["billable"]!));
        var vacation = created["vacation"]!;

        // Shortened to the first week: the second week's entries go.
        var shorter = await JsonAsync(await s.Lawyer.PutAsJsonAsync($"/api/scheduled-vacations/{(string)vacation["id"]!}",
            new { version = (int)vacation["version"]!, from = monday, to = monday.AddDays(4) }, ct), ct);
        Assert.Empty(shorter["days"]!.AsArray()); // nothing refused
        Assert.Equal(4, (int)(await s.Lawyer.GetFromJsonAsync<JsonObject>($"/api/time-entries?{range}", ct))!["total"]!);

        // Lengthened again: the days that join are not billable either, and those kept stay so.
        var longer = await JsonAsync(await s.Lawyer.PutAsJsonAsync($"/api/scheduled-vacations/{(string)vacation["id"]!}",
            new { version = (int)shorter["vacation"]!["version"]!, from = monday, to = monday.AddDays(8) }, ct), ct);
        Assert.DoesNotContain(longer["days"]!.AsArray(), d => !(bool)d!["ok"]!);
        var lengthened = await s.Lawyer.GetFromJsonAsync<JsonObject>($"/api/time-entries?{range}", ct);
        Assert.Equal(6, (int)lengthened!["total"]!); // the first week less the holiday, and the next Monday and Tuesday
        Assert.All(lengthened["items"]!.AsArray(), e => Assert.False((bool)e!["billable"]!));

        // Canceled: every entry goes.
        await JsonAsync(await s.Lawyer.PostAsJsonAsync($"/api/scheduled-vacations/{(string)vacation["id"]!}/cancel",
            new { version = (int)longer["vacation"]!["version"]! }, ct), ct);
        Assert.Equal(0, (int)(await s.Lawyer.GetFromJsonAsync<JsonObject>($"/api/time-entries?{range}", ct))!["total"]!);

        // Carla's vacations are not Bruno's to schedule.
        Assert.Equal(HttpStatusCode.Forbidden, (await s.Lawyer.PostAsJsonAsync("/api/scheduled-vacations", new { professionalId = s.Carla, from = monday, to = monday }, ct)).StatusCode);
    }
}
