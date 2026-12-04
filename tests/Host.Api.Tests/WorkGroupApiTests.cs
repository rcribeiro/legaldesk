using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using LegalDesk.Platform.Identity.Contracts;
using LegalDesk.Platform.Tenancy;
using LegalDesk.Platform.Tenancy.Application;
using LegalDesk.TestSupport;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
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
            members = new object[] { new { professionalId = team.Carla, role = "Leader" }, new { professionalId = team.Carla, role = "Leader" } },
        }, ct), "duplicate-member", ct);
        await WorkGroupTeam.JsonAsync(await admin.PostAsJsonAsync($"/api/professionals/{team.Eva}/deactivate", new { reason = "Saiu do escritório", on = "2026-11-01" }, ct), ct);
        await WorkGroupTeam.AssertProblemAsync(admin.PutAsJsonAsync($"/api/work-groups/{id}/members", new
        {
            version = (int)created["version"]!,
            members = new object[] { new { professionalId = team.Eva, role = "Member" } },
        }, ct), "inactive-member", ct);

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

        var historyPage = (await admin.GetFromJsonAsync<JsonObject>($"/api/work-groups/{id}/history", ct))!;
        var history = historyPage["items"]!.AsArray().Select(h => (string)h!["change"]!).ToList();
        Assert.Null(historyPage["next"]?.GetValue<Guid?>());
        Assert.Equal(3, history.Count);
        // Structured, so the screen words it in the User's language (I-05).
        var settings = JsonNode.Parse(history[0])!["items"]!.AsArray();
        Assert.Contains(settings, i => (string)i!["t"]! == "name" && (string)i["before"]! == "Contencioso" && (string)i["after"]! == "Contencioso Cível");
        Assert.Contains(settings, i => (string)i!["t"]! == "active" && !(bool)i["after"]!);
        Assert.Contains(settings, i => (string)i!["t"]! == "purposes" && i["added"]!.AsArray().Select(p => (string)p!).SequenceEqual(["Expenses"]));
        var membersChange = JsonNode.Parse(history[1])!["items"]![0]!;
        Assert.Equal("members", (string)membersChange["t"]!);
        var memberChanges = membersChange["changes"]!.AsArray();
        Assert.Contains(memberChanges, c => (string)c!["k"]! == "RoleChanged" && (string)c["who"]! == "BF" && (string)c["after"]! == "Leader");
        Assert.Contains(memberChanges, c => (string)c!["k"]! == "Removed" && (string)c["who"]! == "DF");
        var createdChange = JsonNode.Parse(history[2])!["items"]!.AsArray();
        Assert.Equal("created", (string)createdChange[0]!["t"]!);
        Assert.Equal("Contencioso", (string)createdChange[0]!["name"]!);
        Assert.Contains(createdChange[1]!["changes"]!.AsArray(), a => (string)a!["k"]! == "Added" && (string)a["who"]! == "CF" && (string)a["role"]! == "Leader");

        // The history pages by keyset: two rows, then the third.
        var page1 = (await admin.GetFromJsonAsync<JsonObject>($"/api/work-groups/{id}/history?pageSize=2", ct))!;
        Assert.Equal(2, page1["items"]!.AsArray().Count);
        var page2 = (await admin.GetFromJsonAsync<JsonObject>($"/api/work-groups/{id}/history?pageSize=2&before={(string)page1["next"]!}", ct))!;
        Assert.Contains("\"created\"", (string)page2["items"]![0]!["change"]!, StringComparison.Ordinal);

        // One save for settings and members; memberships have periods: removed ones end, re-added ones start again.
        var oneSave = await WorkGroupTeam.JsonAsync(await admin.PutAsJsonAsync($"/api/work-groups/{id}", new
        {
            version = (int)renamed["version"]!,
            name = "Contencioso Cível",
            active = true,
            purposes = new[] { "TimeEntries" },
            leadersOverMembers = new[] { "Record" },
            members = new object[] { new { professionalId = team.Carla, role = "Leader" }, new { professionalId = team.Davi, role = "Member" } },
        }, ct), ct);
        Assert.Equal(["CF", "DF"], oneSave["members"]!.AsArray().Select(x => (string)x!["professional"]!["initials"]!));
        Assert.NotNull((string?)oneSave["members"]![1]!["joinedOn"]);
        await using (var scope = factory.Services.CreateTenantScope("wg_model"))
        {
            var db = scope.ServiceProvider.GetRequiredService<LegalDesk.Modules.TimeExpense.Infrastructure.TimeExpenseDbContext>();
            var group = await db.WorkGroups.AsNoTracking().SingleAsync(g => g.Id == Guid.Parse(id), ct);
            Assert.Equal(2, group.Memberships.Count(x => x.ProfessionalId == Guid.Parse(team.Davi))); // left, then joined again
            // Member, then Leader from the same first day (the same membership, no zero-day row), then out.
            Assert.Equal((1, 0), (group.Memberships.Count(x => x.ProfessionalId == Guid.Parse(team.Bruno) && x.LeftOn != null), group.Members.Count(x => x.ProfessionalId == Guid.Parse(team.Bruno))));
            Assert.Equal(2, group.Members.Count);
        }

        // Accents and case don't make a new name.
        await WorkGroupTeam.AssertProblemAsync(admin.PostAsJsonAsync("/api/work-groups", new { name = "CONTENCIOSO CIVEL", purposes = new[] { "Agenda" } }, ct), "duplicate-name", ct);

        // A Professional's groups; the list with its status tabs, search and export.
        var ofBruno = (await team.Lawyer.GetFromJsonAsync<JsonArray>($"/api/professionals/{team.Bruno}/work-groups", ct))!;
        Assert.Empty(ofBruno); // he left the group
        var ofDavi = (await team.Lawyer.GetFromJsonAsync<JsonArray>($"/api/professionals/{team.Davi}/work-groups", ct))!;
        Assert.Equal(("Contencioso Cível", "Member"), ((string)ofDavi[0]!["name"]!, (string)ofDavi[0]!["role"]!));
        await WorkGroupTeam.JsonAsync(await admin.PostAsJsonAsync("/api/work-groups", new { name = "Agenda Sócios", purposes = new[] { "Agenda" } }, ct), ct, HttpStatusCode.Created);
        var list = await WorkGroupTeam.JsonAsync(await admin.GetAsync("/api/work-groups?active=false", ct), ct);
        Assert.Equal((2, 0, 2), ((int)list["counts"]!["active"]!, (int)list["counts"]!["inactive"]!, (int)list["counts"]!["all"]!));
        Assert.Empty(list["items"]!.AsArray());
        var searched = await WorkGroupTeam.JsonAsync(await admin.GetAsync("/api/work-groups?search=civel", ct), ct);
        Assert.Equal((1, 1), ((int)searched["items"]![0]!["leaders"]!, (int)searched["items"]![0]!["members"]!));
        var filtered = await WorkGroupTeam.JsonAsync(await admin.GetAsync("/api/work-groups?f=expenses:eq:true", ct), ct);
        Assert.Equal(0, (int)filtered["total"]!);
        var csv = await admin.ExportStringAsync("work-groups", "sort=name", ct);
        Assert.Contains(ExportClient.Headers("name", "active", "purposes"), csv.Split('\n')[0], StringComparison.Ordinal);
        Assert.Contains("\"Contencioso Cível\";\"Sim\";\"Timesheet (horas)\"", csv, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Admins_set_and_change_membership_dates_which_decide_whose_days_a_leader_approves()
    {
        var ct = TestContext.Current.CancellationToken;
        var clock = new FixedClock(new DateTimeOffset(2026, 11, 20, 10, 0, 0, TimeSpan.FromHours(-3)));
        await using var factory = new ApiFactory(database).WithWebHostBuilder(b => b.ConfigureTestServices(s => s.AddSingleton<TimeProvider>(clock)));
        const string tenant = "wg_dates";
        var team = await WorkGroupTeam.CreateAsync(factory, tenant, ct);
        var admin = team.Admin;
        var carla = factory.CreateClient().As("carla.lider", tenant, "user");
        var entry = await WorkGroupTeam.JsonAsync(await team.Lawyer.PostAsJsonAsync("/api/time-entries", new
        {
            professionalId = team.Bruno,
            matterId = team.Matter,
            activityTypeId = team.ActivityType,
            workedOn = "2026-11-05",
            minutes = 60,
            narrative = "Pesquisa fictícia",
        }, ct), ct, HttpStatusCode.Created);
        Task<HttpResponseMessage> ApproveAsync() =>
            carla.PostAsJsonAsync($"/api/time-entries/{(string)entry["id"]!}/approval", new { action = "Approve", version = (int)entry["version"]! }, ct);

        // A first day may be in the past, never after today; Carla, added today, leads Bruno only from today.
        await WorkGroupTeam.AssertProblemAsync(admin.PostAsJsonAsync("/api/work-groups", new
        {
            name = "Tributário",
            purposes = new[] { "TimeEntries" },
            members = new object[] { new { professionalId = team.Carla, role = "Leader", joinedOn = "2026-11-21" } },
        }, ct), "joined-in-future", ct);
        var group = await WorkGroupTeam.JsonAsync(await admin.PostAsJsonAsync("/api/work-groups", new
        {
            name = "Tributário",
            purposes = new[] { "TimeEntries" },
            members = new object[] { new { professionalId = team.Carla, role = "Leader" }, new { professionalId = team.Bruno, role = "Member", joinedOn = "2026-11-01" } },
        }, ct), ct, HttpStatusCode.Created);
        var id = (string)group["id"]!;
        Assert.Equal(("2026-11-20", "2026-11-01"), ((string)group["members"]![0]!["joinedOn"]!, (string)group["members"]![1]!["joinedOn"]!));
        Assert.Equal(HttpStatusCode.NotFound, (await ApproveAsync()).StatusCode); // 05/11: before Carla led, she doesn't even see it

        object Members(object carlaMember, object brunoMember) => new { version = (int)group["version"]!, members = new[] { carlaMember, brunoMember } };
        var bruno = new { professionalId = team.Bruno, role = "Member" };
        // The end can't be after today nor on or before the first day.
        await WorkGroupTeam.AssertProblemAsync(admin.PutAsJsonAsync($"/api/work-groups/{id}/members",
            Members(new { professionalId = team.Carla, role = "Leader", leftOn = "2026-11-21" }, bruno), ct), "left-in-future", ct);
        await WorkGroupTeam.AssertProblemAsync(admin.PutAsJsonAsync($"/api/work-groups/{id}/members",
            Members(new { professionalId = team.Carla, role = "Leader", leftOn = "2026-11-20" }, bruno), ct), "left-before-joined", ct);
        // A new role can't start before the current one did.
        await WorkGroupTeam.AssertProblemAsync(admin.PutAsJsonAsync($"/api/work-groups/{id}/members",
            Members(new { professionalId = team.Carla, role = "Member", joinedOn = "2026-11-10" }, bruno), ct), "role-change-before-start", ct);

        // Carla takes over the open month: her first day moves to 01/11, and she approves Bruno's 05/11.
        group = await WorkGroupTeam.JsonAsync(await admin.PutAsJsonAsync($"/api/work-groups/{id}/members",
            Members(new { professionalId = team.Carla, role = "Leader", joinedOn = "2026-11-01" }, bruno), ct), ct);
        Assert.Equal("2026-11-01", (string)group["members"]![0]!["joinedOn"]!);
        entry = await WorkGroupTeam.JsonAsync(await ApproveAsync(), ct);
        Assert.Equal("Approved", (string)entry["approval"]!["status"]!);

        // Bruno's membership ends on 10/11 (a past day): he is listed among the past memberships, history kept.
        group = await WorkGroupTeam.JsonAsync(await admin.PutAsJsonAsync($"/api/work-groups/{id}/members",
            Members(new { professionalId = team.Carla, role = "Leader" }, new { professionalId = team.Bruno, role = "Member", leftOn = "2026-11-10" }), ct), ct);
        Assert.Equal(["CF"], group["members"]!.AsArray().Select(x => (string)x!["professional"]!["initials"]!));
        var past = Assert.Single(group["pastMembers"]!.AsArray());
        Assert.Equal(("BF", "2026-11-01", "2026-11-10"), ((string)past!["professional"]!["initials"]!, (string)past["joinedOn"]!, (string)past["leftOn"]!));

        // He comes back: not on days his ended membership covers (one membership per Professional and group on any day).
        await WorkGroupTeam.AssertProblemAsync(admin.PutAsJsonAsync($"/api/work-groups/{id}/members",
            new { version = (int)group["version"]!, members = new object[] { new { professionalId = team.Carla, role = "Leader" }, new { professionalId = team.Bruno, role = "Member", joinedOn = "2026-11-09" } } }, ct),
            "overlapping-membership", ct);
        group = await WorkGroupTeam.JsonAsync(await admin.PutAsJsonAsync($"/api/work-groups/{id}/members",
            new { version = (int)group["version"]!, members = new object[] { new { professionalId = team.Carla, role = "Leader" }, new { professionalId = team.Bruno, role = "Member", joinedOn = "2026-11-15" } } }, ct), ct);
        Assert.Equal("2026-11-15", (string)group["members"]!.AsArray().Single(x => (string)x!["professional"]!["initials"]! == "BF")!["joinedOn"]!);

        var history = (await admin.GetFromJsonAsync<JsonObject>($"/api/work-groups/{id}/history", ct))!["items"]!.AsArray().Select(h => (string)h!["change"]!).ToList();
        // The clock stands still, so the rows share their instant: compared as a set.
        Assert.Equal(4, history.Count);
        // Each row's membership changes, as "kind who role/days" (the screen words them in the User's language).
        static List<string> Changes(string row) => [.. JsonNode.Parse(row)!["items"]!.AsArray().Where(i => (string)i!["t"]! == "members")
            .SelectMany(i => i!["changes"]!.AsArray()).Select(c => string.Join(' ', c!.AsObject().Select(p => (string?)p.Value)))];
        var rows = history.Select(Changes).ToList();
        Assert.Contains(rows, r => r.SequenceEqual(["Added BF Member 2026-11-15"]));
        Assert.Contains(rows, r => r.SequenceEqual(["Ended BF Member 2026-11-10"]));
        Assert.Contains(rows, r => r.SequenceEqual(["StartMoved CF Leader 2026-11-20 2026-11-01"]));
        Assert.Contains(rows, r => r.SequenceEqual(["Added CF Leader", "Added BF Member 2026-11-01"]));
    }

    [Fact]
    public async Task A_Leader_who_is_also_a_Member_is_approved_by_the_other_Leaders_and_fellow_Leaders_approve_each_other_with_the_change_right()
    {
        var ct = TestContext.Current.CancellationToken;
        var clock = new FixedClock(new DateTimeOffset(2026, 11, 20, 10, 0, 0, TimeSpan.FromHours(-3)));
        await using var factory = new ApiFactory(database).WithWebHostBuilder(b => b.ConfigureTestServices(s => s.AddSingleton<TimeProvider>(clock)));
        const string tenant = "wg_dual";
        var team = await WorkGroupTeam.CreateAsync(factory, tenant, ct);
        var admin = team.Admin;
        var carla = factory.CreateClient().As("carla.lider", tenant, "user");
        var davi = factory.CreateClient().As("davi.lider", tenant, "user");
        async Task<JsonObject> RecordAsync(HttpClient who, string professionalId) =>
            await WorkGroupTeam.JsonAsync(await who.PostAsJsonAsync("/api/time-entries", new
            {
                professionalId,
                matterId = team.Matter,
                activityTypeId = team.ActivityType,
                workedOn = "2026-11-20",
                minutes = 30,
                narrative = "Pesquisa fictícia",
            }, ct), ct, HttpStatusCode.Created);
        Task<HttpResponseMessage> ApproveAsync(HttpClient who, JsonObject entry) =>
            who.PostAsJsonAsync($"/api/time-entries/{(string)entry["id"]!}/approval", new { action = "Approve", version = (int)entry["version"]! }, ct);

        // Davi leads Bruno and is also a Member, led by Carla; leaders don't see each other and have no rights over members.
        var group = await WorkGroupTeam.JsonAsync(await admin.PostAsJsonAsync("/api/work-groups", new
        {
            name = "Contencioso",
            purposes = new[] { "TimeEntries" },
            members = new object[]
            {
                new { professionalId = team.Carla, role = "Leader" }, new { professionalId = team.Davi, role = "Leader" },
                new { professionalId = team.Davi, role = "Member" }, new { professionalId = team.Bruno, role = "Member" },
            },
        }, ct), ct, HttpStatusCode.Created);
        Assert.Equal(["CF:Leader", "DF:Leader", "BF:Member", "DF:Member"],
            group["members"]!.AsArray().Select(x => $"{(string)x!["professional"]!["initials"]!}:{(string)x["role"]!}"));

        var davis = await RecordAsync(davi, team.Davi);
        var brunos = await RecordAsync(team.Lawyer, team.Bruno);
        var carlas = await RecordAsync(carla, team.Carla);
        Assert.Equal("Approved", (string)(await WorkGroupTeam.JsonAsync(await ApproveAsync(carla, davis), ct))["approval"]!["status"]!); // Davi as Member
        Assert.Equal("Approved", (string)(await WorkGroupTeam.JsonAsync(await ApproveAsync(davi, brunos), ct))["approval"]!["status"]!); // Davi as Leader
        Assert.Equal(HttpStatusCode.NotFound, (await ApproveAsync(davi, carlas)).StatusCode); // Carla is only a Leader: Davi doesn't see her time

        // Leaders see each other and may change each other's time: fellow Leaders approve each other (LegalDesk 12).
        await WorkGroupTeam.JsonAsync(await admin.PutAsJsonAsync($"/api/work-groups/{(string)group["id"]!}", new
        {
            version = (int)group["version"]!,
            name = "Contencioso",
            purposes = new[] { "TimeEntries" },
            leadersSeeLeaders = true,
            leadersOverLeaders = new[] { "Change" },
        }, ct), ct);
        Assert.Equal("Approved", (string)(await WorkGroupTeam.JsonAsync(await ApproveAsync(davi, carlas), ct))["approval"]!["status"]!);

        // The legal team keeps LegalDesk 12's rule: once in the group, and in one legal team only.
        await WorkGroupTeam.AssertProblemAsync(admin.PostAsJsonAsync("/api/work-groups", new
        {
            name = "Equipe A",
            purposes = new[] { "LegalTeam" },
            members = new object[] { new { professionalId = team.Bruno, role = "Leader" }, new { professionalId = team.Bruno, role = "Member" } },
        }, ct), "legal-team-duplicate", ct);
        await WorkGroupTeam.JsonAsync(await admin.PostAsJsonAsync("/api/work-groups", new
        {
            name = "Equipe A",
            purposes = new[] { "LegalTeam" },
            members = new object[] { new { professionalId = team.Bruno, role = "Member" } },
        }, ct), ct, HttpStatusCode.Created);
        await WorkGroupTeam.AssertProblemAsync(admin.PostAsJsonAsync("/api/work-groups", new
        {
            name = "Equipe B",
            purposes = new[] { "LegalTeam" },
            members = new object[] { new { professionalId = team.Bruno, role = "Leader" } },
        }, ct), "legal-team-duplicate", ct);
    }

    /// <summary>A clock the test sets.</summary>
    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now.ToUniversalTime();
    }
}

