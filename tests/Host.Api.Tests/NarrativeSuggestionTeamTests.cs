using System.Net;
using System.Net.Http.Json;
using LegalDesk.TestSupport;

namespace LegalDesk.Host.Api.Tests;

/// <summary>
/// Narrative Suggestions for a Leader (docs/specs/timesheet-productivity.md §3.5): only from the days the Leader's membership
/// covers, never the older days of the 180 read. Synthetic data only.
/// </summary>
public sealed class NarrativeSuggestionTeamTests(DatabaseFixture database)
{
    [Fact]
    public async Task A_Leader_gets_suggestions_only_from_the_days_they_lead_the_Professional()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = new ApiFactory(database);
        const string tenant = "te_suggest_team";
        var team = await WorkGroupTeam.CreateAsync(factory, tenant, ct);
        var today = DateOnly.FromDateTime(DateTime.UtcNow.AddHours(-3)); // the Tenant's day (Brasília)
        await WorkGroupTeam.JsonAsync(await team.Admin.PostAsJsonAsync("/api/work-groups", new
        {
            name = "Contencioso",
            purposes = new[] { "TimeEntries" },
            leadersOverMembers = new[] { "Record", "Change" },
            members = new object[]
            {
                new { professionalId = team.Carla, role = "Leader", joinedOn = today.AddDays(-10).ToString("yyyy-MM-dd") },
                new { professionalId = team.Bruno, role = "Member", joinedOn = "2024-01-02" },
            },
        }, ct), ct, HttpStatusCode.Created);

        object Entry(DateOnly day, string narrative) => new
        {
            professionalId = team.Bruno,
            matterId = team.Matter,
            activityTypeId = team.ActivityType,
            workedOn = day.ToString("yyyy-MM-dd"),
            minutes = 30,
            narrative,
        };
        await WorkGroupTeam.JsonAsync(await team.Lawyer.PostAsJsonAsync("/api/time-entries", Entry(today.AddDays(-30), "Narrativa antiga"), ct), ct, HttpStatusCode.Created);
        await WorkGroupTeam.JsonAsync(await team.Lawyer.PostAsJsonAsync("/api/time-entries", Entry(today.AddDays(-2), "Narrativa recente"), ct), ct, HttpStatusCode.Created);

        var carla = factory.CreateClient().As("carla.lider", tenant, "user");
        var path = $"/api/time-entries/narrative-suggestions?professionalId={team.Bruno}&matterId={team.Matter}";
        var asLeader = await WorkGroupTeam.JsonAsync(await carla.GetAsync(path, ct), ct);
        Assert.Equal(["Narrativa recente"], asLeader["items"]!.AsArray().Select(i => (string)i!));
        var asBruno = await WorkGroupTeam.JsonAsync(await team.Lawyer.GetAsync(path, ct), ct);
        Assert.Equal(["Narrativa recente", "Narrativa antiga"], asBruno["items"]!.AsArray().Select(i => (string)i!));
    }
}
