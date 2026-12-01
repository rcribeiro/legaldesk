using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using LegalDesk.TestSupport;

namespace LegalDesk.Host.Api.Tests;

/// <summary>
/// Recording for others no longer shows everyone's time (ADR-0036 §11; docs/specs/access-by-permission.md §3.4, example 10): a
/// secretary sees her own time, her Work Groups' and the entries she recorded; everyone's needs <c>time-entries.view-all</c>
/// (or <c>approve-any</c>). Synthetic data only.
/// </summary>
public sealed class RecordForOthersScopeTests(DatabaseFixture database)
{
    [Fact]
    public async Task A_secretary_sees_her_team_and_what_she_recorded_never_every_partners_time()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = new ApiFactory(database);
        const string tenant = "rfo_scope";
        var team = await WorkGroupTeam.CreateAsync(factory, tenant, ct);
        var admin = team.Admin;
        var profiles = (await admin.GetFromJsonAsync<JsonArray>("/api/access/profiles", ct))!;
        var secretary = (string)profiles.Single(p => (string?)p!["builtInKey"] == "secretary")!["id"]!;
        await WorkGroupTeam.JsonAsync(await admin.PutAsJsonAsync("/api/access/users/sara.secretaria/profiles", new { profileIds = new[] { secretary } }, ct), ct);
        var person = (string)(await WorkGroupTeam.JsonAsync(await admin.PostAsJsonAsync("/api/persons", new { kind = "Individual", name = "Sara Fictícia", taxId = "86288366757" }, ct), ct, HttpStatusCode.Created))["id"]!;
        var category = (string)(await WorkGroupTeam.JsonAsync(await admin.PostAsJsonAsync("/api/professional-categories", new { code = "SEC", name = "Secretaria" }, ct), ct, HttpStatusCode.Created))["id"]!;
        var sara = (string)(await WorkGroupTeam.JsonAsync(await admin.PostAsJsonAsync("/api/professionals",
            new { personId = person, initials = "SF", startedOn = "2024-01-02", login = "sara.secretaria", period = new { officeId = await StaffReferences.OfficeAsync(admin), practiceGroupId = await StaffReferences.PracticeGroupAsync(admin), categoryId = category, partner = false, dailyHours = 8m } }, ct), ct, HttpStatusCode.Created))["id"]!;
        // "Secretaria do Dr. Davi": Sara leads Davi with record and change.
        await WorkGroupTeam.JsonAsync(await admin.PostAsJsonAsync("/api/work-groups", new
        {
            name = "Secretaria do Dr. Davi",
            purposes = new[] { "TimeEntries" },
            leadersOverMembers = new[] { "Record", "Change" },
            members = new object[] { new { professionalId = sara, role = "Leader" }, new { professionalId = team.Davi, role = "Member" } },
        }, ct), ct, HttpStatusCode.Created);

        var day = DateOnly.FromDateTime(DateTime.UtcNow.AddHours(-3)).ToString("yyyy-MM-dd"); // today in Brasília (the Tenant's day), never a future one
        object Entry(string professionalId) =>
            new { professionalId, matterId = team.Matter, activityTypeId = team.ActivityType, workedOn = day, minutes = 60, narrative = "Pesquisa fictícia" };
        var carla = factory.CreateClient().As("carla.lider", tenant, "user");
        var davi = factory.CreateClient().As("davi.lider", tenant, "user");
        var carlas = await WorkGroupTeam.JsonAsync(await carla.PostAsJsonAsync("/api/time-entries", Entry(team.Carla), ct), ct, HttpStatusCode.Created);
        var davis = await WorkGroupTeam.JsonAsync(await davi.PostAsJsonAsync("/api/time-entries", Entry(team.Davi), ct), ct, HttpStatusCode.Created);
        var secretaryClient = factory.CreateClient().As("sara.secretaria", tenant, "user");
        async Task<List<string>> ListAsync(HttpClient who, string query = "") =>
            (await who.GetFromJsonAsync<JsonObject>($"/api/time-entries?pageSize=200{query}", ct))!["items"]!.AsArray().Select(i => (string)i!["id"]!).ToList();

        // Carla's time, recorded by Carla: not Sara's to see (list, single read, filter by Carla).
        Assert.DoesNotContain((string)carlas["id"]!, await ListAsync(secretaryClient));
        Assert.Equal(HttpStatusCode.NotFound, (await secretaryClient.GetAsync($"/api/time-entries/{(string)carlas["id"]!}", ct)).StatusCode);
        Assert.Empty(await ListAsync(secretaryClient, $"&professionalId={team.Carla}"));
        // Davi's, through her group.
        Assert.Contains((string)davis["id"]!, await ListAsync(secretaryClient));

        // The Timesheet's Matter picker searches for whoever she may record for: Carla too (record-for-others), not for Bruno as
        // a plain lawyer; Bruno looking up for Carla is refused.
        Assert.Equal(HttpStatusCode.OK, (await secretaryClient.GetAsync($"/api/time-entries/matter-lookup?professionalId={team.Carla}&q=Consultoria", ct)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await secretaryClient.GetAsync($"/api/time-entries/matter-lookup?professionalId={team.Davi}", ct)).StatusCode);
        var lawyer = factory.CreateClient().As("bruno.lawyer", tenant, "user");
        var lawyerProfiles = (await admin.GetFromJsonAsync<JsonArray>("/api/access/profiles", ct))!;
        await WorkGroupTeam.JsonAsync(await admin.PutAsJsonAsync("/api/access/users/bruno.lawyer/profiles", new
        {
            version = await WorkGroupTeam.VersionAsync(admin, "bruno.lawyer", ct),
            profileIds = new[] { (string)lawyerProfiles.Single(p => (string?)p!["builtInKey"] == "lawyer")!["id"]! },
        }, ct), ct);
        Assert.Equal(HttpStatusCode.Forbidden, (await lawyer.GetAsync($"/api/time-entries/matter-lookup?professionalId={team.Carla}", ct)).StatusCode);

        // She still records for anyone (record-for-others), and then sees what she recorded.
        var forCarla = await WorkGroupTeam.JsonAsync(await secretaryClient.PostAsJsonAsync("/api/time-entries", Entry(team.Carla), ct), ct, HttpStatusCode.Created);
        Assert.Contains((string)forCarla["id"]!, await ListAsync(secretaryClient));
        Assert.Equal(HttpStatusCode.OK, (await secretaryClient.GetAsync($"/api/time-entries/{(string)forCarla["id"]!}", ct)).StatusCode);
        Assert.Equal([(string)forCarla["id"]!], await ListAsync(secretaryClient, $"&professionalId={team.Carla}"));
        // "Minha equipe" is the team only.
        Assert.DoesNotContain((string)forCarla["id"]!, await ListAsync(secretaryClient, "&team=true"));

        // view-all sees everyone's.
        var all = await ListAsync(admin);
        Assert.Contains((string)carlas["id"]!, all);
        Assert.Contains((string)forCarla["id"]!, all);
    }
}
