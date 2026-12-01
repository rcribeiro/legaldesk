using LegalDesk.Host.Migration;
using LegalDesk.Modules.Billing.Domain;
using LegalDesk.Modules.Billing.Infrastructure;
using LegalDesk.Modules.Billing.Preload;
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
/// The Pre-load of SISJURI's rate tables, personal rates, Matter tariffs and exceptions, and the valuation Parity Run, from the
/// synthetic legacy database (docs/specs/rates-and-valuation.md, "Pre-load" and "Valuation Parity Run"). Runs when
/// LEGALDESK_TEST_LEGACY=1 (CI's Oracle job).
/// </summary>
public sealed class RatesPreloadTests(DatabaseFixture database, LegacyOracleFixture legacy, StorageFixture storage)
{
    private const int Bulk = 1005;

    [Fact]
    public async Task Pre_load_migrates_SISJURI_rates_month_by_month_and_the_Parity_Run_explains_every_difference()
    {
        Assert.SkipUnless(LegacyOracleFixture.Enabled, "Set LEGALDESK_TEST_LEGACY=1 to run Pre-load tests (starts the legacy Oracle).");
        var ct = TestContext.Current.CancellationToken;
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:LegalDesk"] = database.ConnectionString,
            ["Database:Provider"] = database.Provider.ToString(),
        }.Concat(storage.Settings)).Build();
        await using var services = PreloadRunner.BuildServices(configuration);

        var first = await PreloadRunner.RunAsync(services, "rates_preload", "Pre-load", legacy.ConnectionString, "LDESK", dryRun: false, ct);
        var second = await PreloadRunner.RunAsync(services, "rates_preload", "Pre-load", legacy.ConnectionString, "LDESK", dryRun: false, ct);
        foreach (var report in new[] { first, second })
        {
            var parity = report.For("valuation-parity");
            Assert.Equal(1L, parity.Totals[$"outcome:{ParityOutcome.LegacyZero}"]);
            Assert.Equal(1L, parity.Totals[$"outcome:{ParityOutcome.Differs}"]);
            Assert.Equal(1L, parity.Totals[$"outcome:{ParityOutcome.BilledKept}"]);
            Assert.Equal(parity.Read - 3, parity.Totals[$"outcome:{ParityOutcome.Equal}"]);
            Assert.Equal(["valuation-differs:ts-bulk-0002"], parity.Issues.Select(f => $"{f.Code}:{f.LegacyId}").ToArray());
            Assert.Contains(report.For("matter-rate-terms").Warnings, w => w.Code == "rate-row-ambiguous-matter");
        }

        await using var tenant = services.CreateTenantScope("rates_preload");
        var db = tenant.ServiceProvider.GetRequiredService<BillingDbContext>();
        var legal = tenant.ServiceProvider.GetRequiredService<LegalDbContext>();
        var timeExpense = tenant.ServiceProvider.GetRequiredService<TimeExpenseDbContext>();
        var matters = await legal.Matters.AsNoTracking().Where(m => m.LegacyId != null).ToDictionaryAsync(m => m.LegacyId!, m => m.Id, ct);
        var categories = await timeExpense.Categories.AsNoTracking().ToDictionaryAsync(c => c.LegacyId!, c => c.Id, ct);
        var cfo = await timeExpense.Professionals.AsNoTracking().Where(p => p.LegacyId == "prof-6").Select(p => p.Id).SingleAsync(ct);

        // Tables: PAD with two versions (January and July 2024), USD1 with its gap as a Data Issue.
        var tables = await db.RateTables.AsNoTracking().Include(t => t.Versions).ThenInclude(v => v.Rates).AsSplitQuery().ToDictionaryAsync(t => t.Code, ct);
        Assert.Equal(["2024-01", "2024-07"], tables["PAD"].Versions.OrderBy(v => v.EffectiveFrom).Select(v => Months.Text(v.EffectiveFrom)).ToArray());
        Assert.Equal(450m, tables["PAD"].VersionFor(new(2024, 8, 1))!.RateFor(categories["cat-adv"]));
        Assert.Equal("USD", tables["USD1"].Currency);
        var issues = tenant.ServiceProvider.GetRequiredService<DataIssuesDbContext>();
        Assert.True(await issues.Issues.AnyAsync(i => i.Code == "rate-table-gap" && i.RecordId == tables["USD1"].Id, ct));

        // CFO's personal rate: 420 from January to June 2024 only (July on equals the Category's rate).
        var rules = await db.RateRules.AsNoTracking().ToListAsync(ct);
        var personal = Assert.Single(rules, r => r.ScopeKind == RateScope.RateTable);
        Assert.Equal((cfo, 420m, "2024-01", "2024-06"), (personal.TargetId, personal.Amount!.Value, Months.Text(personal.StartMonth), Months.Text(personal.EndMonth!.Value)));

        // m-12's exceptions month by month: ADV −10% from October (open), CFO +20 stacked in November, CFO +5% replace in December
        // (the overlapping rows, each month taking SISJURI's MAX of each column), with the overlap as a Data Issue.
        var m12 = rules.Where(r => r.ScopeKind == RateScope.Matter && r.ScopeId == matters["m-12"]).OrderBy(r => r.TargetKind).ThenBy(r => r.StartMonth).ToList();
        Assert.Equal(
            ["Category:AddPercent:-10:2024-10:open", "Professional:AddAmount:20:2024-11:2024-11:Stack", "Professional:AddPercent:5:2024-12:2024-12:Replace"],
            m12.Select(r => $"{r.TargetKind}:{r.Adjustment}:{r.Amount ?? r.Percent:0.##}:{Months.Text(r.StartMonth)}:{(r.EndMonth is { } e ? Months.Text(e) + ":" + r.Combine : "open")}").ToArray());
        Assert.True(await issues.Issues.AnyAsync(i => i.Code == "overlapping-legacy-rules", ct));

        // m-2: the maximum hourly rate and AFA's rule C printing EST; m-6: a flat tariff without amount kept as none, with a Data Issue.
        var m2Terms = Assert.Single(await db.MatterRateTerms.AsNoTracking().Where(t => t.MatterId == matters["m-2"]).ToListAsync(ct));
        Assert.Equal((HourlyTariff.Maximum, 380m), (m2Terms.HourlyTariff, m2Terms.TariffAmount!.Value));
        var c = Assert.Single(rules, r => r.ScopeId == matters["m-2"]);
        Assert.Equal((RateAdjustment.UseCategoryRate, categories["cat-est"]), (c.Adjustment, c.InvoiceCategoryId!.Value));
        Assert.Equal(HourlyTariff.None, (await db.MatterRateTerms.AsNoTracking().SingleAsync(t => t.MatterId == matters["m-6"], ct)).HourlyTariff);
        Assert.True(await issues.Issues.AnyAsync(i => i.Code == "tariff-without-amount" && i.RecordId == matters["m-6"], ct));

        // The last two runs are kept; the values match SISJURI's month by month.
        var parityRows = await db.ValuationParity.AsNoTracking().ToListAsync(ct);
        Assert.Equal(2, parityRows.Select(p => p.RunId).Distinct().Count());
        var latest = parityRows.Where(p => p.RunAt == parityRows.Max(x => x.RunAt)).ToList();
        Assert.Equal(Bulk, latest.Count(p => p.LegacyId!.StartsWith("ts-bulk-", StringComparison.Ordinal)));
        Assert.Equal([420m, 450m, 405m, 425m, 472.5m],
            latest.Where(p => p.LegacyId!.StartsWith("ts-bulk-", StringComparison.Ordinal) && p.Outcome == ParityOutcome.Equal)
                .GroupBy(p => p.Month).OrderBy(g => g.Key).Select(g => g.First().Rate).Distinct().ToArray());
    }
}
