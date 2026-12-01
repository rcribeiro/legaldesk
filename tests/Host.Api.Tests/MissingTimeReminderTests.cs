using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using LegalDesk.Platform.Jobs.Contracts;
using LegalDesk.Platform.Tenancy;
using LegalDesk.Platform.Tenancy.Application;
using LegalDesk.TestSupport;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace LegalDesk.Host.Api.Tests;

/// <summary>
/// Missing Time Reminders and the Leader digest (docs/specs/timesheet-productivity.md §3.3, Acceptance Example 7). Synthetic
/// data: Bruno (8 h a day) and Carla, his Leader, both from 1 December 2026; no Cut-off, so the window is the month of yesterday.
/// </summary>
public sealed class MissingTimeReminderTests(DatabaseFixture database)
{
    private sealed class MovableClock : TimeProvider
    {
        public DateTimeOffset Now { get; set; }

        public override DateTimeOffset GetUtcNow() => Now.ToUniversalTime();
    }

    private static DateTimeOffset At(int day, int hour, int minute) => new(2026, 12, day, hour, minute, 0, TimeSpan.FromHours(-3));

    [Fact]
    [QueryBudget("Missing time reminders, a run with nobody due")]
    public async Task A_timekeeper_is_reminded_once_a_business_day_and_a_Leader_gets_the_digest_of_their_Members()
    {
        var ct = TestContext.Current.CancellationToken;
        const string tenant = "mt_remind";
        var clock = new MovableClock { Now = At(2, 9, 0) };
        await using var factory = new ApiFactory(database).WithWebHostBuilder(b => b.ConfigureTestServices(s => s.AddSingleton<TimeProvider>(clock)));
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<TenantProvisioner>().ProvisionAsync(tenant, "Synthetic Firm", ct);
        }

        var admin = factory.CreateClient().As("ana.admin", tenant, "tenant-admin", "user");
        var bruno = factory.CreateClient().As("bruno.lawyer", tenant, "user");
        var carla = factory.CreateClient().As("carla.lider", tenant, "user");
        var category = (string)(await JsonAsync(await admin.PostAsJsonAsync("/api/professional-categories", new { code = "ADV", name = "Advogado" }, ct), ct, HttpStatusCode.Created))["id"]!;
        async Task<string> ProfessionalAsync(string name, string cpf, string initials, string login)
        {
            var person = (string)(await JsonAsync(await admin.PostAsJsonAsync("/api/persons", new { kind = "Individual", name, taxId = cpf }, ct), ct, HttpStatusCode.Created))["id"]!;
            return (string)(await JsonAsync(await admin.PostAsJsonAsync("/api/professionals",
                new { personId = person, initials, startedOn = "2026-12-01", login, period = new { officeId = await StaffReferences.OfficeAsync(admin), practiceGroupId = await StaffReferences.PracticeGroupAsync(admin), categoryId = category, partner = false, dailyHours = 8m } }, ct), ct, HttpStatusCode.Created))["id"]!;
        }

        var brunoId = await ProfessionalAsync("Bruno Fictício", "39053344705", "BF", "bruno.lawyer");
        var carlaId = await ProfessionalAsync("Carla Fictícia", "11144477735", "CF", "carla.lider");
        await JsonAsync(await admin.PostAsJsonAsync("/api/work-groups", new
        {
            name = "Contencioso",
            purposes = new[] { "TimeEntries" },
            leadersOverMembers = new[] { "Record" },
            members = new object[] { new { professionalId = carlaId, role = "Leader", joinedOn = "2026-11-01" }, new { professionalId = brunoId, role = "Member", joinedOn = "2026-11-01" } },
        }, ct), ct, HttpStatusCode.Created);
        var client = await JsonAsync(await admin.PostAsJsonAsync("/api/clients", new
        {
            person = new { kind = "Company", name = "Empresa Fictícia Ltda", taxId = "11222333000181", addresses = new[] { new { street = "Rua Exemplo", municipalityCode = "3550308", main = true } } },
        }, ct), ct, HttpStatusCode.Created);
        var matter = (string)(await JsonAsync(await admin.PostAsJsonAsync("/api/matters", new { clientId = (string)client["id"]!, title = "Consultoria Fictícia", openedOn = "2024-01-02" }, ct), ct, HttpStatusCode.Created))["id"]!;
        var type = (string)(await JsonAsync(await admin.PostAsJsonAsync("/api/activity-types", new { name = "Pesquisa" }, ct), ct, HttpStatusCode.Created))["id"]!;
        // Six of eight hours on Tuesday 1 December.
        await JsonAsync(await bruno.PostAsJsonAsync("/api/time-entries",
            new { professionalId = brunoId, matterId = matter, activityTypeId = type, workedOn = "2026-12-01", minutes = 360, narrative = "Pesquisa fictícia" }, ct), ct, HttpStatusCode.Created);

