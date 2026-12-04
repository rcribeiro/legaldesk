using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using LegalDesk.Platform.Identity.Contracts;
using LegalDesk.Platform.Identity.Infrastructure;
using LegalDesk.Platform.Tenancy;
using LegalDesk.Platform.Tenancy.Contracts;
using LegalDesk.TestSupport;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using Microsoft.Extensions.DependencyInjection;

namespace LegalDesk.Host.Api.Tests;

/// <summary>
/// Leading a Work Group is scope, the Profile is authority (ADR-0036 §11, ADR-0043 amendment 2026-12-01;
/// docs/specs/access-by-permission.md §3.2, §3.4, examples 4-7, 11, 12): approve, reject, edit the team's time and unlock the
/// team's periods are Permissions, and the built-in Coordenador and Gerente jurídico hold them. Synthetic data only.
/// </summary>
public sealed class TeamReviewPermissionsTests(DatabaseFixture database)
{
    [Fact]
    public async Task An_Advogado_who_leads_sees_the_team_but_approves_edits_and_unlocks_nothing_until_given_a_Profile_that_does()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = new ApiFactory(database);
        const string tenant = "team_perm";
        var team = await WorkGroupTeam.CreateAsync(factory, tenant, ct, coordinators: false);
        var admin = team.Admin;
        var bruno = team.Lawyer;
        var carla = factory.CreateClient().As("carla.lider", tenant, "user"); // Advogado (the default Profile)
        var group = await WorkGroupTeam.JsonAsync(await admin.PostAsJsonAsync("/api/work-groups", new
        {
            name = "Contencioso",
            purposes = new[] { "TimeEntries" },
            leadersOverMembers = new[] { "Record", "Change" },
            members = new object[] { new { professionalId = team.Carla, role = "Leader" }, new { professionalId = team.Bruno, role = "Member" } },
        }, ct), ct, HttpStatusCode.Created);

        // The group's screen names the Leaders who can't approve with any Profile they hold.
        Assert.Equal([team.Carla], group["leadersWhoCannotApprove"]!.AsArray().Select(x => (string)x!));
        // And the Profiles screen's banner, for Tenant Admins only: she can neither approve nor unlock (the group gives Change).
        Assert.Equal(HttpStatusCode.Forbidden, (await bruno.GetAsync("/api/work-groups/leaders-without-permissions", ct)).StatusCode);
        var banner = await WorkGroupTeam.JsonAsync(await admin.GetAsync("/api/work-groups/leaders-without-permissions", ct), ct);
        var carlaRow = banner["items"]!.AsArray().Single(r => (string)r!["professional"]!["id"]! == team.Carla)!;
        Assert.Equal((true, true, "carla.lider"), ((bool)carlaRow["cannotApprove"]!, (bool)carlaRow["cannotUnlock"]!, (string?)carlaRow["login"]));
        Assert.Equal(["Contencioso"], carlaRow["groups"]!.AsArray().Select(g => (string)g!));

        var day = DateOnly.FromDateTime(DateTime.UtcNow.AddHours(-3)).ToString("yyyy-MM-dd"); // today in Brasília (the Tenant's day), never a future one
        var entry = await WorkGroupTeam.JsonAsync(await bruno.PostAsJsonAsync("/api/time-entries", new
        {
            professionalId = team.Bruno,
            matterId = team.Matter,
            activityTypeId = team.ActivityType,
            workedOn = day,
            minutes = 60,
            narrative = "Pesquisa fictícia",
        }, ct), ct, HttpStatusCode.Created);
        Task<HttpResponseMessage> ActAsync(HttpClient who, string action, object? reasonIds = null) =>
            who.PostAsJsonAsync($"/api/time-entries/{(string)entry["id"]!}/approval", new { action, version = (int)entry["version"]!, reasonIds }, ct);
        var reason = (string)(await WorkGroupTeam.JsonAsync(await admin.PostAsJsonAsync("/api/rejection-reasons", new { name = "Descrição insuficiente" }, ct), ct, HttpStatusCode.Created))["id"]!;

