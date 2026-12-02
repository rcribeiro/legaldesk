using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using LegalDesk.Platform.Identity.Contracts;
using LegalDesk.TestSupport;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace LegalDesk.Host.Api.Tests;

/// <summary>
/// Scheduled Vacations booked by a Leader, retried and overlapping (docs/specs/timesheet-productivity.md §3.9): the vacation
/// purpose authorizes only the vacation's own entries, and only with <c>time-entries.edit-team</c>. Synthetic data only.
/// </summary>
public sealed class ScheduledVacationTeamTests(DatabaseFixture database)
{
    private static readonly DateOnly Monday = new(2026, 12, 14);

    [Fact]
    public async Task A_vacation_leader_with_edit_team_books_and_cancels_a_members_vacation_and_nothing_else()
    {
        var ct = TestContext.Current.CancellationToken;
        var clock = new FixedClock(new DateTimeOffset(2026, 12, 10, 10, 0, 0, TimeSpan.FromHours(-3)));
        await using var factory = new ApiFactory(database).WithWebHostBuilder(b => b.ConfigureTestServices(s => s.AddSingleton<TimeProvider>(clock)));
        const string tenant = "vac_team";
        var team = await WorkGroupTeam.CreateAsync(factory, tenant, ct, coordinators: false);
        var carla = factory.CreateClient().As("carla.lider", tenant, "user");
        var (vacationMatter, _) = await VacationSettingsAsync(team, ct);
        await WorkGroupTeam.JsonAsync(await team.Admin.PostAsJsonAsync("/api/work-groups", new
        {
            name = "Férias do contencioso",
            purposes = new[] { "Vacation" },
            leadersOverMembers = new[] { "Record", "Change", "Delete" },
            members = new object[] { new { professionalId = team.Carla, role = "Leader" }, new { professionalId = team.Bruno, role = "Member" } },
        }, ct), ct, HttpStatusCode.Created);
        var week = new { professionalId = team.Bruno, from = Monday, to = Monday.AddDays(4) };

        // Leading is scope, the Permission is authority: without edit-team, refused.
        Assert.Equal(HttpStatusCode.Forbidden, (await carla.PostAsJsonAsync("/api/scheduled-vacations", week, ct)).StatusCode);

        await WorkGroupTeam.GiveAsync(team.Admin, BuiltInProfiles.Coordinator, ["carla.lider"], ct);
        var created = await WorkGroupTeam.JsonAsync(await carla.PostAsJsonAsync("/api/scheduled-vacations", week, ct), ct, HttpStatusCode.Created);
        Assert.Equal(5, created["days"]!.AsArray().Count(d => (bool)d!["ok"]!));
        Assert.Equal(5, await BrunosEntriesAsync(team, ct));

        // The vacation purpose gives no right over Bruno's other time.
        Assert.Equal(HttpStatusCode.Forbidden, (await carla.PostAsJsonAsync("/api/time-entries", new
        {
            professionalId = team.Bruno,
            matterId = vacationMatter,
            activityTypeId = team.ActivityType,
            workedOn = "2026-12-10",
            minutes = 60,
            narrative = "Pesquisa fictícia",
        }, ct)).StatusCode);

        // Canceling removes the vacation's entries through the same narrow path.
        var vacation = created["vacation"]!;
        await WorkGroupTeam.JsonAsync(await carla.PostAsJsonAsync($"/api/scheduled-vacations/{(string)vacation["id"]!}/cancel", new { version = (int)vacation["version"]! }, ct), ct);
        Assert.Equal(0, await BrunosEntriesAsync(team, ct));
    }

