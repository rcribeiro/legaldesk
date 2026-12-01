using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using LegalDesk.Modules.TimeExpense.Domain;
using LegalDesk.Modules.TimeExpense.Infrastructure;
using LegalDesk.Platform.Tenancy;
using LegalDesk.TestSupport;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace LegalDesk.Host.Api.Tests;

/// <summary>
/// Time Approval (docs/specs/timesheet-policies.md, "Time Approval", Acceptance Examples 11-13 and 15; work-groups.md example 7;
/// ADR-0042 §5): who approves, what approval freezes, the Grace Window, resubmission, bulk actions, the review list and the
/// Rejection Reasons. Synthetic data only.
/// </summary>
public sealed class TimeApprovalApiTests(DatabaseFixture database)
{
    [Fact]
    public async Task Leaders_approve_and_reject_their_members_time_which_freezes_or_returns_it_within_the_grace_window()
    {
        var ct = TestContext.Current.CancellationToken;
        var clock = new FixedClock(new DateTimeOffset(2026, 11, 2, 10, 0, 0, TimeSpan.FromHours(-3)));
        await using var factory = new ApiFactory(database).WithWebHostBuilder(b => b.ConfigureTestServices(s => s.AddSingleton<TimeProvider>(clock)));
        const string tenant = "approval";
        var team = await WorkGroupTeam.CreateAsync(factory, tenant, ct);
        var admin = team.Admin;
        var bruno = team.Lawyer;
        var carla = factory.CreateClient().As("carla.lider", tenant, "user");
        var davi = factory.CreateClient().As("davi.lider", tenant, "user");
        object Entry(string professionalId, string day, int minutes = 60, int? version = null, string? response = null) =>
            new { version, professionalId, matterId = team.Matter, activityTypeId = team.ActivityType, workedOn = day, minutes, narrative = "Pesquisa fictícia", response };
        async Task<JsonObject> CreateAsync(HttpClient who, string professionalId, string day) =>
            await WorkGroupTeam.JsonAsync(await who.PostAsJsonAsync("/api/time-entries", Entry(professionalId, day), ct), ct, HttpStatusCode.Created);
        Task<HttpResponseMessage> ActAsync(HttpClient who, JsonObject entry, string action, object? reasonIds = null, string? note = null) =>
            who.PostAsJsonAsync($"/api/time-entries/{(string)entry["id"]!}/approval", new { action, version = (int)entry["version"]!, reasonIds, note }, ct);

        // Bruno's day before the group existed: no Leader ever led him on it.
        var early = await CreateAsync(bruno, team.Bruno, "2026-10-30");

        // "Contencioso" (time entries) from 02/11: Carla and Davi lead, Bruno is a Member; the leaders have no rights over members
        // beyond seeing: approving is not recording.
        await WorkGroupTeam.JsonAsync(await admin.PostAsJsonAsync("/api/work-groups", new
        {
            name = "Contencioso",
            purposes = new[] { "TimeEntries" },
            leadersOverMembers = Array.Empty<string>(),
            leadersSeeLeaders = true,
            members = new object[]
            {
                new { professionalId = team.Carla, role = "Leader" }, new { professionalId = team.Davi, role = "Leader" },
                new { professionalId = team.Bruno, role = "Member" },
            },
        }, ct), ct, HttpStatusCode.Created);

        // Rejection Reasons: a Tenant Admin list; a User reads it but can't change it.
        var reason = await WorkGroupTeam.JsonAsync(await admin.PostAsJsonAsync("/api/rejection-reasons", new { name = "Descrição insuficiente" }, ct), ct, HttpStatusCode.Created);
        var retired = await WorkGroupTeam.JsonAsync(await admin.PostAsJsonAsync("/api/rejection-reasons", new { name = "Caso errado", active = false }, ct), ct, HttpStatusCode.Created);
        await WorkGroupTeam.AssertProblemAsync(admin.PostAsJsonAsync("/api/rejection-reasons", new { name = "descricao INSUFICIENTE" }, ct), "duplicate-name", ct);
        Assert.Equal(HttpStatusCode.Forbidden, (await bruno.PostAsJsonAsync("/api/rejection-reasons", new { name = "Outro" }, ct)).StatusCode);
        Assert.Equal(["Descrição insuficiente"], (await bruno.GetFromJsonAsync<JsonArray>("/api/rejection-reasons?active=true", ct))!.Select(r => (string)r!["name"]!));

        clock.Now = new DateTimeOffset(2026, 11, 20, 10, 0, 0, TimeSpan.FromHours(-3));
        var first = await CreateAsync(bruno, team.Bruno, "2026-11-10");
        var second = await CreateAsync(bruno, team.Bruno, "2026-11-10");
        var third = await CreateAsync(bruno, team.Bruno, "2026-11-12");
        var fourth = await CreateAsync(bruno, team.Bruno, "2026-11-13");
        var carlas = await CreateAsync(carla, team.Carla, "2026-11-10");
        var davis = await CreateAsync(davi, team.Davi, "2026-11-11");
        Assert.Equal("Pending", (string)first["approval"]!["status"]!);

        // 13. Nobody approves their own time without approve-any; fellow Leaders and Members approve nothing; a day before
        // Carla led Bruno is not hers to see.
        var own = await ActAsync(carla, carlas, "Approve");
        Assert.Equal(HttpStatusCode.Forbidden, own.StatusCode);
        Assert.Contains("cannot-approve-own", await own.Content.ReadAsStringAsync(ct), StringComparison.Ordinal);
        var peer = await ActAsync(carla, davis, "Approve");
        Assert.Equal(HttpStatusCode.Forbidden, peer.StatusCode);
        Assert.Contains("not-your-team", await peer.Content.ReadAsStringAsync(ct), StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.NotFound, (await ActAsync(bruno, carlas, "Approve")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await ActAsync(carla, early, "Approve")).StatusCode);

        // 12. Approval freezes the entry for the worker; the reviewer's undo gives it back.
        var approved = await WorkGroupTeam.JsonAsync(await ActAsync(carla, first, "Approve"), ct);
        Assert.Equal(("Approved", "carla.lider"), ((string)approved["approval"]!["status"]!, (string)approved["approval"]!["approvedBy"]!));
        await WorkGroupTeam.AssertProblemAsync(bruno.PutAsJsonAsync($"/api/time-entries/{(string)first["id"]!}", Entry(team.Bruno, "2026-11-10", 90, (int)approved["version"]!), ct), "entry-approved", ct);
        await WorkGroupTeam.AssertProblemAsync(bruno.DeleteAsync($"/api/time-entries/{(string)first["id"]!}?version={(int)approved["version"]!}", ct), "entry-approved", ct);
        await WorkGroupTeam.AssertProblemAsync(ActAsync(carla, approved, "Approve"), "invalid-approval-status", ct);
        Assert.Equal(HttpStatusCode.Conflict, (await ActAsync(carla, first, "Undo")).StatusCode); // the version read before approving
        clock.Now = clock.Now.AddMinutes(1);
        var undone = await WorkGroupTeam.JsonAsync(await ActAsync(davi, approved, "Undo"), ct);
        Assert.Equal("Pending", (string)undone["approval"]!["status"]!);
        first = await WorkGroupTeam.JsonAsync(await bruno.PutAsJsonAsync($"/api/time-entries/{(string)first["id"]!}", Entry(team.Bruno, "2026-11-10", 70, (int)undone["version"]!), ct), ct);

        // Rejecting needs active reasons from the list.
        await WorkGroupTeam.AssertProblemAsync(ActAsync(carla, first, "Reject"), "reasons-required", ct);
        await WorkGroupTeam.AssertProblemAsync(ActAsync(carla, first, "Reject", new[] { (string)retired["id"]! }), "unknown-reason", ct);
        await WorkGroupTeam.AssertProblemAsync(ActAsync(carla, first, "Reject", new[] { Guid.NewGuid().ToString() }), "unknown-reason", ct);

        // A monthly Cut-off without tolerance and the default Grace Window of 2 business days: November closes on 01/12.
        var settings = await WorkGroupTeam.JsonAsync(await admin.GetAsync("/api/configuration/settings", ct), ct);
        await WorkGroupTeam.JsonAsync(await admin.PutAsJsonAsync("/api/configuration/settings", new { basedOn = (int)settings["version"]!, values = new Dictionary<string, object?> { ["timeExpense.cutoff.monthly"] = true } }, ct), ct);
        clock.Now = new DateTimeOffset(2026, 12, 3, 10, 0, 0, TimeSpan.FromHours(-3)); // Thursday

        // 15. Approval isn't Cut-off checked.
        third = await WorkGroupTeam.JsonAsync(await ActAsync(carla, third, "Approve"), ct);

        // A reviewer who approves anyone's and records for others (no closed-period exemption) rejects Bruno's 13/11 entry.
        var reviewerProfile = await WorkGroupTeam.JsonAsync(await admin.PostAsJsonAsync("/api/access/profiles", new
        {
            name = "Revisor de teste",
            permissions = new[] { "time-entries.record", "time-entries.record-for-others", "time-entries.approve-any" },
        }, ct), ct, HttpStatusCode.Created);
        await WorkGroupTeam.JsonAsync(await admin.PutAsJsonAsync("/api/access/users/rita.revisora/profiles", new { profileIds = new[] { (string)reviewerProfile["id"]! } }, ct), ct);
        var rita = factory.CreateClient().As("rita.revisora", tenant, "user");
        fourth = await WorkGroupTeam.JsonAsync(await ActAsync(rita, fourth, "Reject", new[] { (string)reason["id"]! }), ct);

        // 11. Carla rejects two of Bruno's November entries at once; Bruno is told, by the bell (and e-mail).
        var bulk = await WorkGroupTeam.JsonAsync(await carla.PostAsJsonAsync("/api/time-entries/approval", new
        {
            action = "Reject",
            reasonIds = new[] { (string)reason["id"]! },
            note = "Detalhe a pesquisa",
            items = new[] { new { id = (string)first["id"]!, version = (int)first["version"]! }, new { id = (string)second["id"]!, version = (int)second["version"]! } },
        }, ct), ct);
        Assert.Equal(2, (int)bulk["done"]!);
        var bell = await WorkGroupTeam.JsonAsync(await bruno.GetAsync("/api/notifications", ct), ct);
        var notice = bell["items"]!.AsArray().Single(n => (string)n!["kind"]! == "time-entries.rejected" && (string)n!["values"]!["count"]! == "2")!; // Rita's rejection is the other
        Assert.Equal(("2", "2026-12-07"), ((string)notice["values"]!["count"]!, (string)notice["values"]!["fixBy"]!));
        var rejected = await WorkGroupTeam.JsonAsync(await bruno.GetAsync($"/api/time-entries/{(string)first["id"]!}", ct), ct);
        Assert.Equal(("Rejected", "Descrição insuficiente", "Detalhe a pesquisa"),
            ((string)rejected["approval"]!["status"]!, (string)rejected["approval"]!["reasons"]![0]!["name"]!, (string)rejected["approval"]!["note"]!));
        Assert.Equal(new DateTimeOffset(2026, 12, 8, 0, 0, 0, TimeSpan.FromHours(-3)), (DateTimeOffset)rejected["approval"]!["graceUntil"]!);
        Assert.Equal(1, (int)(await WorkGroupTeam.JsonAsync(await bruno.GetAsync("/api/time-entries?f=approvalStatus:in:Rejected&f=minutes:eq:70", ct), ct))["total"]!);

        // Within the window (Monday 07/12) Bruno fixes the first: accepted although November is closed, and resubmitted.
        clock.Now = new DateTimeOffset(2026, 12, 7, 17, 0, 0, TimeSpan.FromHours(-3));
        var fixedEntry = await WorkGroupTeam.JsonAsync(await bruno.PutAsJsonAsync($"/api/time-entries/{(string)first["id"]!}",
            Entry(team.Bruno, "2026-11-10", 70, (int)rejected["version"]!, "Detalhei a pesquisa"), ct), ct);
        Assert.Equal(("Pending", "Detalhei a pesquisa"), ((string)fixedEntry["approval"]!["status"]!, (string)fixedEntry["approval"]!["response"]!));
        Assert.NotNull(fixedEntry["approval"]!["resubmittedAt"]);
        // The window opens only the entry's own day.
        var second1 = await WorkGroupTeam.JsonAsync(await bruno.GetAsync($"/api/time-entries/{(string)second["id"]!}", ct), ct);
        await WorkGroupTeam.AssertProblemAsync(bruno.PutAsJsonAsync($"/api/time-entries/{(string)second["id"]!}", Entry(team.Bruno, "2026-11-11", 60, (int)second1["version"]!), ct), "period-closed", ct);
        // Nor out of the closed period: to an open day, or to another Professional (by a secretary who records for others).
        await WorkGroupTeam.AssertProblemAsync(bruno.PutAsJsonAsync($"/api/time-entries/{(string)second["id"]!}", Entry(team.Bruno, "2026-12-07", 60, (int)second1["version"]!), ct), "period-closed", ct);
        // A secretary who records for others and sees everyone's time (record-for-others alone shows only what she recorded, ADR-0036 §11).
        var secretary = (string)(await WorkGroupTeam.JsonAsync(await admin.PostAsJsonAsync("/api/access/profiles", new
        {
            name = "Secretaria geral",
            permissions = new[] { "time-entries.record", "time-entries.record-for-others", "time-entries.view-all" },
        }, ct), ct, HttpStatusCode.Created))["id"]!;
        await WorkGroupTeam.JsonAsync(await admin.PutAsJsonAsync("/api/access/users/sara.secretaria/profiles", new { profileIds = new[] { secretary } }, ct), ct);
        var sara = factory.CreateClient().As("sara.secretaria", tenant, "user");
        await WorkGroupTeam.AssertProblemAsync(sara.PutAsJsonAsync($"/api/time-entries/{(string)second["id"]!}", Entry(team.Carla, "2026-11-10", 60, (int)second1["version"]!), ct), "period-closed", ct);

        // The Grace Window is not the reviewer's who rejected it (ADR-0042 amendment); the secretary, recording for Bruno, may.
        await WorkGroupTeam.AssertProblemAsync(rita.PutAsJsonAsync($"/api/time-entries/{(string)fourth["id"]!}", Entry(team.Bruno, "2026-11-13", 30, (int)fourth["version"]!), ct), "grace-not-for-reviewer", ct);
        await WorkGroupTeam.AssertProblemAsync(rita.DeleteAsync($"/api/time-entries/{(string)fourth["id"]!}?version={(int)fourth["version"]!}", ct), "grace-not-for-reviewer", ct);
        fourth = await WorkGroupTeam.JsonAsync(await sara.PutAsJsonAsync($"/api/time-entries/{(string)fourth["id"]!}", Entry(team.Bruno, "2026-11-13", 30, (int)fourth["version"]!), ct), ct);
        Assert.Equal(("Pending", 30), ((string)fourth["approval"]!["status"]!, (int)fourth["minutes"]!));

        // After it (Tuesday 08/12) the Cut-off applies again.
        clock.Now = new DateTimeOffset(2026, 12, 8, 9, 0, 0, TimeSpan.FromHours(-3));
        await WorkGroupTeam.AssertProblemAsync(bruno.PutAsJsonAsync($"/api/time-entries/{(string)second["id"]!}", Entry(team.Bruno, "2026-11-10", 90, (int)second1["version"]!), ct), "period-closed", ct);

        // "Com resposta": only the Pending entries resubmitted with a response (the first; the fourth came back without one),
        // counted whatever the tab, and the filter narrows the tabs' counts too.
        var answered = await WorkGroupTeam.JsonAsync(await carla.GetAsync("/api/time-entries/review?status=Pending&from=2026-11-01&to=2026-11-30&withResponse=true", ct), ct);
        Assert.Equal([(string)first["id"]!], answered["items"]!.AsArray().Select(i => (string)i!["id"]!));
        Assert.Equal((1, 0, 0, 1),
            ((int)answered["counts"]!["pending"]!, (int)answered["counts"]!["rejected"]!, (int)answered["counts"]!["approved"]!, (int)answered["counts"]!["withResponse"]!));
        Assert.Empty((await WorkGroupTeam.JsonAsync(await carla.GetAsync("/api/time-entries/review?status=Approved&from=2026-10-01&to=2026-11-30&withResponse=true", ct), ct))["items"]!.AsArray());
        var all = await WorkGroupTeam.JsonAsync(await carla.GetAsync("/api/time-entries/review?status=Rejected&from=2026-11-01&to=2026-11-30", ct), ct);
        Assert.Equal(1, (int)all["counts"]!["withResponse"]!);
        Assert.True((int)all["counts"]!["pending"]! > 1);

        await using (var scope = factory.Services.CreateTenantScope(tenant))
        {
            var db = scope.ServiceProvider.GetRequiredService<TimeExpenseDbContext>();
            var use = Assert.Single(await db.TimeEntryCutoffUses.AsNoTracking().Where(u => u.TimeEntryId == Guid.Parse((string)first["id"]!)).ToListAsync(ct));
            Assert.Equal((CutoffBypass.GraceWindow, "bruno.lawyer"), (use.Bypass, use.UsedBy));
        }

        var history = (await bruno.GetFromJsonAsync<JsonArray>($"/api/time-entries/{(string)first["id"]!}/approval-history", ct))!;
        Assert.Equal(["resubmit", "reject", "undo", "approve"], history.Select(h => (string)h!["action"]!));
        Assert.Equal("Descrição insuficiente", (string)history[1]!["reasons"]!);

        // 13. A User whose Active Profile has approve-any (the built-in Sócio revisor) approves anyone's, own included.
        var profiles = (await admin.GetFromJsonAsync<JsonArray>("/api/access/profiles", ct))!;
        var partner = (string)profiles.Single(p => (string?)p!["builtInKey"] == "partner")!["id"]!;
        Assert.Contains("time-entries.approve-any", profiles.Single(p => (string?)p!["builtInKey"] == "partner")!["permissions"]!.AsArray().Select(p => (string)p!));
        await WorkGroupTeam.JsonAsync(await admin.PutAsJsonAsync("/api/access/users/davi.lider/profiles",
            new { version = await WorkGroupTeam.VersionAsync(admin, "davi.lider", ct), profileIds = new[] { partner } }, ct), ct);
        davis = await WorkGroupTeam.JsonAsync(await ActAsync(davi, davis, "Approve"), ct);
        Assert.Equal("Approved", (string)davis["approval"]!["status"]!);
        Assert.Equal("Approved", (string)(await WorkGroupTeam.JsonAsync(await ActAsync(davi, carlas, "Approve"), ct))["approval"]!["status"]!);

        // Billed (locked) entries can't change approval.
        await using (var scope = factory.Services.CreateTenantScope(tenant))
        {
            await scope.ServiceProvider.GetRequiredService<TimeExpenseDbContext>().TimeEntries.Where(e => e.Id == Guid.Parse((string)third["id"]!))
                .ExecuteUpdateAsync(u => u.SetProperty(e => e.BillingStatus, BillingStatus.Billed), ct);
        }

        await WorkGroupTeam.AssertProblemAsync(ActAsync(carla, third, "Undo"), "entry-locked", ct);

        // Bulk answers per entry, and takes at most 500.
        var mixed = await WorkGroupTeam.JsonAsync(await carla.PostAsJsonAsync("/api/time-entries/approval", new
        {
            action = "Approve",
            items = new object[]
            {
                new { id = (string)fixedEntry["id"]!, version = (int)fixedEntry["version"]! }, new { id = (string)second["id"]!, version = 0 },
                new { id = (string)carlas["id"]!, version = 0 }, new { id = Guid.NewGuid(), version = 1 },
            },
        }, ct), ct);
        Assert.Equal(["", "stale", "cannot-approve-own", "not-found"], mixed["results"]!.AsArray().Select(r => (string?)r!["code"] ?? ""));
        Assert.Equal(1, (int)mixed["done"]!);
        await WorkGroupTeam.AssertProblemAsync(carla.PostAsJsonAsync("/api/time-entries/approval",
            new { action = "Approve", items = Enumerable.Range(0, 501).Select(_ => new { id = Guid.NewGuid(), version = 1 }) }, ct), "too-many", ct);

        // The review list: Carla's Members' entries of the period, by status with counts, newest first, by keyset.
        var review = await WorkGroupTeam.JsonAsync(await carla.GetAsync("/api/time-entries/review?status=Approved&from=2026-11-01&to=2026-11-30&pageSize=1", ct), ct);
        Assert.Equal((1, 1, 2), ((int)review["counts"]!["pending"]!, (int)review["counts"]!["rejected"]!, (int)review["counts"]!["approved"]!));
        Assert.Equal("2026-11-12", (string)review["items"]![0]!["workedOn"]!);
        var next = await WorkGroupTeam.JsonAsync(await carla.GetAsync($"/api/time-entries/review?status=Approved&from=2026-11-01&to=2026-11-30&pageSize=1&after={(string)review["next"]!}", ct), ct);
        Assert.Equal((string)fixedEntry["id"]!, (string)next["items"]![0]!["id"]!);
        Assert.Null(next["next"]);
        await WorkGroupTeam.AssertProblemAsync(carla.GetAsync("/api/time-entries/review?from=2025-01-01&to=2026-11-30", ct), "invalid-period", ct);
        // Bruno leads no one: an empty list. Davi (approve-any) sees everyone's, his and Carla's too.
        Assert.Empty((await WorkGroupTeam.JsonAsync(await bruno.GetAsync("/api/time-entries/review?from=2026-11-01&to=2026-11-30", ct), ct))["items"]!.AsArray());
        Assert.Equal(4, (int)(await WorkGroupTeam.JsonAsync(await davi.GetAsync("/api/time-entries/review?from=2026-10-01&to=2026-11-30", ct), ct))["counts"]!["approved"]!);

        // The Leader's filter is plain ranges on (professional_id, worked_on): no subquery over Work Groups per entry.
        await using (var scope = factory.Services.CreateTenantScope(tenant))
        {
            var db = scope.ServiceProvider.GetRequiredService<TimeExpenseDbContext>();
            var directory = scope.ServiceProvider.GetRequiredService<LegalDesk.Modules.TimeExpense.Application.WorkGroupDirectory>();
            var approvable = await LegalDesk.Modules.TimeExpense.Application.TimeEntryScope.ApprovableAsync(db, directory, "carla.lider", ct);
            var sql = db.TimeEntries.Where(approvable!).Where(e => e.ApprovalStatus == ApprovalStatus.Pending).ToQueryString();
            Assert.DoesNotContain("work_group", sql, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("worked_on", sql, StringComparison.OrdinalIgnoreCase);
            Assert.Null(await LegalDesk.Modules.TimeExpense.Application.TimeEntryScope.ApprovableAsync(db, directory, "bruno.lawyer", ct));

            // A migrated rejection without a date still shows its reasons (and no Grace Window).
            var earlyId = Guid.Parse((string)early["id"]!);
            await db.TimeEntries.Where(e => e.Id == earlyId).ExecuteUpdateAsync(u => u.SetProperty(e => e.ApprovalStatus, ApprovalStatus.Rejected), ct);
            db.TimeEntryRejectionReasons.Add(TimeEntryRejectionReason.Of(earlyId, Guid.Parse((string)reason["id"]!)));
            await db.SaveChangesAsync(ct);
        }

        var migrated = await WorkGroupTeam.JsonAsync(await bruno.GetAsync($"/api/time-entries/{(string)early["id"]!}", ct), ct);
        Assert.Equal(["Descrição insuficiente"], migrated["approval"]!["reasons"]!.AsArray().Select(r => (string)r!["name"]!));
        Assert.Null(migrated["approval"]!["graceUntil"]);
    }

    /// <summary>A clock the test moves.</summary>
    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = now;

        public override DateTimeOffset GetUtcNow() => Now.ToUniversalTime();
    }
}