        // Example 4: she sees Bruno's time (the group's See right) but can't approve, reject, correct or unlock it.
        Assert.Equal(HttpStatusCode.OK, (await carla.GetAsync($"/api/time-entries/{(string)entry["id"]!}", ct)).StatusCode);
        await AssertForbiddenAsync(ActAsync(carla, "Approve"), "approval-not-permitted", ct);
        await AssertForbiddenAsync(ActAsync(carla, "Reject", new[] { reason }), "approval-not-permitted", ct);
        var bulk = await WorkGroupTeam.JsonAsync(await carla.PostAsJsonAsync("/api/time-entries/approval",
            new { action = "Approve", items = new[] { new { id = (string)entry["id"]!, version = (int)entry["version"]! } } }, ct), ct);
        Assert.Equal("approval-not-permitted", (string)bulk["results"]![0]!["code"]!);
        var review = await WorkGroupTeam.JsonAsync(await carla.GetAsync($"/api/time-entries/review?from={day}&to={day}", ct), ct);
        Assert.Empty(review["items"]!.AsArray());
        // Example 11.
        await AssertForbiddenAsync(carla.PutAsJsonAsync($"/api/time-entries/{(string)entry["id"]!}", new
        {
            version = (int)entry["version"]!,
            professionalId = team.Bruno,
            matterId = team.Matter,
            activityTypeId = team.ActivityType,
            workedOn = day,
            minutes = 90,
            narrative = "Pesquisa fictícia",
        }, ct), "team-edit-not-permitted", ct);
        await AssertForbiddenAsync(carla.PostAsJsonAsync("/api/time-entries", new
        {
            professionalId = team.Bruno,
            matterId = team.Matter,
            activityTypeId = team.ActivityType,
            workedOn = day,
            minutes = 30,
            narrative = "Pesquisa fictícia",
        }, ct), "team-edit-not-permitted", ct);
        await AssertForbiddenAsync(carla.PostAsJsonAsync("/api/cutoff-unlocks",
            new { professionalId = team.Bruno, from = day, to = day, until = DateTime.Today.AddDays(3).ToString("yyyy-MM-dd") + "T18:00", reason = "Correção" }, ct),
            "unlock-not-permitted", ct);

        // A Faturista sees everyone's time and still doesn't approve (owner, 2026-12-01). Example 6.
        await WorkGroupTeam.GiveAsync(admin, BuiltInProfiles.BillingClerk, ["fabio.clerk"], ct);
        var fabio = factory.CreateClient().As("fabio.clerk", tenant, "user");
        await AssertForbiddenAsync(ActAsync(fabio, "Approve"), "approval-not-permitted", ct);

        // A Profile that only rejects: reject yes, approve no.
        var rejecter = await WorkGroupTeam.JsonAsync(await admin.PostAsJsonAsync("/api/access/profiles", new
        {
            name = "Só recusa",
            permissions = new[] { Permissions.TimeEntriesRecord, Permissions.TimeEntriesReject },
        }, ct), ct, HttpStatusCode.Created);
        await WorkGroupTeam.JsonAsync(await admin.PutAsJsonAsync("/api/access/users/carla.lider/profiles",
            new { version = await WorkGroupTeam.VersionAsync(admin, "carla.lider", ct), profileIds = new[] { (string)rejecter["id"]! } }, ct), ct);
        await AssertForbiddenAsync(ActAsync(carla, "Approve"), "approval-not-permitted", ct);

