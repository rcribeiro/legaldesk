using LegalDesk.Host.Migration;
using LegalDesk.Modules.Legal.Infrastructure;
using LegalDesk.Modules.TimeExpense.Domain;
using LegalDesk.Modules.TimeExpense.Infrastructure;
using LegalDesk.Platform.DataIssues.Infrastructure;
using LegalDesk.Platform.Migration.Contracts;
using LegalDesk.Platform.Tenancy;
using LegalDesk.TestSupport;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace LegalDesk.Migration.Tests;

/// <summary>
/// The Pre-load of Categories and Professionals, with their Professional Periods, from the synthetic LegalDesk 12 database
/// (docs/specs/migration-professionals.md). Runs when LEGALDESK_TEST_LEGACY=1 (CI's Oracle job).
/// </summary>
public sealed class ProfessionalsPreloadTests(DatabaseFixture database, LegacyOracleFixture legacy, StorageFixture storage)
{
    [Fact]
    public async Task Pre_load_maps_Professionals_with_their_periods_and_can_run_again()
    {
        Assert.SkipUnless(LegacyOracleFixture.Enabled, "Set LEGALDESK_TEST_LEGACY=1 to run Pre-load tests (starts the legacy Oracle).");
        var ct = TestContext.Current.CancellationToken;
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:LegalDesk"] = database.ConnectionString,
            ["Database:Provider"] = database.Provider.ToString(),
        }.Concat(storage.Settings)).Build();
        await using var services = PreloadRunner.BuildServices(configuration);

        // The dry run (Readiness Scan) finds no problem although Legal wrote no Person yet.
        var dryRun = await PreloadRunner.RunAsync(services, "prof_dry", "Dry run", legacy.ConnectionString, "LDESK", dryRun: true, ct);
        Assert.Empty(dryRun.For("professional").Problems);
        Assert.Equal(5, dryRun.For("professional").Created);

        var first = await PreloadRunner.RunAsync(services, "prof_preload", "Pre-load", legacy.ConnectionString, "LDESK", dryRun: false, ct);
        AssertReport(first, created: true);
        var second = await PreloadRunner.RunAsync(services, "prof_preload", "Pre-load", legacy.ConnectionString, "LDESK", dryRun: false, ct);
        AssertReport(second, created: false);

        await using var tenant = services.CreateTenantScope("prof_preload");
        var db = tenant.ServiceProvider.GetRequiredService<TimeExpenseDbContext>();
        var categories = await db.Categories.AsNoTracking().ToDictionaryAsync(c => c.LegacyId!, ct);
        Assert.Equal(["ADV", "EST", "SOC"], categories.Values.Select(c => c.Code).Order(StringComparer.Ordinal));
        Assert.False(categories["cat-est"].Active);

        var professionals = await db.Professionals.AsNoTracking().ToDictionaryAsync(p => p.LegacyId!, ct);
        var persons = await tenant.ServiceProvider.GetRequiredService<LegalDbContext>().Persons.AsNoTracking()
            .Where(p => p.LegacyId != null).ToDictionaryAsync(p => p.LegacyId!, ct);

        // A partner promoted in 2020: two periods; the partner flag (not in the install's history) is the current one.
        var ana = professionals["prof-1"];
        Assert.Equal((persons["p-prof-ana"].Id, "AFA", "Ana", "SP100001", true), (ana.PersonId, ana.Initials, ana.DisplayName, ana.BarNumber, ana.Reviewer));
        Assert.Equal(
            [(new DateOnly(2015, 2, 1), categories["cat-adv"].Id, true, 8m), (new DateOnly(2020, 1, 1), categories["cat-soc"].Id, true, 8m)],
            ana.Periods.Select(p => (p.StartsOn, p.CategoryId, p.Partner, p.DailyHours)));
        Assert.Equal(categories["cat-adv"].Id, ana.PeriodFor(new DateOnly(2019, 12, 31)).CategoryId);

        // A gap is bridged by the earlier period; rows differing only by office merge; current hours start a new period.
        var bruno = professionals["prof-2"];
        var thisMonth = Professional.Month(DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo")).DateTime));
        Assert.Equal(
            [(new DateOnly(2021, 5, 1), categories["cat-est"].Id, 6m), (new DateOnly(2022, 9, 1), categories["cat-adv"].Id, 8m), (thisMonth, categories["cat-adv"].Id, 7.5m)],
            bruno.Periods.Select(p => (p.StartsOn, p.CategoryId, p.DailyHours)));

        // A Client's Person is also a Professional; a legacy end date means Inactive, with a history entry written once.
        var maria = professionals["prof-3"];
        Assert.Equal((persons["p-maria"].Id, ProfessionalStatus.Inactive, new DateOnly(2023, 6, 30)), (maria.PersonId, maria.Status, maria.LeftOn!.Value));
        Assert.Equal(new DateOnly(2019, 1, 1), Assert.Single(maria.Periods).StartsOn);
        Assert.Equal(2, await db.StatusChanges.CountAsync(ct)); // prof-3 and prof-5, not again on the second run

        // Data Issues for the Tenant, raised once however often the Pre-load runs.
        var issues = await tenant.ServiceProvider.GetRequiredService<DataIssuesDbContext>().Issues.AsNoTracking()
            .Where(i => i.Entity == "professional").ToListAsync(ct);
        Assert.Equal(
            ["history-current-mismatch:prof-2", "history-gap:prof-2", "shared-person:prof-1", "shared-person:prof-5", "virtual-professional:prof-4"],
            issues.Select(i => $"{i.Code}:{i.LegacyId}").Order(StringComparer.Ordinal));
        Assert.Equal("2022-07..2022-08", issues.Single(i => i.Code == "history-gap").LegacyValue);
        Assert.Equal("AFA2", issues.Single(i => i.Code == "shared-person" && i.LegacyId == "prof-1").LegacyValue);
        Assert.Equal(1, professionals["prof-4"].OpenDataIssues);
    }

    private static void AssertReport(PreloadReport report, bool created)
    {
        foreach (var (entity, rows) in new[] { ("category", 3L), ("professional", 5L) })
        {
            var r = report.For(entity);
            Assert.Equal((rows, created ? (rows, 0L) : (0L, rows)), (r.Read, (r.Created, r.Updated)));
            Assert.Empty(r.Problems);
        }

        Assert.Equal(5, report.For("professional-period").Read);
        Assert.Equal(
            ["history-current-mismatch:prof-2", "history-gap:prof-2", "shared-person:prof-1", "shared-person:prof-5", "virtual-professional:prof-4"],
            report.For("professional").Issues.Select(f => $"{f.Code}:{f.LegacyId}").Order(StringComparer.Ordinal));
        Assert.Equal(3, report.For("professional").Totals["status:Active"]);
        Assert.Equal(2, report.For("professional").Totals["status:Inactive"]);
    }
}