    [Fact]
    public async Task Saving_again_creates_the_days_refused_before_and_an_overlapping_vacation_is_refused()
    {
        var ct = TestContext.Current.CancellationToken;
        var clock = new FixedClock(new DateTimeOffset(2026, 12, 10, 10, 0, 0, TimeSpan.FromHours(-3)));
        await using var factory = new ApiFactory(database).WithWebHostBuilder(b => b.ConfigureTestServices(s => s.AddSingleton<TimeProvider>(clock)));
        const string tenant = "vac_retry";
        var team = await WorkGroupTeam.CreateAsync(factory, tenant, ct, coordinators: false);
        var (vacationMatter, _) = await VacationSettingsAsync(team, ct);

        // The Vacation Matter is blocked: every day is refused, the vacation is kept.
        await WorkGroupTeam.JsonAsync(await team.Admin.PostAsJsonAsync($"/api/matters/{vacationMatter}/block-time-entries", new { reason = "Suspenso" }, ct), ct);
        var created = await WorkGroupTeam.JsonAsync(await team.Lawyer.PostAsJsonAsync("/api/scheduled-vacations", new { from = Monday, to = Monday.AddDays(4) }, ct), ct, HttpStatusCode.Created);
        Assert.All(created["days"]!.AsArray(), d => Assert.False((bool)d!["ok"]!));
        Assert.Equal(0, await BrunosEntriesAsync(team, ct));

        // Unblocked, saving the same vacation again creates every day still without its entry.
        await WorkGroupTeam.JsonAsync(await team.Admin.PostAsJsonAsync($"/api/matters/{vacationMatter}/unblock-time-entries", new { reason = "Retomado" }, ct), ct);
        var vacation = created["vacation"]!;
        var saved = await WorkGroupTeam.JsonAsync(await team.Lawyer.PutAsJsonAsync($"/api/scheduled-vacations/{(string)vacation["id"]!}",
            new { version = (int)vacation["version"]!, from = Monday, to = Monday.AddDays(4) }, ct), ct);
        Assert.Equal(5, saved["days"]!.AsArray().Count(d => (bool)d!["ok"]!));
        Assert.Equal(5, await BrunosEntriesAsync(team, ct));

        // A day Bruno deletes on purpose stays deleted: saving the vacation again makes only days it never made.
        var first = (await team.Lawyer.GetFromJsonAsync<JsonObject>($"/api/time-entries?from={Monday:yyyy-MM-dd}&to={Monday:yyyy-MM-dd}", ct))!["items"]![0]!;
        Assert.Equal(HttpStatusCode.NoContent, (await team.Lawyer.DeleteAsync($"/api/time-entries/{(string)first["id"]!}?version={(int)first["version"]!}", ct)).StatusCode);
        var again = await WorkGroupTeam.JsonAsync(await team.Lawyer.PutAsJsonAsync($"/api/scheduled-vacations/{(string)vacation["id"]!}",
            new { version = (int)saved["vacation"]!["version"]!, from = Monday, to = Monday.AddDays(4) }, ct), ct);
        Assert.Empty(again["days"]!.AsArray());
        Assert.Equal(4, await BrunosEntriesAsync(team, ct));

        // Another vacation sharing a day is refused, whoever books it.
        await WorkGroupTeam.AssertProblemAsync(team.Lawyer.PostAsJsonAsync("/api/scheduled-vacations", new { from = Monday.AddDays(4), to = Monday.AddDays(8) }, ct), "vacation-overlap", ct);
        await WorkGroupTeam.JsonAsync(await team.Lawyer.PostAsJsonAsync("/api/scheduled-vacations", new { from = Monday.AddDays(7), to = Monday.AddDays(8) }, ct), ct, HttpStatusCode.Created);
    }

    /// <summary>The firm's internal client, its Vacation Matter and the vacation Activity Type, set in Tenant Settings.</summary>
    private static async Task<(string Matter, string ActivityType)> VacationSettingsAsync(WorkGroupTeam team, CancellationToken ct)
    {
        var firm = await WorkGroupTeam.JsonAsync(await team.Admin.PostAsJsonAsync("/api/clients", new
        {
            person = new { kind = "Company", name = "Escritório Fictício (interno)", taxId = "11444777000161", addresses = new[] { new { street = "Rua Exemplo", municipalityCode = "3550308", main = true } } },
        }, ct), ct, HttpStatusCode.Created);
        var matter = (string)(await WorkGroupTeam.JsonAsync(await team.Admin.PostAsJsonAsync("/api/matters", new { clientId = (string)firm["id"]!, title = "Férias", openedOn = "2024-01-02" }, ct), ct, HttpStatusCode.Created))["id"]!;
        var type = (string)(await WorkGroupTeam.JsonAsync(await team.Admin.PostAsJsonAsync("/api/activity-types", new { name = "Férias" }, ct), ct, HttpStatusCode.Created))["id"]!;
        var settings = await WorkGroupTeam.JsonAsync(await team.Admin.GetAsync("/api/configuration/settings", ct), ct);
        await WorkGroupTeam.JsonAsync(await team.Admin.PutAsJsonAsync("/api/configuration/settings", new
        {
            basedOn = (int)settings["version"]!,
            values = new Dictionary<string, object?>
            {
                ["timeExpense.complementaryTimeClientId"] = (string)firm["id"]!,
                ["timeExpense.vacationMatterId"] = matter,
                ["timeExpense.vacationActivityTypeId"] = type,
            },
        }, ct), ct);
        return (matter, type);
    }

    private static async Task<int> BrunosEntriesAsync(WorkGroupTeam team, CancellationToken ct) =>
        (int)(await team.Lawyer.GetFromJsonAsync<JsonObject>($"/api/time-entries?from={Monday:yyyy-MM-dd}&to={Monday.AddDays(13):yyyy-MM-dd}", ct))!["total"]!;

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now.ToUniversalTime();
    }
}