        // Example 5: with Coordenador she approves, edits and unlocks her team; the group no longer lists her.
        await WorkGroupTeam.GiveAsync(admin, BuiltInProfiles.Coordinator, ["carla.lider"], ct);
        var approved = await WorkGroupTeam.JsonAsync(await ActAsync(carla, "Approve"), ct);
        Assert.Equal("Approved", (string)approved["approval"]!["status"]!);
        var refreshed = await WorkGroupTeam.JsonAsync(await admin.GetAsync($"/api/work-groups/{(string)group["id"]!}", ct), ct);
        Assert.Empty(refreshed["leadersWhoCannotApprove"]!.AsArray());
        Assert.DoesNotContain((await WorkGroupTeam.JsonAsync(await admin.GetAsync("/api/work-groups/leaders-without-permissions", ct), ct))["items"]!.AsArray(),
            r => (string)r!["professional"]!["id"]! == team.Carla);
        await WorkGroupTeam.JsonAsync(await carla.PostAsJsonAsync("/api/time-entries", new
        {
            professionalId = team.Bruno,
            matterId = team.Matter,
            activityTypeId = team.ActivityType,
            workedOn = day,
            minutes = 30,
            narrative = "Pesquisa fictícia",
        }, ct), ct, HttpStatusCode.Created);

        // A Coordenador who doesn't lead Davi: not her team (403 or not visible).
        var davis = await WorkGroupTeam.JsonAsync(await factory.CreateClient().As("davi.lider", tenant, "user").PostAsJsonAsync("/api/time-entries", new
        {
            professionalId = team.Davi,
            matterId = team.Matter,
            activityTypeId = team.ActivityType,
            workedOn = day,
            minutes = 30,
            narrative = "Pesquisa fictícia",
        }, ct), ct, HttpStatusCode.Created);
        Assert.Equal(HttpStatusCode.NotFound,
            (await carla.PostAsJsonAsync($"/api/time-entries/{(string)davis["id"]!}/approval", new { action = "Approve", version = (int)davis["version"]! }, ct)).StatusCode);

