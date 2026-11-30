using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using LegalDesk.Platform.Tenancy.Application;
using LegalDesk.TestSupport;
using Microsoft.Extensions.DependencyInjection;

namespace LegalDesk.Host.Api.Tests;

/// <summary>Work Groups: the model, its rules, history and Permission (ADR-0043; docs/specs/work-groups.md). Synthetic data only.</summary>
public sealed class WorkGroupApiTests(DatabaseFixture database)
{
    [Fact]
    public async Task Tenant_Admins_create_and_change_groups_and_members_and_every_change_is_in_the_history()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = new ApiFactory(database);
        var team = await WorkGroupTeam.CreateAsync(factory, "wg_model", ct);
        var admin = team.Admin;

        // Name, purposes and rights are checked.
        await WorkGroupTeam.AssertProblemAsync(admin.PostAsJsonAsync("/api/work-groups", new { name = " ", purposes = Array.Empty<string>() }, ct), "required", ct);
        await WorkGroupTeam.AssertProblemAsync(admin.PostAsJsonAsync("/api/work-groups",
            new { name = "Sem visão", purposes = new[] { "TimeEntries" }, leadersOverLeaders = new[] { "Record" } }, ct), "leaders-rights-need-see", ct);

        var created = await WorkGroupTeam.JsonAsync(await admin.PostAsJsonAsync("/api/work-groups", new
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
        var id = (string)created["id"]!;
        Assert.True((bool)created["active"]!);
        Assert.Equal(["TimeEntries"], created["purposes"]!.AsArray().Select(p => (string)p!));
        Assert.Equal(3, created["members"]!.AsArray().Count);
        Assert.Equal("Leader", (string)created["members"]![0]!["role"]!);

        // The name is unique ignoring case; a lawyer can read but not change groups.
        await WorkGroupTeam.AssertProblemAsync(admin.PostAsJsonAsync("/api/work-groups", new { name = "contencioso", purposes = new[] { "Agenda" } }, ct), "duplicate-name", ct);
        Assert.Equal(HttpStatusCode.Forbidden, (await team.Lawyer.PostAsJsonAsync("/api/work-groups", new { name = "Meu grupo", purposes = new[] { "Agenda" } }, ct)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await team.Lawyer.GetAsync($"/api/work-groups/{id}", ct)).StatusCode);

        // Members: once each; an inactive Professional can't be added.
        await WorkGroupTeam.AssertProblemAsync(admin.PutAsJsonAsync($"/api/work-groups/{id}/members", new
        {
            version = (int)created["version"]!,
            members = new object[] { new { professionalId = team.Carla, role = "Leader" }, new { professionalId = team.Carla, role = "Member" } },
        }, ct), "duplicate-member", ct);
        await WorkGroupTeam.JsonAsync(await admin.PostAsJsonAsync($"/api/professionals/{team.Eva}/deactivate", new { reason = "Saiu do escritório", on = "2026-11-01" }, ct), ct);
        await WorkGroupTeam.AssertProblemAsync(admin.PutAsJsonAsync($"/api/work-groups/{id}/members", new
        {
            version = (int)created["version"]!,
            members = new object[] { new { professionalId = team.Eva, role = "Member" } },
        }, ct), "professional-inactive", ct);

        var changed = await WorkGroupTeam.JsonAsync(await admin.PutAsJsonAsync($"/api/work-groups/{id}/members", new
        {
            version = (int)created["version"]!,
            members = new object[] { new { professionalId = team.Carla, role = "Leader" }, new { professionalId = team.Bruno, role = "Leader" } },
        }, ct), ct);
        Assert.True((int)changed["version"]! > (int)created["version"]!);
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PutAsJsonAsync($"/api/work-groups/{id}/members", new { version = (int)created["version"]!, members = Array.Empty<object>() }, ct)).StatusCode);

        var renamed = await WorkGroupTeam.JsonAsync(await admin.PutAsJsonAsync($"/api/work-groups/{id}", new
        {
            version = (int)changed["version"]!,
            name = "Contencioso Cível",
            active = false,
            purposes = new[] { "TimeEntries", "Expenses" },
            leadersOverMembers = new[] { "Record" },
            leadersSeeLeaders = false,
        }, ct), ct);
        Assert.False((bool)renamed["active"]!);
        Assert.Empty(renamed["leadersOverLeaders"]!.AsArray());

        var history = (await admin.GetFromJsonAsync<JsonArray>($"/api/work-groups/{id}/history", ct))!.Select(h => (string)h!["change"]!).ToList();
        Assert.Equal(3, history.Count);
        Assert.Contains("name: Contencioso → Contencioso Cível", history[0], StringComparison.Ordinal);
        Assert.Contains("deactivated", history[0], StringComparison.Ordinal);
        Assert.Contains("+Expenses", history[0], StringComparison.Ordinal);
        Assert.Equal("members: BF Member → Leader -DF", history[1]);
        Assert.StartsWith("created: Contencioso;", history[2], StringComparison.Ordinal);
        Assert.Contains("+CF (Leader)", history[2], StringComparison.Ordinal);

