using System.Net;
using System.Net.Http.Json;
using LegalDesk.Platform.Identity.Contracts;
using LegalDesk.TestSupport;

namespace LegalDesk.Host.Api.Tests;

/// <summary>
/// Revisão por caso's two levels (docs/specs/time-review-by-matter.md §3.8, §3.9): the Matters of the User's route with their
/// sums and the tabs' counts, keyset pages; one Matter's entries for its reviewer only. Synthetic data only.
/// </summary>
public sealed class MatterReviewQueriesTests(DatabaseFixture database)
{
    [Fact]
    public async Task A_reviewer_lists_the_Matters_of_their_route_and_a_Matters_entries()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = new ApiFactory(database);
        const string tenant = "matter_review";
        var team = await WorkGroupTeam.CreateAsync(factory, tenant, ct, coordinators: false);
        var admin = team.Admin;
        await WorkGroupTeam.GiveAsync(admin, BuiltInProfiles.Partner, ["carla.lider", "davi.lider"], ct);
        var matter = await WorkGroupTeam.JsonAsync(await admin.GetAsync($"/api/matters/{team.Matter}", ct), ct);
        await WorkGroupTeam.JsonAsync(await admin.PutAsJsonAsync($"/api/matters/{team.Matter}", new
        {
            version = (int)matter["version"]!,
            title = (string)matter["title"]!,
            openedOn = (string)matter["openedOn"]!,
            confidential = false,
            otherReviewerIds = new[] { team.Carla },
        }, ct), ct);
        var carla = factory.CreateClient().As("carla.lider", tenant, "user");
        var davi = factory.CreateClient().As("davi.lider", tenant, "user");
        var day = DateOnly.FromDateTime(DateTime.UtcNow.AddHours(-3).AddDays(-1));
        foreach (var minutes in new[] { 60, 90, 30 })
        {
            await WorkGroupTeam.JsonAsync(await team.Lawyer.PostAsJsonAsync("/api/time-entries", new
            {
                professionalId = team.Bruno,
                matterId = team.Matter,
                activityTypeId = team.ActivityType,
                workedOn = $"{day:yyyy-MM-dd}",
                minutes,
                narrative = "Pesquisa fictícia",
            }, ct), ct, HttpStatusCode.Created);
        }

        var period = $"from={day.AddDays(-5):yyyy-MM-dd}&to={day:yyyy-MM-dd}";
        var level1 = await WorkGroupTeam.JsonAsync(await carla.GetAsync($"/api/time-entries/matter-review/matters?{period}", ct), ct);
        var row = Assert.Single(level1["items"]!.AsArray())!;
        Assert.Equal((team.Matter, "Other", 3, 180, 3), ((string)row["matter"]!["id"]!, (string)row["role"]!, (int)row["entries"]!, (int)row["workedMinutes"]!, (int)row["pending"]!));
        Assert.Equal((3, 0), ((int)level1["counts"]!["pending"]!, (int)level1["counts"]!["reviewed"]!));
        Assert.Empty((await WorkGroupTeam.JsonAsync(await davi.GetAsync($"/api/time-entries/matter-review/matters?{period}", ct), ct))["items"]!.AsArray());
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await carla.GetAsync("/api/time-entries/matter-review/matters", ct)).StatusCode);

        // Level 2: two pages of 2 and 1, newest first; Davi, not on the route, is refused.
        var first = await WorkGroupTeam.JsonAsync(await carla.GetAsync($"/api/time-entries/matter-review/entries?matterId={team.Matter}&{period}&pageSize=2", ct), ct);
        Assert.Equal((2, "Other"), (first["items"]!.AsArray().Count, (string)first["role"]!));
        Assert.NotNull(first["items"]![0]!["billableMinutes"]); // a reviewer sees Billable Time
        var second = await WorkGroupTeam.JsonAsync(await carla.GetAsync(
            $"/api/time-entries/matter-review/entries?matterId={team.Matter}&{period}&pageSize=2&after={Uri.EscapeDataString((string)first["next"]!)}", ct), ct);
        Assert.Single(second["items"]!.AsArray());
        Assert.Null(second["next"]);
        Assert.Equal(HttpStatusCode.Forbidden, (await davi.GetAsync($"/api/time-entries/matter-review/entries?matterId={team.Matter}&{period}", ct)).StatusCode);

        // A second Matter on Carla's route: keyset pages of one Matter each, counts on the first page only.
        var clientId = (string)(await WorkGroupTeam.JsonAsync(await admin.GetAsync($"/api/matters/{team.Matter}", ct), ct))["client"]!["id"]!;
        var second2 = await WorkGroupTeam.JsonAsync(await admin.PostAsJsonAsync("/api/matters", new
        {
            clientId,
            title = "Segundo Caso Fictício",
            openedOn = "2024-01-02",
            otherReviewerIds = new[] { team.Carla },
        }, ct), ct, HttpStatusCode.Created);
        await WorkGroupTeam.JsonAsync(await team.Lawyer.PostAsJsonAsync("/api/time-entries", new
        {
            professionalId = team.Bruno,
            matterId = (string)second2["id"]!,
            activityTypeId = team.ActivityType,
            workedOn = $"{day:yyyy-MM-dd}",
            minutes = 40,
            narrative = "Pesquisa fictícia",
        }, ct), ct, HttpStatusCode.Created);
        var page1 = await WorkGroupTeam.JsonAsync(await carla.GetAsync($"/api/time-entries/matter-review/matters?{period}&pageSize=1", ct), ct);
        Assert.Equal((1, 4), (page1["items"]!.AsArray().Count, (int)page1["counts"]!["pending"]!));
        var page2 = await WorkGroupTeam.JsonAsync(await carla.GetAsync(
            $"/api/time-entries/matter-review/matters?{period}&pageSize=1&after={Uri.EscapeDataString((string)page1["next"]!)}", ct), ct);
        Assert.Single(page2["items"]!.AsArray());
        Assert.Null(page2["counts"]);
        Assert.Null(page2["next"]);
        Assert.NotEqual((string)page1["items"]![0]!["matter"]!["id"]!, (string)page2["items"]![0]!["matter"]!["id"]!);

        // The Reviewed tab after a matter-wide mark.
        await WorkGroupTeam.JsonAsync(await carla.PostAsJsonAsync("/api/time-entries/billing-review/matter",
            new { matterId = team.Matter, from = $"{day.AddDays(-5):yyyy-MM-dd}", to = $"{day:yyyy-MM-dd}", expectedPending = 3 }, ct), ct);
        var reviewed = await WorkGroupTeam.JsonAsync(await carla.GetAsync($"/api/time-entries/matter-review/matters?{period}&status=Reviewed", ct), ct);
        Assert.Equal((1, 3), ((int)reviewed["counts"]!["pending"]!, (int)reviewed["counts"]!["reviewed"]!)); // the second Matter's entry waits
    }
}
