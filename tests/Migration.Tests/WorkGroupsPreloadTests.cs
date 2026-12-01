using LegalDesk.Host.Migration;
using LegalDesk.Modules.TimeExpense.Contracts;
using LegalDesk.Modules.TimeExpense.Domain;
using LegalDesk.Modules.TimeExpense.Infrastructure;
using LegalDesk.Platform.DataIssues.Infrastructure;
using LegalDesk.Platform.Tenancy;
using LegalDesk.TestSupport;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace LegalDesk.Migration.Tests;

/// <summary>
/// The Pre-load of LegalDesk 12's Work Groups (CAD_GRUPOTS, CAD_GRUPOTSPROFISSIONAL; ADR-0043 §7) from the synthetic legacy
/// database. Runs when LEGALDESK_TEST_LEGACY=1 (CI's Oracle job).
/// </summary>
public sealed class WorkGroupsPreloadTests(DatabaseFixture database, LegacyOracleFixture legacy, StorageFixture storage)
{
    [Fact]
    public async Task Pre_load_maps_groups_and_members_one_to_one_flags_the_purpose_fix_and_can_run_again()
    {
        Assert.SkipUnless(LegacyOracleFixture.Enabled, "Set LEGALDESK_TEST_LEGACY=1 to run Pre-load tests (starts the legacy Oracle).");
        var ct = TestContext.Current.CancellationToken;
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:LegalDesk"] = database.ConnectionString,
            ["Database:Provider"] = database.Provider.ToString(),
        }.Concat(storage.Settings)).Build();
        await using var services = PreloadRunner.BuildServices(configuration);

        var first = await PreloadRunner.RunAsync(services, "wg_preload", "Pre-load", legacy.ConnectionString, "LDESK", dryRun: false, ct);
        int VersionOf(TimeExpenseDbContext db, string legacyId) => db.WorkGroups.AsNoTracking().Single(g => g.LegacyId == legacyId).Version;
        int versionAfterFirst;
        await using (var between = services.CreateTenantScope("wg_preload"))
        {
            // A group an earlier load brought that LegalDesk 12 no longer has.
            var tenantDb = between.ServiceProvider.GetRequiredService<TimeExpenseDbContext>();
            versionAfterFirst = VersionOf(tenantDb, "gts-1");
            var gone = WorkGroup.Create(new WorkGroupData("Grupo Removido", true, new HashSet<WorkGroupPurpose> { WorkGroupPurpose.Agenda },
                new HashSet<WorkGroupRight>(), false, new HashSet<WorkGroupRight>()), "migration", DateTimeOffset.UtcNow);
            gone.SetLegacyKey("ldesk.cad_grupots", "gts-gone");
            tenantDb.WorkGroups.Add(gone);
            await tenantDb.SaveChangesAsync(ct);
        }

        var second = await PreloadRunner.RunAsync(services, "wg_preload", "Pre-load", legacy.ConnectionString, "LDESK", dryRun: false, ct);
        foreach (var (report, created, updated, gone) in new[] { (first, 5L, 0L, false), (second, 0L, 5L, true) })
        {
            var groups = report.For("work-group");
            Assert.Equal((5L, created, updated), (groups.Read, groups.Created, groups.Updated));
            Assert.Empty(groups.Problems);
            string[] warnings = ["work-group-duplicate-member:gts-4", "work-group-member-rights-expenses-only:gts-4", "work-group-member-rights-purpose:gts-2", "work-group-mutual-approval:gts-5", "work-group-no-purpose:gts-3"];
            Assert.Equal(
                gone ? [.. warnings.Prepend("work-group-deleted-in-source:gts-gone").Order(StringComparer.Ordinal)] : warnings,
                groups.Warnings.Where(w => !w.Code.StartsWith("work-group-leader-", StringComparison.Ordinal))
                    .Select(w => $"{w.Code}:{w.LegacyId}").Order(StringComparer.Ordinal));
            // Nobody holds a Profile that approves yet (every User has the default Advogado): the time-entries groups with
            // Leaders are reported for the Tenant Admin (ADR-0043 amendment 2026-12-01); the agenda and expenses ones aren't.
            var leaders = groups.Warnings.Where(w => w.Code == "work-group-leader-cannot-approve").Select(w => w.LegacyId).ToList();
            Assert.Contains("gts-1", leaders);
            Assert.Contains("gts-5", leaders);
            Assert.DoesNotContain("gts-2", leaders);
            Assert.DoesNotContain("gts-4", leaders);
            Assert.Equal(
                ["work-group-unknown-professional:gtsp-5", "work-group-unknown-role:gtsp-4"],
                groups.Issues.Select(w => $"{w.Code}:{w.LegacyId}").Order(StringComparer.Ordinal));
        }

        await using var tenant = services.CreateTenantScope("wg_preload");
        var db = tenant.ServiceProvider.GetRequiredService<TimeExpenseDbContext>();
        var saved = await db.WorkGroups.AsNoTracking().OrderBy(g => g.LegacyId).ToListAsync(ct);
        var initials = await db.Professionals.AsNoTracking().ToDictionaryAsync(p => p.Id, p => p.Initials, ct);
        Assert.Equal(["gts-1", "gts-2", "gts-3", "gts-4", "gts-5", "gts-gone"], saved.Select(g => g.LegacyId!));
        Assert.Equal(versionAfterFirst, saved[0].Version); // a run that changes nothing leaves the group alone
        Assert.False(saved[5].Active); // no longer in LegalDesk 12: deactivated, not deleted
        var contencioso = saved[0];
        Assert.Equal(("Contencioso Fictício", true), (contencioso.Name, contencioso.Active));
        Assert.Equal([WorkGroupPurpose.TimeEntries, WorkGroupPurpose.Expenses, WorkGroupPurpose.Agenda], contencioso.Purposes.Order());
        Assert.Equal([WorkGroupRight.Record, WorkGroupRight.Change], contencioso.LeadersOverMembers.Order());
        Assert.True(contencioso.LeadersSeeLeaders);
        Assert.Equal([WorkGroupRight.Record], contencioso.LeadersOverLeaders.Order());
        Assert.Equal(
            ["AFA:Leader", "BFA:Member", "CFO:Leader", "CFO:Member", "MFS:Member"],
            contencioso.Members.Select(m => $"{initials[m.ProfessionalId]}:{m.Role}").Order(StringComparer.Ordinal));
        Assert.Equal([WorkGroupPurpose.Agenda], saved[1].Purposes);
        Assert.Empty(saved[2].Purposes);
        Assert.Equal([WorkGroupPurpose.Expenses], saved[3].Purposes);
        // Leader and Member at once stay two memberships (LegalDesk 12); the same role twice is one.
        Assert.Equal(["BFA:Member", "CFO:Leader", "CFO:Member"], saved[3].Members.Select(m => $"{initials[m.ProfessionalId]}:{m.Role}").Order(StringComparer.Ordinal));

        // CFO, Leader and Member of "Contencioso Fictício", is led by its other Leader AFA: AFA may approve his time.
        var afa = initials.Single(p => p.Value == "AFA").Key;
        var cfo = initials.Single(p => p.Value == "CFO").Key;
        var periods = LegalDesk.Modules.TimeExpense.Application.WorkGroupDirectory.Periods([contencioso], afa);
        Assert.Contains(periods[cfo], p => p.LeadsAsMember && p.MayApprove && p.Covers(new DateOnly(2024, 3, 4)));

        // Every migrated membership covers all migrated days, as in LegalDesk 12; its own date stays in the history row.
        Assert.All(saved.SelectMany(g => g.Members), m => Assert.Equal(new DateOnly(1900, 1, 1), m.JoinedOn));
        var createdRow = Assert.Single(await db.WorkGroupChanges.AsNoTracking().Where(c => c.WorkGroupId == contencioso.Id).ToListAsync(ct));
        Assert.Contains("gtsp-1 2021-03-15", createdRow.Change, StringComparison.Ordinal);

        // Each unknown Professional or role is a Data Issue on the group, with the legacy value.
        var issues = await tenant.ServiceProvider.GetRequiredService<DataIssuesDbContext>().Issues.AsNoTracking()
            .Where(i => i.Entity == "work-group").ToListAsync(ct);
        Assert.Equal(
            [("work-group-unknown-professional", "prof-99"), ("work-group-unknown-role", "X")],
            issues.Select(i => (i.Code, i.LegacyValue)).Order());
        Assert.All(issues, i => Assert.Equal(contencioso.Id, i.RecordId));

        // The group's history records the Pre-load once (the second run changed nothing).
        Assert.Single(await db.WorkGroupChanges.AsNoTracking().Where(c => c.WorkGroupId == contencioso.Id).ToListAsync(ct));
    }
}
