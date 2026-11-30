using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Json.Nodes;
using LegalDesk.Modules.TimeExpense.Contracts;
using LegalDesk.Platform.Dashboard.Contracts;
using LegalDesk.Platform.Identity.Contracts;
using LegalDesk.Platform.Tenancy;
using LegalDesk.TestSupport;
using Microsoft.Extensions.DependencyInjection;

namespace LegalDesk.Host.Api.Tests;

/// <summary>
/// Work Groups in Time Entries (docs/specs/work-groups.md, Acceptance Examples 1-6; ADR-0043 §4-5): who records, changes,
/// deletes and sees whose time, the picker, the team filter, the time Datasets and Cut-off Unlocks by leaders. Synthetic data only.
/// </summary>
public sealed class WorkGroupTimeEntryTests(DatabaseFixture database)
{
    [Fact]
    public async Task Leaders_record_change_and_see_their_teams_time_only_as_their_groups_allow_and_only_for_the_groups_purpose()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = new ApiFactory(database);
        const string tenant = "wg_time";
        var team = await WorkGroupTeam.CreateAsync(factory, tenant, ct);
        var carla = factory.CreateClient().As("carla.lider", tenant, "user");
        var davi = factory.CreateClient().As("davi.lider", tenant, "user");
        var eva = factory.CreateClient().As("eva.socia", tenant, "user");
        var bruno = team.Lawyer;

        var contencioso = await WorkGroupTeam.JsonAsync(await team.Admin.PostAsJsonAsync("/api/work-groups", new
        {
            name = "Contencioso",
            purposes = new[] { "TimeEntries" },
            leadersOverMembers = new[] { "Record", "Change" },
            leadersSeeLeaders = true,
            leadersOverLeaders = new[] { "Record" },
            members = new object[]
            {
                new { professionalId = team.Carla, role = "Leader" }, new { professionalId = team.Davi, role = "Leader" },
                new { professionalId = team.Bruno, role = "Member" },
            },
        }, ct), ct, HttpStatusCode.Created);
        await WorkGroupTeam.JsonAsync(await team.Admin.PostAsJsonAsync("/api/work-groups", new
        {
            name = "Agenda Sócios",
            purposes = new[] { "Agenda" },
            leadersOverMembers = new[] { "Record", "Change", "Delete" },
            members = new object[] { new { professionalId = team.Eva, role = "Leader" }, new { professionalId = team.Bruno, role = "Member" } },
        }, ct), ct, HttpStatusCode.Created);
        object Entry(string professionalId, int minutes = 60, int? version = null) =>
            new { version, professionalId, matterId = team.Matter, activityTypeId = team.ActivityType, workedOn = "2026-11-20", minutes, narrative = "Pesquisa fictícia" };

        // 1. A leader records for a member; deleting needs the delete right.
        var forBruno = await WorkGroupTeam.JsonAsync(await carla.PostAsJsonAsync("/api/time-entries", Entry(team.Bruno), ct), ct, HttpStatusCode.Created);
        var deleted = await carla.DeleteAsync($"/api/time-entries/{(string)forBruno["id"]!}?version={(int)forBruno["version"]!}", ct);
        Assert.Equal(HttpStatusCode.Forbidden, deleted.StatusCode);
        Assert.Contains("not-your-professional", await deleted.Content.ReadAsStringAsync(ct), StringComparison.Ordinal);
        var changed = await WorkGroupTeam.JsonAsync(await carla.PutAsJsonAsync($"/api/time-entries/{(string)forBruno["id"]!}", Entry(team.Bruno, 90, (int)forBruno["version"]!), ct), ct);
        Assert.Equal(90, (int)changed["minutes"]!);

        // 2. Peer leaders: record yes, change no.
        var forDavi = await WorkGroupTeam.JsonAsync(await carla.PostAsJsonAsync("/api/time-entries", Entry(team.Davi), ct), ct, HttpStatusCode.Created);
        Assert.Equal(HttpStatusCode.Forbidden, (await carla.PutAsJsonAsync($"/api/time-entries/{(string)forDavi["id"]!}", Entry(team.Davi, 30, (int)forDavi["version"]!), ct)).StatusCode);