/// <summary>A synthetic firm for Work Group tests: Tenant Admin, Professionals BF (bruno.lawyer), CF, DF and EF, a Matter and an Activity Type.</summary>
internal sealed record WorkGroupTeam(HttpClient Admin, HttpClient Lawyer, string Bruno, string Carla, string Davi, string Eva, string Matter, string ActivityType)
{
    public static async Task<WorkGroupTeam> CreateAsync(Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<Program> factory, string tenant, CancellationToken ct, bool coordinators = true)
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
                new { personId = person, initials, startedOn = "2024-01-02", login, period = new { officeId = await StaffReferences.OfficeAsync(admin), practiceGroupId = await StaffReferences.PracticeGroupAsync(admin), categoryId = category, partner = false, dailyHours = 8m } }, ct), ct, HttpStatusCode.Created))["id"]!;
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
        if (coordinators)
        {
            // Leading says whose time, the Profile what may be done (ADR-0036 §11): these firms' Leaders act with Coordenador.
            await GiveAsync(admin, BuiltInProfiles.Coordinator, ["bruno.lawyer", "carla.lider", "davi.lider", "eva.socia"], ct);
        }

        return new WorkGroupTeam(admin, lawyer, bruno, carla, davi, eva, matter, type);
    }

    /// <summary>Gives each sign-in exactly the built-in Profile <paramref name="key"/>.</summary>
    public static Task GiveAsync(HttpClient admin, string key, IEnumerable<string> logins, CancellationToken ct) => GiveAsync(admin, [key], logins, ct);

    /// <summary>Gives each sign-in exactly the built-in Profiles <paramref name="keys"/> (a User with several Profiles acts with one at a time).</summary>
    public static async Task GiveAsync(HttpClient admin, IReadOnlyList<string> keys, IEnumerable<string> logins, CancellationToken ct)
    {
        var profiles = (await admin.GetFromJsonAsync<JsonArray>("/api/access/profiles", ct))!;
        var ids = keys.Select(key => (string)profiles.First(p => (string?)p!["builtInKey"] == key)!["id"]!).ToArray();
        foreach (var login in logins)
        {
            // A known User's Profiles change only with the version read (ADR-0036 §6); an unknown one has none yet.
            int? version = await VersionAsync(admin, login, ct);
            await JsonAsync(await admin.PutAsJsonAsync($"/api/access/users/{login}/profiles", new { version, profileIds = ids }, ct), ct);
        }
    }

    /// <summary>The id of the built-in Profile <paramref name="key"/>.</summary>
    public static async Task<string> ProfileIdAsync(HttpClient admin, string key, CancellationToken ct) =>
        (string)(await admin.GetFromJsonAsync<JsonArray>("/api/access/profiles", ct))!.First(p => (string?)p!["builtInKey"] == key)!["id"]!;

    /// <summary>
    /// Changes the built-in Profile <paramref name="key"/>'s Permissions: adds <paramref name="add"/> and removes <paramref name="remove"/>,
    /// as a Tenant Admin does on the Profiles screen (e.g. a firm whose lawyers review Pre-bills adds <c>prebills.review-own</c> to Advogado).
    /// </summary>
    public static async Task ChangeAsync(HttpClient admin, string key, IEnumerable<string> add, IEnumerable<string>? remove, CancellationToken ct)
    {
        var profiles = (await admin.GetFromJsonAsync<JsonArray>("/api/access/profiles", ct))!;
        var profile = profiles.First(p => (string?)p!["builtInKey"] == key)!;
        var permissions = profile["permissions"]!.AsArray().Select(p => (string)p!).Union(add).Except(remove ?? []).ToArray();
        await JsonAsync(await admin.PutAsJsonAsync($"/api/access/profiles/{(string)profile["id"]!}", new
        {
            version = (int)profile["version"]!,
            name = (string)profile["name"]!,
            description = (string?)profile["description"],
            isDefault = (bool)profile["isDefault"]!,
            permissions,
        }, ct), ct);
    }

    /// <summary>The version of a known User's Profiles (null when the Tenant doesn't know them yet).</summary>
    public static async Task<int?> VersionAsync(HttpClient admin, string login, CancellationToken ct)
    {
        var users = (await admin.GetFromJsonAsync<JsonObject>($"/api/access/users?search={login}", ct))!["items"]!.AsArray();
        return users.FirstOrDefault(u => (string?)u!["login"] == login) is { } user ? (int)user["version"]! : null;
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
