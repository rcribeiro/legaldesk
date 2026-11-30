using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Json.Nodes;
using LegalDesk.Modules.TimeExpense.Contracts;
using LegalDesk.Platform.Dashboard.Contracts;
using LegalDesk.Platform.Identity.Contracts;
using LegalDesk.Platform.Tenancy;
using LegalDesk.TestSupport;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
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
        // Groups made "today" (10/12/2026, Brasília) give rights from today on (ADR-0043 amendment).
        var clock = new FixedClock(new DateTimeOffset(2026, 12, 10, 10, 0, 0, TimeSpan.FromHours(-3)));
        await using var factory = new ApiFactory(database).WithWebHostBuilder(b => b.ConfigureTestServices(s => s.AddSingleton<TimeProvider>(clock)));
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
        object Entry(string professionalId, int minutes = 60, int? version = null, string day = "2026-12-10") =>
            new { version, professionalId, matterId = team.Matter, activityTypeId = team.ActivityType, workedOn = day, minutes, narrative = "Pesquisa fictícia" };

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
        Assert.Equal(3, (int)(await WorkGroupTeam.JsonAsync(await carla.GetAsync("/api/time-entries?from=2026-12-01&to=2026-12-31", ct), ct))["total"]!);
        // The export shows her the same rows (it reads on a context of its own, ADR-0048).
        var csv = await carla.ExportStringAsync("time-entries", "from=2026-12-01&to=2026-12-31&team=true", ct);
        Assert.Equal(4, csv.Split("\r\n", StringSplitOptions.RemoveEmptyEntries).Length); // header and three rows
        Assert.Equal(2, (int)(await WorkGroupTeam.JsonAsync(await carla.GetAsync($"/api/time-entries?from=2026-12-01&to=2026-12-31&professionalId={team.Bruno}", ct), ct))["total"]!);
        Assert.Equal(2, (int)(await WorkGroupTeam.JsonAsync(await bruno.GetAsync("/api/time-entries?from=2026-12-01&to=2026-12-31", ct), ct))["total"]!); // his own: Carla's for him, and his
        Assert.Equal(0, (int)(await WorkGroupTeam.JsonAsync(await bruno.GetAsync($"/api/time-entries?professionalId={team.Davi}", ct), ct))["total"]!);
        // Davi sees Carla's peers' entries too (leaders see each other), and "Minha equipe" narrows even the Administrator's view.
        Assert.Equal(3, (int)(await WorkGroupTeam.JsonAsync(await davi.GetAsync("/api/time-entries?from=2026-12-01&to=2026-12-31", ct), ct))["total"]!);
        Assert.Equal(0, (int)(await WorkGroupTeam.JsonAsync(await team.Admin.GetAsync("/api/time-entries?team=true", ct), ct))["total"]!); // the admin is no Professional

        // The time Datasets count exactly what the list shows the leader (ADR-0040 §1).
        await using (var scope = factory.Services.CreateTenantScope(tenant))
        {
            var access = await scope.ServiceProvider.GetRequiredService<IAccess>().OfAsync(
                new ClaimsPrincipal(new ClaimsIdentity([new Claim(LegalDeskClaims.UserName, "carla.lider"), new Claim(LegalDeskClaims.Tenant, tenant)], "test", LegalDeskClaims.UserName, LegalDeskClaims.Roles)), ct);
            var datasets = scope.ServiceProvider.GetServices<IDataset>().ToDictionary(d => d.Key);
            var period = new DateRange(new(2026, 12, 1), new(2026, 12, 31));
            var entries = await datasets["time-entries"].QueryAsync(new DatasetQuery([], [DatasetMeasure.Count], Period: period), access, ct);
            Assert.Equal(3, (int)entries.Rows.Sum(r => r.Measures[0]));
            var days = await datasets["professional-days"].QueryAsync(new DatasetQuery([], [DatasetMeasure.Sum("recordedMinutes")], Period: period), access, ct);
            Assert.Equal(180, (int)days.Rows.Sum(r => r.Measures[0]));

            // The directory reads a leader's groups once per request (scope), however many entries ask.
            var directory = scope.ServiceProvider.GetRequiredService<IWorkGroupDirectory>();
            var first = await directory.ManagedAsync("carla.lider", WorkGroupPurpose.TimeEntries, null, ct);
            Assert.Equal(first.Keys.Order(), (await directory.ManagedAsync("carla.lider", WorkGroupPurpose.TimeEntries, null, ct)).Keys.Order());
            Assert.Empty(await directory.ManagedAsync("carla.lider", WorkGroupPurpose.TimeEntries, new DateOnly(2026, 12, 9), ct)); // before she led
            Assert.False(first[Guid.Parse(team.Davi)].LeadsAsMember);
            Assert.True(first[Guid.Parse(team.Bruno)].LeadsAsMember);
        }

        // Cut-off Unlocks: a leader unlocks a member's days, not a fellow leader's.
        var unlockable = await carla.PostAsJsonAsync("/api/cutoff-unlocks", new { professionalId = team.Davi, from = "2026-12-10", to = "2026-12-10", until = "2099-01-01T18:00", reason = "Correção" }, ct);
        Assert.Equal(HttpStatusCode.Forbidden, unlockable.StatusCode);
        Assert.Contains("not-your-team", await unlockable.Content.ReadAsStringAsync(ct), StringComparison.Ordinal);
        // Her member's days pass the team check; these are not closed (no Cut-off here), which is the next check.
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await carla.PostAsJsonAsync("/api/cutoff-unlocks", new { professionalId = team.Bruno, from = "2026-12-10", to = "2026-12-10", until = "2099-01-01T18:00", reason = "Correção" }, ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await bruno.PostAsJsonAsync("/api/cutoff-unlocks", new { professionalId = team.Carla, from = "2026-12-10", to = "2026-12-10", until = "2099-01-01T18:00", reason = "Correção" }, ct)).StatusCode);
        Assert.Empty((await bruno.GetFromJsonAsync<JsonArray>("/api/cutoff-unlocks", ct))!);
        // No mutual unlocking: once Bruno also leads Carla elsewhere, she can't reopen his days.
        var mutual = await WorkGroupTeam.JsonAsync(await team.Admin.PostAsJsonAsync("/api/work-groups", new
        {
            name = "Revisão cruzada",
            purposes = new[] { "TimeEntries" },
            leadersOverMembers = new[] { "Change" },
            members = new object[] { new { professionalId = team.Bruno, role = "Leader" }, new { professionalId = team.Carla, role = "Member" } },
        }, ct), ct, HttpStatusCode.Created);
        Assert.Equal(HttpStatusCode.Forbidden, (await carla.PostAsJsonAsync("/api/cutoff-unlocks", new { professionalId = team.Bruno, from = "2026-12-10", to = "2026-12-10", until = "2099-01-01T18:00", reason = "Correção" }, ct)).StatusCode);
        await WorkGroupTeam.JsonAsync(await team.Admin.PutAsJsonAsync($"/api/work-groups/{(string)mutual["id"]!}/members", new { version = (int)mutual["version"]!, members = Array.Empty<object>() }, ct), ct);
        // Leading side by side is not leading her: in a group where both only lead and leaders don't see each other, Bruno has
        // no rights over Carla, so she may still reopen his days (the team check passes; the days aren't closed: 422).
        await WorkGroupTeam.JsonAsync(await team.Admin.PostAsJsonAsync("/api/work-groups", new
        {
            name = "Pares",
            purposes = new[] { "TimeEntries" },
            leadersOverMembers = new[] { "Change" },
            members = new object[] { new { professionalId = team.Bruno, role = "Leader" }, new { professionalId = team.Carla, role = "Leader" } },
        }, ct), ct, HttpStatusCode.Created);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await carla.PostAsJsonAsync("/api/cutoff-unlocks", new { professionalId = team.Bruno, from = "2026-12-10", to = "2026-12-10", until = "2099-01-01T18:00", reason = "Correção" }, ct)).StatusCode);

        // The day counts: Bruno's own entry of yesterday, before Carla led him, is not hers to see or change.
        var yesterday = await WorkGroupTeam.JsonAsync(await bruno.PostAsJsonAsync("/api/time-entries", Entry(team.Bruno, 15, day: "2026-12-09"), ct), ct, HttpStatusCode.Created);
        Assert.Equal(HttpStatusCode.NotFound, (await carla.GetAsync($"/api/time-entries/{(string)yesterday["id"]!}", ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await carla.PostAsJsonAsync("/api/time-entries", Entry(team.Bruno, 15, day: "2026-12-09"), ct)).StatusCode);
        Assert.Equal(3, (int)(await WorkGroupTeam.JsonAsync(await carla.GetAsync("/api/time-entries?from=2026-12-01&to=2026-12-31", ct), ct))["total"]!);

        // An inactive leader leads no one.
        await WorkGroupTeam.JsonAsync(await team.Admin.PostAsJsonAsync($"/api/professionals/{team.Davi}/deactivate", new { reason = "Saiu", on = "2026-12-10" }, ct), ct);
        Assert.Equal(1, (int)(await WorkGroupTeam.JsonAsync(await davi.GetAsync("/api/time-entries?from=2026-12-01&to=2026-12-31", ct), ct))["total"]!); // his own only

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
        Assert.Equal(0, (int)(await WorkGroupTeam.JsonAsync(await carla.GetAsync("/api/time-entries?from=2026-12-01&to=2026-12-31", ct), ct))["total"]!); // she has no time of her own
    }

    [Fact]
    public async Task Id_lists_longer_than_Oracle_allows_are_split()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = new ApiFactory(database);
        await using (var provision = factory.Services.CreateAsyncScope())
        {
            await provision.ServiceProvider.GetRequiredService<LegalDesk.Platform.Tenancy.Application.TenantProvisioner>().ProvisionAsync("wg_in", "Synthetic Firm wg_in", ct);
        }

        await using var scope = factory.Services.CreateTenantScope("wg_in");
        var db = scope.ServiceProvider.GetRequiredService<LegalDesk.Modules.TimeExpense.Infrastructure.TimeExpenseDbContext>();
        var ids = Enumerable.Range(0, 1500).Select(_ => Guid.NewGuid()).ToList();
        Assert.Equal(0, await LegalDesk.Modules.TimeExpense.Application.QueryableIn.WhereIn(db.CutoffUnlocks.AsNoTracking(), u => u.ProfessionalId, ids).CountAsync(ct));
        Assert.Equal(0, await LegalDesk.Modules.TimeExpense.Application.QueryableIn.WhereIn(db.Professionals.AsNoTracking(), p => p.Id, ids).CountAsync(ct));
    }

    [Fact]
    public async Task A_removed_member_stays_with_the_old_leader_for_earlier_days_and_a_role_change_counts_from_its_day()
    {
        var ct = TestContext.Current.CancellationToken;
        var clock = new FixedClock(new DateTimeOffset(2026, 12, 10, 10, 0, 0, TimeSpan.FromHours(-3)));
        await using var factory = new ApiFactory(database).WithWebHostBuilder(b => b.ConfigureTestServices(s => s.AddSingleton<TimeProvider>(clock)));
        const string tenant = "wg_periods";
        var team = await WorkGroupTeam.CreateAsync(factory, tenant, ct);
        var carla = factory.CreateClient().As("carla.lider", tenant, "user");
        object Entry(string day, int? version = null, int minutes = 60) =>
            new { version, professionalId = team.Bruno, matterId = team.Matter, activityTypeId = team.ActivityType, workedOn = day, minutes, narrative = "Pesquisa fictícia" };
        var group = await WorkGroupTeam.JsonAsync(await team.Admin.PostAsJsonAsync("/api/work-groups", new
        {
            name = "Contencioso",
            purposes = new[] { "TimeEntries" },
            leadersOverMembers = new[] { "Record", "Change" },
            members = new object[] { new { professionalId = team.Carla, role = "Leader" }, new { professionalId = team.Bruno, role = "Member" } },
        }, ct), ct, HttpStatusCode.Created);
        var early = await WorkGroupTeam.JsonAsync(await carla.PostAsJsonAsync("/api/time-entries", Entry("2026-12-10"), ct), ct, HttpStatusCode.Created);

        // Two days later Bruno becomes a Leader of the group (leaders don't see each other here): a new membership from that day.
        clock.Now = new DateTimeOffset(2026, 12, 12, 10, 0, 0, TimeSpan.FromHours(-3));
        group = await WorkGroupTeam.JsonAsync(await team.Admin.PutAsJsonAsync($"/api/work-groups/{(string)group["id"]!}/members", new
        {
            version = (int)group["version"]!,
            members = new object[] { new { professionalId = team.Carla, role = "Leader" }, new { professionalId = team.Bruno, role = "Leader" } },
        }, ct), ct);
        Assert.Equal(HttpStatusCode.Forbidden, (await carla.PostAsJsonAsync("/api/time-entries", Entry("2026-12-12"), ct)).StatusCode);
        // His days as a Member stay hers: she still sees and changes the entry of 10/12.
        var changed = await WorkGroupTeam.JsonAsync(await carla.PutAsJsonAsync($"/api/time-entries/{(string)early["id"]!}", Entry("2026-12-10", (int)early["version"]!, 90), ct), ct);
        Assert.Equal(90, (int)changed["minutes"]!);

        // Then he leaves the group: the day he leaves is no longer covered, the earlier ones still are.
        clock.Now = new DateTimeOffset(2026, 12, 14, 10, 0, 0, TimeSpan.FromHours(-3));
        await WorkGroupTeam.JsonAsync(await team.Admin.PutAsJsonAsync($"/api/work-groups/{(string)group["id"]!}/members", new
        {
            version = (int)group["version"]!,
            members = new object[] { new { professionalId = team.Carla, role = "Leader" } },
        }, ct), ct);
        await WorkGroupTeam.JsonAsync(await team.Lawyer.PostAsJsonAsync("/api/time-entries", Entry("2026-12-14", minutes: 30), ct), ct, HttpStatusCode.Created);
        var list = await WorkGroupTeam.JsonAsync(await carla.GetAsync("/api/time-entries?from=2026-12-01&to=2026-12-31&team=true", ct), ct);
        Assert.Equal(["2026-12-10"], list["items"]!.AsArray().Select(e => (string)e!["workedOn"]!));
        Assert.Equal(HttpStatusCode.OK, (await carla.GetAsync($"/api/time-entries/{(string)early["id"]!}", ct)).StatusCode);

        // The picker still lists him for those days, with the period that allows it.
        var managed = await WorkGroupTeam.JsonAsync(await carla.GetAsync($"/api/professionals/managed?right=Change&ids={team.Bruno}", ct), ct);
        var period = managed["items"]![0]!["periods"]![0]!;
        Assert.Equal(("2026-12-10", "2026-12-12"), ((string)period["from"]!, (string)period["to"]!));

        // The filter is plain ranges on the index (professional_id, worked_on): no subquery over the groups.
        await using var scope = factory.Services.CreateTenantScope(tenant);
        var db = scope.ServiceProvider.GetRequiredService<LegalDesk.Modules.TimeExpense.Infrastructure.TimeExpenseDbContext>();
        var directory = scope.ServiceProvider.GetRequiredService<LegalDesk.Modules.TimeExpense.Application.WorkGroupDirectory>();
        var visible = await LegalDesk.Modules.TimeExpense.Application.TimeEntryScope.VisibleAsync(db, directory, "carla.lider", ct);
        static string Where(string sql) => sql[sql.LastIndexOf("WHERE", StringComparison.OrdinalIgnoreCase)..];
        var sql = Where(db.TimeEntries.Where(visible!).ToQueryString());
        Assert.DoesNotContain("work_group", sql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("worked_on", sql, StringComparison.OrdinalIgnoreCase);
        var nobody = await LegalDesk.Modules.TimeExpense.Application.TimeEntryScope.VisibleAsync(db, directory, "bruno.lawyer", ct);
        Assert.DoesNotContain("worked_on", Where(db.TimeEntries.Where(nobody!).ToQueryString()), StringComparison.OrdinalIgnoreCase); // own time only
    }

    [Fact]
    public async Task Past_the_range_cap_the_filter_stays_exact_and_a_day_between_memberships_stays_hidden()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = new ApiFactory(database);
        const string tenant = "wg_cap";
        var team = await WorkGroupTeam.CreateAsync(factory, tenant, ct);
        var carla = factory.CreateClient().As("carla.lider", tenant, "user");
        var group = await WorkGroupTeam.JsonAsync(await team.Admin.PostAsJsonAsync("/api/work-groups", new
        {
            name = "Muitos períodos",
            purposes = new[] { "TimeEntries" },
            leadersOverMembers = new[] { "Record", "Change" },
            members = new object[] { new { professionalId = team.Carla, role = "Leader" } },
        }, ct), ct, HttpStatusCode.Created);
        await using (var scope = factory.Services.CreateTenantScope(tenant))
        {
            // Carla leads Bruno on every other day, more ranges than the cap; she led throughout.
            var db = scope.ServiceProvider.GetRequiredService<LegalDesk.Modules.TimeExpense.Infrastructure.TimeExpenseDbContext>();
            var tracked = await db.WorkGroups.SingleAsync(g => g.Id == Guid.Parse((string)group["id"]!), ct);
            tracked.Memberships.Single().SetJoinedOn(new DateOnly(2024, 1, 2));
            var first = new DateOnly(2024, 2, 1);
            for (var k = 0; k <= LegalDesk.Modules.TimeExpense.Application.TimeEntryScope.MaxRanges; k++)
            {
                tracked.AddEndedMembership(Guid.Parse(team.Bruno), LegalDesk.Modules.TimeExpense.Contracts.WorkGroupRole.Member, first.AddDays(2 * k), first.AddDays((2 * k) + 1), DateTimeOffset.UtcNow);
            }

            await db.SaveChangesAsync(ct);
        }

        object Entry(string day) => new { professionalId = team.Bruno, matterId = team.Matter, activityTypeId = team.ActivityType, workedOn = day, minutes = 30, narrative = "Pesquisa fictícia" };
        await WorkGroupTeam.JsonAsync(await team.Admin.PostAsJsonAsync("/api/time-entries", Entry("2024-02-01"), ct), ct, HttpStatusCode.Created); // a covered day
        await WorkGroupTeam.JsonAsync(await team.Admin.PostAsJsonAsync("/api/time-entries", Entry("2024-02-02"), ct), ct, HttpStatusCode.Created); // a gap

        var list = await WorkGroupTeam.JsonAsync(await carla.GetAsync("/api/time-entries?from=2024-01-01&to=2024-03-31", ct), ct);
        Assert.Equal(["2024-02-01"], list["items"]!.AsArray().Select(e => (string)e!["workedOn"]!));

        await using var check = factory.Services.CreateTenantScope(tenant);
        var context = check.ServiceProvider.GetRequiredService<LegalDesk.Modules.TimeExpense.Infrastructure.TimeExpenseDbContext>();
        var directory = check.ServiceProvider.GetRequiredService<LegalDesk.Modules.TimeExpense.Application.WorkGroupDirectory>();
        var visible = await LegalDesk.Modules.TimeExpense.Application.TimeEntryScope.VisibleAsync(context, directory, "carla.lider", ct);
        Assert.Contains("work_group", context.TimeEntries.Where(visible!).ToQueryString(), StringComparison.OrdinalIgnoreCase); // the exact subquery
    }

    /// <summary>A clock the test moves.</summary>
    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = now;

        public override DateTimeOffset GetUtcNow() => Now.ToUniversalTime();
    }
}