        // A Professional's groups; the list with its status tabs, search and export.
        var ofBruno = (await team.Lawyer.GetFromJsonAsync<JsonArray>($"/api/professionals/{team.Bruno}/work-groups", ct))!;
        Assert.Equal(("Contencioso Cível", "Leader"), ((string)ofBruno[0]!["name"]!, (string)ofBruno[0]!["role"]!));
        await WorkGroupTeam.JsonAsync(await admin.PostAsJsonAsync("/api/work-groups", new { name = "Agenda Sócios", purposes = new[] { "Agenda" } }, ct), ct, HttpStatusCode.Created);
        var list = await WorkGroupTeam.JsonAsync(await admin.GetAsync("/api/work-groups?active=true", ct), ct);
        Assert.Equal((1, 1, 2), ((int)list["counts"]!["active"]!, (int)list["counts"]!["inactive"]!, (int)list["counts"]!["all"]!));
        Assert.Equal("Agenda Sócios", (string)list["items"]![0]!["name"]!);
        var searched = await WorkGroupTeam.JsonAsync(await admin.GetAsync("/api/work-groups?search=civel", ct), ct);
        Assert.Equal(2, (int)searched["items"]![0]!["leaders"]!);
        var filtered = await WorkGroupTeam.JsonAsync(await admin.GetAsync("/api/work-groups?f=expenses:eq:true", ct), ct);
        Assert.Equal(1, (int)filtered["total"]!);
        var csv = await admin.GetStringAsync("/api/work-groups/export?sort=name", ct);
        Assert.Contains("name;active;purposes", csv.Split('\n')[0], StringComparison.Ordinal);
        Assert.Contains("\"Contencioso Cível\";\"false\";\"TimeEntries Expenses\"", csv, StringComparison.Ordinal);
    }
}

/// <summary>A synthetic firm for Work Group tests: Tenant Admin, Professionals BF (bruno.lawyer), CF, DF and EF, a Matter and an Activity Type.</summary>
internal sealed record WorkGroupTeam(HttpClient Admin, HttpClient Lawyer, string Bruno, string Carla, string Davi, string Eva, string Matter, string ActivityType)
{
    public static async Task<WorkGroupTeam> CreateAsync(ApiFactory factory, string tenant, CancellationToken ct)
    {
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<TenantProvisioner>().ProvisionAsync(tenant, $"Synthetic Firm {tenant}", ct);
        }

        var admin = factory.CreateClient().As("ana.admin", tenant, "tenant-admin", "user");
        var lawyer = factory.CreateClient().As("bruno.lawyer", tenant, "user");
        var category = (string)(await JsonAsync(await admin.PostAsJsonAsync("/api/professional-categories", new { code = "ADV", name = "Advogado" }, ct), ct, HttpStatusCode.Created))["id"]!;
        async Task<string> ProfessionalAsync(string name, string taxId, string initials, string? login)
        {
            var person = (string)(await JsonAsync(await admin.PostAsJsonAsync("/api/persons", new { kind = "Individual", name, taxId }, ct), ct, HttpStatusCode.Created))["id"]!;
            return (string)(await JsonAsync(await admin.PostAsJsonAsync("/api/professionals",
                new { personId = person, initials, startedOn = "2024-01-02", login, period = new { categoryId = category, partner = false, dailyHours = 8m } }, ct), ct, HttpStatusCode.Created))["id"]!;
        }

        var bruno = await ProfessionalAsync("Bruno Fictício", "39053344705", "BF", "bruno.lawyer");
        var carla = await ProfessionalAsync("Carla Fictícia", "11144477735", "CF", "carla.lider");
        var davi = await ProfessionalAsync("Davi Fictício", "52998224725", "DF", "davi.lider");
        var eva = await ProfessionalAsync("Eva Fictícia", "71428793860", "EF", "eva.socia");
        var client = await JsonAsync(await admin.PostAsJsonAsync("/api/clients", new
        {
            person = new { kind = "Company", name = "Empresa Fictícia Ltda", taxId = "11222333000181", addresses = new[] { new { street = "Rua Exemplo", municipalityCode = "3550308", main = true } } },
        }, ct), ct, HttpStatusCode.Created);
        var matter = (string)(await JsonAsync(await admin.PostAsJsonAsync("/api/matters", new { clientId = (string)client["id"]!, title = "Consultoria Fictícia", openedOn = "2024-01-02" }, ct), ct, HttpStatusCode.Created))["id"]!;
        var type = (string)(await JsonAsync(await admin.PostAsJsonAsync("/api/activity-types", new { name = "Pesquisa" }, ct), ct, HttpStatusCode.Created))["id"]!;
        return new WorkGroupTeam(admin, lawyer, bruno, carla, davi, eva, matter, type);
    }

    public static async Task AssertProblemAsync(Task<HttpResponseMessage> call, string code, CancellationToken ct)
    {
        var response = await call;
        var body = await response.Content.ReadAsStringAsync(ct);
        Assert.True(response.StatusCode == HttpStatusCode.UnprocessableEntity, $"{response.StatusCode}: {body}");
        Assert.Contains($"\"{code}\"", body, StringComparison.Ordinal);
    }

    public static async Task<JsonObject> JsonAsync(HttpResponseMessage response, CancellationToken ct, HttpStatusCode expected = HttpStatusCode.OK)
    {
        var body = await response.Content.ReadAsStringAsync(ct);
        Assert.True(response.StatusCode == expected, $"{response.StatusCode}: {body}");
        return JsonNode.Parse(body)!.AsObject();
    }
}