        async Task RunInScopeAsync()
        {
            await using var scope = factory.Services.CreateTenantScope(tenant);
            await scope.ServiceProvider.GetServices<IPeriodicJob>().Single(j => j.Name == "time-entries-missing-time").RunAsync(ct);
        }

        async Task RunAsync(DateTimeOffset at)
        {
            clock.Now = at;
            await RunInScopeAsync();
        }

        async Task<List<JsonObject>> BellAsync(HttpClient user) =>
            (await user.GetFromJsonAsync<JsonObject>("/api/notifications", ct))!["items"]!.AsArray().Select(i => i!.AsObject()).ToList();

        // Before the default time (17:30): nothing.
        await RunAsync(At(2, 17, 0));
        Assert.Empty(await BellAsync(bruno));

        // At 17:31, two workers at once: Bruno is missing 2:00 on one day, told once; a later run reads only who was handled.
        clock.Now = At(2, 17, 31);
        await Task.WhenAll(RunInScopeAsync(), RunInScopeAsync());
        clock.Now = At(2, 17, 46);
        await QueryBudgets.MeasuredWorkAsync("Missing time reminders, a run with nobody due", RunInScopeAsync);
        var reminder = Assert.Single(await BellAsync(bruno));
        Assert.Equal(("time-entries.missing-time", "1", "2:00", "2026-12-01"),
            ((string)reminder["kind"]!, (string)reminder["values"]!["days"]!, (string)reminder["values"]!["missing"]!, (string)reminder["values"]!["firstDay"]!));

        // Carla misses her own 8:00 and gets her Member's digest.
        var carlaBell = await BellAsync(carla);
        Assert.Contains(carlaBell, n => (string)n["kind"]! == "time-entries.missing-time" && (string)n["values"]!["missing"]! == "8:00");
        var digest = carlaBell.Single(n => (string)n["kind"]! == "time-entries.team-missing-time");
        Assert.Equal(("1", "BF: 1 · 2:00"), ((string)digest["values"]!["members"]!, (string)digest["values"]!["lines"]!));
        Assert.DoesNotContain(await BellAsync(bruno), n => (string)n["kind"]! == "time-entries.team-missing-time");

        // Saturday is quiet.
        await RunAsync(At(5, 18, 0));
        Assert.Single(await BellAsync(bruno));

        // Bruno turns his reminder off; Carla asks for a weekly digest (Mondays only).
        Assert.Equal(HttpStatusCode.NoContent, (await bruno.PutAsJsonAsync("/api/me/preferences/time-entries.reminder", new { value = "false" }, ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await carla.PutAsJsonAsync("/api/me/preferences/time-entries.team-digest", new { value = "weekly" }, ct)).StatusCode);
        await RunAsync(At(3, 18, 0));
        Assert.Single(await BellAsync(bruno));
        Assert.Single(await BellAsync(carla), n => (string)n["kind"]! == "time-entries.team-missing-time");

        // Monday 7 December: the weekly digest covers last week (Bruno: Tuesday short by 2:00, Wednesday to Friday empty).
        await RunAsync(At(7, 18, 0));
        var weekly = (await BellAsync(carla)).Where(n => (string)n["kind"]! == "time-entries.team-missing-time").ToList();
        Assert.Equal(2, weekly.Count);
        Assert.Equal("BF: 4 · 26:00", (string)weekly[0]["values"]!["lines"]!); // newest first

        // The firm turns the reminders off: nothing on Tuesday.
        var settings = await JsonAsync(await admin.GetAsync("/api/configuration/settings", ct), ct);
        Assert.Equal(HttpStatusCode.OK, (await admin.PutAsJsonAsync("/api/configuration/settings",
            new { basedOn = (int)settings["version"]!, values = new Dictionary<string, object?> { ["timeExpense.missingTimeReminders"] = false } }, ct)).StatusCode);
        var before = (await BellAsync(carla)).Count;
        await RunAsync(At(8, 18, 0));
        Assert.Equal(before, (await BellAsync(carla)).Count);
    }

    private static async Task<JsonObject> JsonAsync(HttpResponseMessage response, CancellationToken ct, HttpStatusCode expected = HttpStatusCode.OK)
    {
        var body = await response.Content.ReadAsStringAsync(ct);
        Assert.True(response.StatusCode == expected, $"{response.StatusCode}: {body}");
        return JsonNode.Parse(body)!.AsObject();
    }
}
