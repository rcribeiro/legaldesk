using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using LegalDesk.Platform.Tenancy;
using LegalDesk.Platform.Tenancy.Application;
using LegalDesk.TestSupport;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace LegalDesk.Host.Api.Tests;

/// <summary>Timers (docs/specs/timesheet-productivity.md §3.1, Acceptance Examples 1-3). Synthetic data only.</summary>
public sealed class TimerApiTests(DatabaseFixture database)
{
    /// <summary>A clock the test moves: 09:00 in Brasília, ten days ago, so the saved entry's day is in the past.</summary>
    private sealed class MovableClock : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = new DateTimeOffset(
            DateOnly.FromDateTime(DateTime.UtcNow).AddDays(-10).ToDateTime(new TimeOnly(9, 0)), TimeSpan.FromHours(-3));

        public override DateTimeOffset GetUtcNow() => Now.ToUniversalTime();
    }

    [Fact]
    public async Task A_User_keeps_several_timers_with_one_running_counted_by_the_server_and_saved_as_an_entry()
    {
        var s = await StartAsync("tm_basics");
        await using var _ = s.Factory;
        var ct = TestContext.Current.CancellationToken;

        // Example 1: starting B pauses A.
        var a = await JsonAsync(await s.Lawyer.PostAsJsonAsync("/api/timers", new { title = "Ligação", start = true }, ct), ct, HttpStatusCode.Created);
        s.Clock.Now = s.Clock.Now.AddMinutes(5);
        var b = await JsonAsync(await s.Lawyer.PostAsJsonAsync("/api/timers", new { matterId = s.MatterId, start = true }, ct), ct, HttpStatusCode.Created);
        var list = await s.Lawyer.GetFromJsonAsync<JsonObject>("/api/timers", ct);
        var timers = list!["timers"]!.AsArray();
        Assert.Equal(2, timers.Count);
        Assert.Null(timers.Single(t => (string)t!["id"]! == (string)a["id"]!)!["runningSince"]);
        Assert.Equal(300, (long)timers.Single(t => (string)t!["id"]! == (string)a["id"]!)!["elapsedSeconds"]!);
        Assert.NotNull(timers.Single(t => (string)t!["id"]! == (string)b["id"]!)!["runningSince"]);

        // Example 2: counted by the server; 12:30 becomes 13 minutes, then 20 with the increment of 10; the Timer is gone.
        s.Clock.Now = s.Clock.Now.AddSeconds(750);
        Assert.Equal(750, (long)(await s.Lawyer.GetFromJsonAsync<JsonObject>("/api/timers", ct))!["timers"]!.AsArray()
            .Single(t => (string)t!["id"]! == (string)b["id"]!)!["elapsedSeconds"]!);
        var entry = await JsonAsync(await s.Lawyer.PostAsJsonAsync($"/api/timers/{(string)b["id"]!}/save",
            new { version = (int)b["version"]!, activityTypeId = s.ActivityTypeId, narrative = "Reunião fictícia" }, ct), ct, HttpStatusCode.Created);
        Assert.Equal(20, (int)entry["minutes"]!);
        Assert.Single((await s.Lawyer.GetFromJsonAsync<JsonObject>("/api/timers", ct))!["timers"]!.AsArray());

        // Another User never sees or drives them.
        Assert.Empty((await s.Admin.GetFromJsonAsync<JsonObject>("/api/timers", ct))!["timers"]!.AsArray());
        Assert.Equal(HttpStatusCode.NotFound, (await s.Admin.PostAsJsonAsync($"/api/timers/{(string)a["id"]!}/start", new { }, ct)).StatusCode);

        // A refused entry keeps the Timer (no Activity Type).
        var aNow = (await s.Lawyer.GetFromJsonAsync<JsonObject>("/api/timers", ct))!["timers"]!.AsArray().Single()!;
        Assert.Equal(HttpStatusCode.Conflict, (await s.Lawyer.PostAsJsonAsync($"/api/timers/{(string)a["id"]!}/save", new { version = (int)a["version"]!, narrative = "x" }, ct)).StatusCode);
        var refused = await s.Lawyer.PostAsJsonAsync($"/api/timers/{(string)a["id"]!}/save", new { version = (int)aNow["version"]!, narrative = "x" }, ct);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, refused.StatusCode);
        Assert.Single((await s.Lawyer.GetFromJsonAsync<JsonObject>("/api/timers", ct))!["timers"]!.AsArray());

        // At most 20.
        for (var i = 1; i < 20; i++)
        {
            await JsonAsync(await s.Lawyer.PostAsJsonAsync("/api/timers", new { title = $"T{i}" }, ct), ct, HttpStatusCode.Created);
        }

        await AssertProblemAsync(s.Lawyer.PostAsJsonAsync("/api/timers", new { title = "T21" }, ct), "too-many-timers", ct);
    }

    [Fact]
    public async Task Idle_time_is_discarded_or_moved_to_a_new_timer()
    {
        // Example 3.
        var s = await StartAsync("tm_idle");
        await using var _ = s.Factory;
        var ct = TestContext.Current.CancellationToken;
        var start = s.Clock.Now;

        var a = await JsonAsync(await s.Lawyer.PostAsJsonAsync("/api/timers", new { title = "Parecer", start = true }, ct), ct, HttpStatusCode.Created);
        s.Clock.Now = start.AddMinutes(65);
        var discarded = await JsonAsync(await s.Lawyer.PostAsJsonAsync($"/api/timers/{(string)a["id"]!}/discard-idle", new { idleFrom = start.AddMinutes(20) }, ct), ct);
        Assert.Equal(1200, (long)discarded["elapsedSeconds"]!);
        Assert.Null(discarded["runningSince"]);

        await JsonAsync(await s.Lawyer.PostAsJsonAsync($"/api/timers/{(string)a["id"]!}/start", new { }, ct), ct);
        s.Clock.Now = start.AddMinutes(110);
        var split = await JsonAsync(await s.Lawyer.PostAsJsonAsync($"/api/timers/{(string)a["id"]!}/split-idle", new { idleFrom = start.AddMinutes(80) }, ct), ct);
        Assert.Equal(1200 + 900, (long)split["elapsedSeconds"]!);
        var moved = (await s.Lawyer.GetFromJsonAsync<JsonObject>("/api/timers", ct))!["timers"]!.AsArray().Single(t => (string)t!["id"]! != (string)a["id"]!)!;
        Assert.Equal(1800, (long)moved["elapsedSeconds"]!);
        Assert.Equal("Parecer", (string)moved["title"]!);

        // Idle time outside the current run is refused; so is a paused Timer's.
        await AssertProblemAsync(s.Lawyer.PostAsJsonAsync($"/api/timers/{(string)a["id"]!}/discard-idle", new { idleFrom = start }, ct), "idle-out-of-range", ct);
        var adjusted = await JsonAsync(await s.Lawyer.PostAsJsonAsync($"/api/timers/{(string)a["id"]!}/adjust", new { seconds = 3600 }, ct), ct);
        Assert.Equal(3600, (long)adjusted["elapsedSeconds"]!);
        await AssertProblemAsync(s.Lawyer.PostAsJsonAsync($"/api/timers/{(string)a["id"]!}/adjust", new { seconds = 90_000 }, ct), "out-of-range", ct);
        Assert.Equal(HttpStatusCode.Conflict, (await s.Lawyer.DeleteAsync($"/api/timers/{(string)a["id"]!}?version=0", ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await s.Lawyer.DeleteAsync($"/api/timers/{(string)a["id"]!}?version={(int)adjusted["version"]!}", ct)).StatusCode);
    }

    [Fact]
    public async Task Two_starts_at_the_same_moment_leave_one_timer_running()
    {
        var s = await StartAsync("tm_race");
        await using var _ = s.Factory;
        var ct = TestContext.Current.CancellationToken;
        var ids = new List<string>();
        for (var i = 0; i < 4; i++)
        {
            ids.Add((string)(await JsonAsync(await s.Lawyer.PostAsJsonAsync("/api/timers", new { title = $"R{i}" }, ct), ct, HttpStatusCode.Created))["id"]!);
        }

        var answers = await Task.WhenAll(ids.Select(id => s.Lawyer.PostAsJsonAsync($"/api/timers/{id}/start", new { }, ct)));
        Assert.All(answers, r => Assert.True(r.StatusCode is HttpStatusCode.OK or HttpStatusCode.Conflict, r.StatusCode.ToString()));
        var running = (await s.Lawyer.GetFromJsonAsync<JsonObject>("/api/timers", ct))!["timers"]!.AsArray().Count(t => t!["runningSince"] is not null);
        Assert.Equal(1, running);
    }

    [Fact]
    public async Task A_timer_is_saved_once_even_by_two_saves_at_the_same_moment_and_unknown_records_are_422()
    {
        var s = await StartAsync("tm_save_race");
        await using var _ = s.Factory;
        var ct = TestContext.Current.CancellationToken;
        await AssertProblemAsync(s.Lawyer.PostAsJsonAsync("/api/timers", new { matterId = Guid.NewGuid() }, ct), "matter-not-found", ct);
        await AssertProblemAsync(s.Lawyer.PostAsJsonAsync("/api/timers", new { activityTypeId = Guid.NewGuid() }, ct), "activity-type-not-found", ct);

        var timer = await JsonAsync(await s.Lawyer.PostAsJsonAsync("/api/timers", new { matterId = s.MatterId, activityTypeId = s.ActivityTypeId, start = true }, ct), ct, HttpStatusCode.Created);
        s.Clock.Now = s.Clock.Now.AddMinutes(30);
        var body = new { version = (int)timer["version"]!, narrative = "Reunião fictícia" };
        var answers = await Task.WhenAll(Enumerable.Range(0, 3).Select(_ => s.Lawyer.PostAsJsonAsync($"/api/timers/{(string)timer["id"]!}/save", body, ct)));
        Assert.Equal(1, answers.Count(a => a.StatusCode == HttpStatusCode.Created));
        Assert.All(answers.Where(a => a.StatusCode != HttpStatusCode.Created), a => Assert.True(a.StatusCode is HttpStatusCode.Conflict or HttpStatusCode.NotFound, a.StatusCode.ToString()));
        var day = s.Clock.Now.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        Assert.Equal(1, (int)(await s.Lawyer.GetFromJsonAsync<JsonObject>($"/api/time-entries?from={day}&to={day}", ct))!["total"]!);
        Assert.Empty((await s.Lawyer.GetFromJsonAsync<JsonObject>("/api/timers", ct))!["timers"]!.AsArray());
    }

    [Fact]
    public async Task Creates_at_the_same_moment_never_pass_twenty_timers_and_migrated_timers_are_claimed_within_the_limit()
    {
        var s = await StartAsync("tm_limit_race");
        await using var _ = s.Factory;
        var ct = TestContext.Current.CancellationToken;
        for (var i = 0; i < 18; i++)
        {
            await JsonAsync(await s.Lawyer.PostAsJsonAsync("/api/timers", new { title = $"T{i}" }, ct), ct, HttpStatusCode.Created);
        }

        var answers = await Task.WhenAll(Enumerable.Range(0, 5).Select(i => s.Lawyer.PostAsJsonAsync("/api/timers", new { title = $"R{i}" }, ct)));
        Assert.Equal(2, answers.Count(a => a.StatusCode == HttpStatusCode.Created));
        Assert.Equal(20, (await s.Lawyer.GetFromJsonAsync<JsonObject>("/api/timers", ct))!["timers"]!.AsArray().Count);

        // Two migrated Timers of Bruno's, unclaimed (no owner): none fits, so both wait; after a delete, one is claimed.
        await using (var scope = s.Factory.Services.CreateTenantScope("tm_limit_race"))
        {
            var db = scope.ServiceProvider.GetRequiredService<LegalDesk.Modules.TimeExpense.Infrastructure.TimeExpenseDbContext>();
            var bruno = await db.Professionals.SingleAsync(p => p.Login == "bruno.lawyer", ct);
            for (var i = 0; i < 2; i++)
            {
                db.Timers.Add(LegalDesk.Modules.TimeExpense.Domain.Timer.Create(null, bruno.Id, new(null, null, null, null, $"Migrado {i}"), new DateOnly(2025, 2, 3), 60, s.Clock.Now.ToUniversalTime()));
            }

            await db.SaveChangesAsync(ct);
        }

        var list = (await s.Lawyer.GetFromJsonAsync<JsonObject>("/api/timers", ct))!["timers"]!.AsArray();
        Assert.Equal(20, list.Count);
        var first = list[0]!;
        Assert.Equal(HttpStatusCode.NoContent, (await s.Lawyer.DeleteAsync($"/api/timers/{(string)first["id"]!}?version={(int)first["version"]!}", ct)).StatusCode);
        var after = (await s.Lawyer.GetFromJsonAsync<JsonObject>("/api/timers", ct))!["timers"]!.AsArray();
        Assert.Equal(20, after.Count);
        Assert.Single(after, t => ((string?)t!["title"])?.StartsWith("Migrado", StringComparison.Ordinal) == true);
    }

    private sealed record Setup(WebApplicationFactory<Program> Factory, MovableClock Clock, HttpClient Admin, HttpClient Lawyer, string MatterId, string ActivityTypeId);

    private async Task<Setup> StartAsync(string tenant)
    {
        var ct = TestContext.Current.CancellationToken;
        var clock = new MovableClock();
        var factory = new ApiFactory(database).WithWebHostBuilder(b => b.ConfigureTestServices(services => services.AddSingleton<TimeProvider>(clock)));
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<TenantProvisioner>().ProvisionAsync(tenant, $"Synthetic Firm {tenant}", ct);
        }

        var admin = factory.CreateClient().As("ana.admin", tenant, "tenant-admin", "user");
        var lawyer = factory.CreateClient().As("bruno.lawyer", tenant, "user");
        var category = (string)(await JsonAsync(await admin.PostAsJsonAsync("/api/professional-categories", new { code = "ADV", name = "Advogado" }, ct), ct, HttpStatusCode.Created))["id"]!;
        var person = (string)(await JsonAsync(await admin.PostAsJsonAsync("/api/persons", new { kind = "Individual", name = "Bruno Fictício", taxId = "39053344705" }, ct), ct, HttpStatusCode.Created))["id"]!;
        await JsonAsync(await admin.PostAsJsonAsync("/api/professionals",
            new { personId = person, initials = "BF", startedOn = "2024-01-02", login = "bruno.lawyer", period = new { officeId = await StaffReferences.OfficeAsync(admin), practiceGroupId = await StaffReferences.PracticeGroupAsync(admin), categoryId = category, partner = false, dailyHours = 8m } }, ct), ct, HttpStatusCode.Created);
        var client = await JsonAsync(await admin.PostAsJsonAsync("/api/clients", new
        {
            person = new { kind = "Company", name = "Empresa Fictícia Ltda", taxId = "11222333000181", addresses = new[] { new { street = "Rua Exemplo", municipalityCode = "3550308", main = true } } },
        }, ct), ct, HttpStatusCode.Created);
        var matter = await JsonAsync(await admin.PostAsJsonAsync("/api/matters", new { clientId = (string)client["id"]!, title = "Consultoria Fictícia", openedOn = "2024-01-02" }, ct), ct, HttpStatusCode.Created);
        var type = (string)(await JsonAsync(await admin.PostAsJsonAsync("/api/activity-types", new { name = "Reunião" }, ct), ct, HttpStatusCode.Created))["id"]!;
        return new Setup(factory, clock, admin, lawyer, (string)matter["id"]!, type);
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