        // Example 7: Gerente jurídico approves anyone's (approve-any), led or not.
        await WorkGroupTeam.GiveAsync(admin, BuiltInProfiles.PracticeGroupLeader, ["eva.socia"], ct);
        var eva = factory.CreateClient().As("eva.socia", tenant, "user");
        var byManager = await WorkGroupTeam.JsonAsync(await eva.PostAsJsonAsync($"/api/time-entries/{(string)davis["id"]!}/approval",
            new { action = "Approve", version = (int)davis["version"]! }, ct), ct);
        Assert.Equal("Approved", (string)byManager["approval"]!["status"]!);
    }

    [Fact]
    public async Task Unlocking_ones_own_days_is_a_Permission_not_the_Administrator_Profile()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = new ApiFactory(database);
        const string tenant = "team_ownunlock";
        var team = await WorkGroupTeam.CreateAsync(factory, tenant, ct, coordinators: false);
        var day = DateOnly.FromDateTime(DateTime.Today).AddDays(-1).ToString("yyyy-MM-dd");
        object Own() => new { professionalId = team.Carla, from = day, to = day, until = DateTime.Today.AddDays(3).ToString("yyyy-MM-dd") + "T18:00", reason = "Próprio" };

        var unlocker = await WorkGroupTeam.JsonAsync(await team.Admin.PostAsJsonAsync("/api/access/profiles", new
        {
            name = "Desbloqueio",
            permissions = new[] { Permissions.TimeEntriesRecord, Permissions.TimeEntriesUnlockPeriods },
        }, ct), ct, HttpStatusCode.Created);
        await WorkGroupTeam.JsonAsync(await team.Admin.PutAsJsonAsync("/api/access/users/carla.lider/profiles", new { profileIds = new[] { (string)unlocker["id"]! } }, ct), ct);
        var carla = factory.CreateClient().As("carla.lider", tenant, "user");
        await AssertForbiddenAsync(carla.PostAsJsonAsync("/api/cutoff-unlocks", Own(), ct), "unlock-own-days", ct);

        // Example 12: with unlock-own-periods alone the own-days rule no longer refuses (what remains are the Cut-off's own checks).
        var known = await WorkGroupTeam.JsonAsync(await team.Admin.GetAsync($"/api/access/profiles/{(string)unlocker["id"]!}", ct), ct);
        await WorkGroupTeam.JsonAsync(await team.Admin.PutAsJsonAsync($"/api/access/profiles/{(string)unlocker["id"]!}", new
        {
            version = (int)known["version"]!,
            name = "Desbloqueio",
            isDefault = false,
            // Only unlock-own-periods: one's own days need nothing else, no other unlock Permission nor Work Group (owner, 2026-12-01).
            permissions = new[] { Permissions.TimeEntriesRecord, Permissions.TimeEntriesUnlockOwnPeriods },
        }, ct), ct);
        var response = await carla.PostAsJsonAsync("/api/cutoff-unlocks", Own(), ct);
        Assert.NotEqual(HttpStatusCode.Forbidden, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync(ct);
        Assert.DoesNotContain("unlock-own-days", body, StringComparison.Ordinal);
        Assert.DoesNotContain("unlock-not-permitted", body, StringComparison.Ordinal);

        // And it still unlocks no one else's days.
        var forBruno = await carla.PostAsJsonAsync("/api/cutoff-unlocks", new { professionalId = team.Bruno, from = day, to = day, until = DateTime.Today.AddDays(3).ToString("yyyy-MM-dd") + "T18:00", reason = "Outro" }, ct);
        Assert.Equal(HttpStatusCode.Forbidden, forBruno.StatusCode);
        Assert.Contains("unlock-not-permitted", await forBruno.Content.ReadAsStringAsync(ct), StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_migration_seeds_Coordenador_and_Gerente_juridico_and_grants_team_review_to_built_ins_only_and_undoes_exactly_that()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = new ApiFactory(database);
        const string tenant = "team_seed";
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<LegalDesk.Platform.Tenancy.Application.TenantProvisioner>().ProvisionAsync(tenant, $"Synthetic Firm {tenant}", ct);
        }

        var admin = factory.CreateClient().As("ana.admin", tenant, "tenant-admin", "user");
        async Task<Dictionary<string, string[]>> BuiltInAsync() =>
            (await admin.GetFromJsonAsync<JsonArray>("/api/access/profiles", ct))!
                .Where(p => (string?)p!["builtInKey"] is not null && !(bool)p!["locked"]!)
                .ToDictionary(p => (string)p!["builtInKey"]!, p => p!["permissions"]!.AsArray().Select(x => (string)x!).Order(StringComparer.Ordinal).ToArray());
        var profiles = await BuiltInAsync();
        string[] Sorted(params string[] keys) => keys.Order(StringComparer.Ordinal).ToArray();
        // Both also review their Matters on Pre-bills, a later migration's grant (GrantPrebillsReviewOwn, owner decision 2026-12-04).
        Assert.Equal(Sorted(Permissions.TimeEntriesRecord, Permissions.TimeEntriesApprove, Permissions.TimeEntriesReject, Permissions.TimeEntriesEditTeam,
            Permissions.TimeEntriesUnlockTeamPeriods, Permissions.PrebillsReviewOwn), profiles[BuiltInProfiles.Coordinator]);
        Assert.Equal(Sorted(Permissions.TimeEntriesRecord, Permissions.TimeEntriesViewAll, Permissions.TimeEntriesApproveAny, Permissions.TimeEntriesApprove,
            Permissions.TimeEntriesReject, Permissions.TimeEntriesEditTeam, Permissions.TimeEntriesUnlockTeamPeriods, Permissions.TimeEntriesUnlockPeriods,
            Permissions.TimeEntriesManageReclassification, Permissions.PrebillsReviewOwn), profiles[BuiltInProfiles.PracticeGroupLeader]);
        Assert.Contains(Permissions.TimeEntriesApprove, profiles[BuiltInProfiles.Partner]);
        Assert.Contains(Permissions.TimeEntriesEditTeam, profiles[BuiltInProfiles.Secretary]);
        Assert.DoesNotContain(Permissions.TimeEntriesEditTeam, profiles[BuiltInProfiles.Lawyer]);
        string[] reviewKeys = [Permissions.TimeEntriesApprove, Permissions.TimeEntriesReject];
        foreach (var key in new[] { BuiltInProfiles.Lawyer, BuiltInProfiles.Paralegal, BuiltInProfiles.Trainee, BuiltInProfiles.Secretary, BuiltInProfiles.BillingClerk,
                     BuiltInProfiles.BillingAdmin, BuiltInProfiles.FinanceAdmin, BuiltInProfiles.ReadOnly })
        {
            Assert.Empty(profiles[key].Intersect(reviewKeys));
        }

        // Down, then Up twice: exactly the same, and the history stays append-only with system rows.
        async Task RunAsync(bool up)
        {
            await using var scope = factory.Services.CreateTenantScope(tenant);
            var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
            var builder = new MigrationBuilder(db.Database.ProviderName);
            var oracle = database.Provider == DatabaseProvider.Oracle;
            if (up)
            {
                LegalDesk.Platform.Identity.Infrastructure.Migrations.TeamReviewSeed.Up(builder, oracle);
            }
            else
            {
                LegalDesk.Platform.Identity.Infrastructure.Migrations.TeamReviewSeed.Down(builder, oracle);
            }

            foreach (var sql in builder.Operations.OfType<SqlOperation>())
            {
                await db.Database.ExecuteSqlRawAsync(sql.Sql, ct);
            }
        }

        await RunAsync(up: false);
        await RunAsync(up: false); // a second Down writes and removes nothing more
        var before = await BuiltInAsync();
        Assert.False(before.ContainsKey(BuiltInProfiles.Coordinator));
        Assert.DoesNotContain(Permissions.TimeEntriesApprove, before[BuiltInProfiles.Partner]);
        Assert.DoesNotContain(Permissions.TimeEntriesEditTeam, before[BuiltInProfiles.Secretary]);
        await RunAsync(up: true);
        await RunAsync(up: true);
        var again = await BuiltInAsync();
        Assert.Equal(profiles.Keys.Order(), again.Keys.Order());
        // The two Profiles this seed creates come back as it creates them: the later review-own grant is not its to restore.
        string[] created = [BuiltInProfiles.Coordinator, BuiltInProfiles.PracticeGroupLeader];
        Assert.All(profiles, kv => Assert.Equal(created.Contains(kv.Key) ? kv.Value.Where(p => p != Permissions.PrebillsReviewOwn).ToArray() : kv.Value, again[kv.Key]));
        var history = (await admin.GetFromJsonAsync<JsonObject>("/api/access/changes?pageSize=200", ct))!["items"]!.AsArray()
            .Where(h => (string)h!["changedBy"]! == "system" && ((string?)h["detail"] ?? "").Contains("(team-review-2026-12-01", StringComparison.Ordinal))
            .Select(h => ((string?)h!["profileName"], (string?)h["detail"])).ToList();
        Assert.Contains(("Sócio revisor", "+time-entries.approve +time-entries.reject +time-entries.edit-team +time-entries.unlock-team-periods (team-review-2026-12-01)"), history);
        Assert.Contains(("Sócio revisor", "-time-entries.approve -time-entries.reject -time-entries.edit-team -time-entries.unlock-team-periods (team-review-2026-12-01-undone)"), history);
        Assert.Single(history, h => h.Item1 == "Sócio revisor" && h.Item2!.EndsWith("-undone)", StringComparison.Ordinal));
    }

    private static async Task AssertForbiddenAsync(Task<HttpResponseMessage> call, string code, CancellationToken ct)
    {
        var response = await call;
        var body = await response.Content.ReadAsStringAsync(ct);
        Assert.True(response.StatusCode == HttpStatusCode.Forbidden, $"{response.StatusCode}: {body}");
        Assert.Contains($"\"{code}\"", body, StringComparison.Ordinal);
    }
}
