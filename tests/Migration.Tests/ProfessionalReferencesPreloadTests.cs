using LegalDesk.Host.Migration;
using LegalDesk.Modules.Legal.Infrastructure;
using LegalDesk.Modules.TimeExpense.Infrastructure;
using LegalDesk.Platform.DataIssues.Infrastructure;
using LegalDesk.Platform.Tenancy;
using LegalDesk.TestSupport;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace LegalDesk.Migration.Tests;

/// <summary>
/// The pilot fields of Clients and Matters from the synthetic legacy database (docs/specs/pilot-fields.md §5): Reference List
/// entries in step 100, Professionals in step 205, Data Issues for legacy values with no migrated row. Runs when
/// LEGALDESK_TEST_LEGACY=1 (CI's Oracle job).
/// </summary>
public sealed class ProfessionalReferencesPreloadTests(DatabaseFixture database, LegacyOracleFixture legacy, StorageFixture storage)
{
    [Fact]
    public async Task Pre_load_maps_the_pilot_fields_and_flags_what_it_cannot_find_and_can_run_again()
    {
        Assert.SkipUnless(LegacyOracleFixture.Enabled, "Set LEGALDESK_TEST_LEGACY=1 to run Pre-load tests (starts the legacy Oracle).");
        var ct = TestContext.Current.CancellationToken;
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:LegalDesk"] = database.ConnectionString,
            ["Database:Provider"] = database.Provider.ToString(),
        }.Concat(storage.Settings)).Build();
        await using var services = PreloadRunner.BuildServices(configuration);

        foreach (var run in new[] { 1, 2 })
        {
            var report = await PreloadRunner.RunAsync(services, "pilot_preload", "Pre-load", legacy.ConnectionString, "LDESK", dryRun: false, ct);
            Assert.Equal(["responsible-partner-not-found:c-globex"], report.For("client-professionals").Issues.Select(i => $"{i.Code}:{i.LegacyId}"));
            Assert.Equal(["reviewer-not-found:m-1"], report.For("matter-professionals").Issues.Select(i => $"{i.Code}:{i.LegacyId}"));
            Assert.Equal(["reviewer-not-migrated:m-1"], report.For("matter-reviewers").Issues.Select(i => $"{i.Code}:{i.LegacyId}"));
        }

        await using var tenant = services.CreateTenantScope("pilot_preload");
        var legal = tenant.ServiceProvider.GetRequiredService<LegalDbContext>();
        var professionals = await tenant.ServiceProvider.GetRequiredService<TimeExpenseDbContext>().Professionals.AsNoTracking()
            .ToDictionaryAsync(p => p.Id, p => p.LegacyId!, ct);
        var acme = await legal.Clients.AsNoTracking().Include(c => c.ClientGroup).SingleAsync(c => c.LegacyId == "c-acme-01", ct);
        Assert.Equal(("prof-1", "ge-1"), (professionals[acme.ResponsiblePartnerId!.Value], acme.ClientGroup!.LegacyId));
        Assert.Null((await legal.Clients.AsNoTracking().SingleAsync(c => c.LegacyId == "c-globex", ct)).ResponsiblePartnerId);

        var matter = await legal.Matters.AsNoTracking().Include(m => m.Office).Include(m => m.PracticeArea).Include(m => m.PracticeSubarea)
            .SingleAsync(m => m.LegacyId == "m-1", ct);
        Assert.Equal(("prof-1", "prof-2", "prof-3"), (professionals[matter.ResponsiblePartnerId!.Value], professionals[matter.RequestingProfessionalId!.Value],
            professionals[matter.OriginatingProfessionalId!.Value])); // prof-3 left the firm: kept as the legacy has it
        Assert.Null(matter.ReviewerProfessionalId);
        Assert.Equal(("esc-sp", "area-trab", "sub-trab-cons"), (matter.Office!.LegacyId, matter.PracticeArea!.LegacyId, matter.PracticeSubarea!.LegacyId));

        // Other Reviewers (time-review-by-matter.md §6): prof-2 once although held twice, the Responsible Partner (prof-1) not
        // repeated, the missing Professional a Data Issue; reruns don't duplicate them.
        var reviewers = await legal.MatterReviewers.AsNoTracking().Where(r => r.MatterId == matter.Id).ToListAsync(ct);
        Assert.Equal([("prof-2", "rev-1")], reviewers.Select(r => (professionals[r.ProfessionalId], r.LegacyId!)));
        var m2 = await legal.Matters.AsNoTracking().SingleAsync(m => m.LegacyId == "m-2", ct);
        var m2Reviewers = await legal.MatterReviewers.AsNoTracking().Where(r => r.MatterId == m2.Id).Select(r => r.ProfessionalId).ToListAsync(ct);
        Assert.Equal(["prof-6"], m2Reviewers.Select(id => professionals[id]));

        // Each step keeps its own Data Issues open: step 100's are not resolved by step 205 and the other way round.
        var issues = await tenant.ServiceProvider.GetRequiredService<DataIssuesDbContext>().Issues.AsNoTracking()
            .Where(i => i.Entity == "client" || i.Entity == "matter").ToListAsync(ct);
        Assert.All(issues, i => Assert.Equal(LegalDesk.Platform.DataIssues.Contracts.DataIssueStatus.Open, i.Status));
        Assert.Equal("prof-inexistente", issues.Single(i => i.Code == "reviewer-not-found").LegacyValue);
        Assert.Equal("esc-inexistente", issues.Single(i => i.Code == "office-not-found").LegacyValue);
        Assert.Equal("prof-sumido", issues.Single(i => i.Code == "reviewer-not-migrated").LegacyValue);

        // A rerun after a Matter's legacy reviewers were all removed (time-review-by-matter.md §6): its migrated Other Reviewers
        // go. m-3 has none in the legacy copy; one migrated row is planted on it, as an earlier run would have left it.
        var m3 = await legal.Matters.Include(m => m.OtherReviewers).SingleAsync(m => m.LegacyId == "m-3", ct);
        m3.ApplyLegacyReviewers([(professionals.Single(p => p.Value == "prof-2").Key, "rev-removido")], "ldesk.cad_caso_revisores", "migration", DateTimeOffset.UtcNow);
        await legal.SaveChangesAsync(ct);
        legal.ChangeTracker.Clear();
        Assert.True(await legal.MatterReviewers.AsNoTracking().AnyAsync(r => r.MatterId == m3.Id, ct));
        await PreloadRunner.RunAsync(services, "pilot_preload", "Pre-load", legacy.ConnectionString, "LDESK", dryRun: false, ct);
        Assert.False(await legal.MatterReviewers.AsNoTracking().AnyAsync(r => r.MatterId == m3.Id, ct));
    }
}