        // 3. Members act on no one; 4. a group without the time-entries purpose gives nothing (LegalDesk 12 allowed it).
        Assert.Equal(HttpStatusCode.Forbidden, (await bruno.PostAsJsonAsync("/api/time-entries", Entry(team.Carla), ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await eva.PostAsJsonAsync("/api/time-entries", Entry(team.Bruno), ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await eva.GetAsync($"/api/time-entries/{(string)forBruno["id"]!}", ct)).StatusCode);

        // 5. The picker and the lists.
        var picker = await WorkGroupTeam.JsonAsync(await carla.GetAsync("/api/professionals/managed?purpose=TimeEntries&right=Record", ct), ct);
        Assert.Equal(["CF", "BF", "DF"], picker["items"]!.AsArray().Select(p => (string)p!["initials"]!));
        Assert.True((bool)picker["items"]![0]!["own"]!);
        Assert.Equal(["BF"], (await WorkGroupTeam.JsonAsync(await bruno.GetAsync("/api/professionals/managed?purpose=TimeEntries&right=Record", ct), ct))["items"]!.AsArray().Select(p => (string)p!["initials"]!));
        Assert.Equal(["CF", "BF"], (await WorkGroupTeam.JsonAsync(await carla.GetAsync("/api/professionals/managed?right=Record&search=f", ct), ct))["items"]!.AsArray().Select(p => (string)p!["initials"]!).Take(2));
        await WorkGroupTeam.JsonAsync(await bruno.PostAsJsonAsync("/api/time-entries", Entry(team.Bruno, 30), ct), ct, HttpStatusCode.Created);
        Assert.Equal(3, (int)(await WorkGroupTeam.JsonAsync(await carla.GetAsync("/api/time-entries?from=2026-11-01&to=2026-11-30", ct), ct))["total"]!);
        Assert.Equal(2, (int)(await WorkGroupTeam.JsonAsync(await carla.GetAsync($"/api/time-entries?from=2026-11-01&to=2026-11-30&professionalId={team.Bruno}", ct), ct))["total"]!);
        Assert.Equal(2, (int)(await WorkGroupTeam.JsonAsync(await bruno.GetAsync("/api/time-entries?from=2026-11-01&to=2026-11-30", ct), ct))["total"]!); // his own: Carla's for him, and his
        Assert.Equal(0, (int)(await WorkGroupTeam.JsonAsync(await bruno.GetAsync($"/api/time-entries?professionalId={team.Davi}", ct), ct))["total"]!);
        // Davi sees Carla's peers' entries too (leaders see each other), and "Minha equipe" narrows even the Administrator's view.
        Assert.Equal(3, (int)(await WorkGroupTeam.JsonAsync(await davi.GetAsync("/api/time-entries?from=2026-11-01&to=2026-11-30", ct), ct))["total"]!);
        Assert.Equal(0, (int)(await WorkGroupTeam.JsonAsync(await team.Admin.GetAsync("/api/time-entries?team=true", ct), ct))["total"]!); // the admin is no Professional

        // The time Datasets count exactly what the list shows the leader (ADR-0040 §1).
        await using (var scope = factory.Services.CreateTenantScope(tenant))
        {
            var access = await scope.ServiceProvider.GetRequiredService<IAccess>().OfAsync(
                new ClaimsPrincipal(new ClaimsIdentity([new Claim(LegalDeskClaims.UserName, "carla.lider"), new Claim(LegalDeskClaims.Tenant, tenant)], "test", LegalDeskClaims.UserName, LegalDeskClaims.Roles)), ct);
            var datasets = scope.ServiceProvider.GetServices<IDataset>().ToDictionary(d => d.Key);
            var period = new DateRange(new(2026, 11, 1), new(2026, 11, 30));
            var entries = await datasets["time-entries"].QueryAsync(new DatasetQuery([], [DatasetMeasure.Count], Period: period), access, ct);
            Assert.Equal(3, (int)entries.Rows.Sum(r => r.Measures[0]));
            var days = await datasets["professional-days"].QueryAsync(new DatasetQuery([], [DatasetMeasure.Sum("recordedMinutes")], Period: period), access, ct);
            Assert.Equal(180, (int)days.Rows.Sum(r => r.Measures[0]));

            // The directory reads a leader's groups once per request (scope), however many entries ask.
            var directory = scope.ServiceProvider.GetRequiredService<IWorkGroupDirectory>();
            var first = await directory.ManagedAsync("carla.lider", WorkGroupPurpose.TimeEntries, ct);
            Assert.Same(first, await directory.ManagedAsync("carla.lider", WorkGroupPurpose.TimeEntries, ct));
            Assert.False(first[Guid.Parse(team.Davi)].LeadsAsMember);
            Assert.True(first[Guid.Parse(team.Bruno)].LeadsAsMember);
        }

        // Cut-off Unlocks: a leader unlocks a member's days, not a fellow leader's.
        var unlockable = await carla.PostAsJsonAsync("/api/cutoff-unlocks", new { professionalId = team.Davi, from = "2026-11-02", to = "2026-11-03", until = "2099-01-01T18:00", reason = "Correção" }, ct);
        Assert.Equal(HttpStatusCode.Forbidden, unlockable.StatusCode);
        Assert.Contains("not-your-team", await unlockable.Content.ReadAsStringAsync(ct), StringComparison.Ordinal);
        // Her member's days pass the team check; these are not closed (no Cut-off here), which is the next check.
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await carla.PostAsJsonAsync("/api/cutoff-unlocks", new { professionalId = team.Bruno, from = "2026-11-02", to = "2026-11-03", until = "2099-01-01T18:00", reason = "Correção" }, ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await bruno.PostAsJsonAsync("/api/cutoff-unlocks", new { professionalId = team.Carla, from = "2026-11-02", to = "2026-11-03", until = "2099-01-01T18:00", reason = "Correção" }, ct)).StatusCode);
        Assert.Empty((await bruno.GetFromJsonAsync<JsonArray>("/api/cutoff-unlocks", ct))!);

        // 6. Deactivating the group takes the rights away at once.
        await WorkGroupTeam.JsonAsync(await team.Admin.PutAsJsonAsync($"/api/work-groups/{(string)contencioso["id"]!}", new
        {
            version = (int)contencioso["version"]!,
            name = "Contencioso",
            active = false,
            purposes = new[] { "TimeEntries" },
            leadersOverMembers = new[] { "Record", "Change" },
            leadersSeeLeaders = true,
            leadersOverLeaders = new[] { "Record" },
        }, ct), ct);
        Assert.Equal(HttpStatusCode.Forbidden, (await carla.PostAsJsonAsync("/api/time-entries", Entry(team.Bruno), ct)).StatusCode);
        Assert.Equal(0, (int)(await WorkGroupTeam.JsonAsync(await carla.GetAsync("/api/time-entries?from=2026-11-01&to=2026-11-30", ct), ct))["total"]!); // she has no time of her own
    }
}
