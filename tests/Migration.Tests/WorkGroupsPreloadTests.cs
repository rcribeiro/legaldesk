using LegalDesk.Host.Migration;
using LegalDesk.Modules.TimeExpense.Contracts;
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
        var second = await PreloadRunner.RunAsync(services, "wg_preload", "Pre-load", legacy.ConnectionString, "LDESK", dryRun: false, ct);
        foreach (var (report, created, updated) in new[] { (first, 3L, 0L), (second, 0L, 3L) })
        {
            var groups = report.For("work-group");
            Assert.Equal((3L, created, updated), (groups.Read, groups.Created, groups.Updated));
            Assert.Empty(groups.Problems);
            Assert.Equal(
                ["work-group-member-rights-purpose:gts-2", "work-group-no-purpose:gts-3"],
                groups.Warnings.Select(w => $"{w.Code}:{w.LegacyId}").Order(StringComparer.Ordinal));
            Assert.Equal(
                ["work-group-unknown-professional:gtsp-5", "work-group-unknown-role:gtsp-4"],
                groups.Issues.Select(w => $"{w.Code}:{w.LegacyId}").Order(StringComparer.Ordinal));
        }

        await using var tenant = services.CreateTenantScope("wg_preload");
        var db = tenant.ServiceProvider.GetRequiredService<TimeExpenseDbContext>();
        var saved = await db.WorkGroups.AsNoTracking().OrderBy(g => g.LegacyId).ToListAsync(ct);
        var initials = await db.Professionals.AsNoTracking().ToDictionaryAsync(p => p.Id, p => p.Initials, ct);
        Assert.Equal(["gts-1", "gts-2", "gts-3"], saved.Select(g => g.LegacyId!));
        var contencioso = saved[0];
        Assert.Equal(("Contencioso Fictício", true), (contencioso.Name, contencioso.Active));
        Assert.Equal([WorkGroupPurpose.TimeEntries, WorkGroupPurpose.Expenses, WorkGroupPurpose.Agenda], contencioso.Purposes.Order());
        Assert.Equal([WorkGroupRight.Record, WorkGroupRight.Change], contencioso.LeadersOverMembers.Order());
        Assert.True(contencioso.LeadersSeeLeaders);
        Assert.Equal([WorkGroupRight.Record], contencioso.LeadersOverLeaders.Order());
        Assert.Equal(
            ["AFA:Leader", "BFA:Member", "CFO:Leader", "MFS:Member"],
            contencioso.Members.Select(m => $"{initials[m.ProfessionalId]}:{m.Role}").Order(StringComparer.Ordinal));
        Assert.Equal([WorkGroupPurpose.Agenda], saved[1].Purposes);
        Assert.Empty(saved[2].Purposes);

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
