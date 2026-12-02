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
    public void A_legacy_value_two_entries_share_is_explained_never_compared()
    {
        // Two LegalDesk 12 entries with one CODIGO (another licence, or a damaged copy): SISJURI's row could be either's.
        var entry = new LegalDesk.Modules.TimeExpense.Contracts.TimeEntryFact(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), new DateOnly(2024, 3, 1), 60, true, "Billed", "ts-x");
        var ours = new LegalDesk.Modules.Billing.Domain.ValuationResult(400m, "BRL", 400m, 60, null, null, [], "f", null);
        Assert.Equal(ParityOutcome.LegacyCodeShared, ValuationParityPreload.Classify(entry, ours, new LegacyValuation(400m, 400m, "BRL", Shared: true), false));
        Assert.Equal(ParityOutcome.Equal, ValuationParityPreload.Classify(entry, ours, new LegacyValuation(400m, 400m, "BRL"), false));
    }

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

        // ts-3's parity rows of every run so far, for a failure message (outcome, problem, our and the legacy value and currency).
        async Task<string> Ts3Async()
        {
            await using var scope = services.CreateTenantScope("rates_preload");
            var rows = await scope.ServiceProvider.GetRequiredService<BillingDbContext>().ValuationParity.AsNoTracking()
                .Where(r => r.LegacyId == "ts-3").OrderBy(r => r.RunAt).ToListAsync(ct);
            return rows.Count == 0
                ? "no parity row (not read)"
                : string.Join(" | ", rows.Select(r => $"{r.RunAt:O} {r.Outcome} problem={r.Problem ?? "-"} ours={r.Value} {r.Currency} legacy={r.LegacyValue} {r.LegacyCurrency} status={r.BillingStatus}"));
        }

        var first = await PreloadRunner.RunAsync(services, "rates_preload", "Pre-load", legacy.ConnectionString, "LDESK", dryRun: false, ct);
        Dictionary<string, Guid> firstIds;
        await using (var scope = services.CreateTenantScope("rates_preload"))
        {
            firstIds = await scope.ServiceProvider.GetRequiredService<BillingDbContext>().RateRules.AsNoTracking().ToDictionaryAsync(r => r.LegacyId!, r => r.Id, ct);
        }

        var second = await PreloadRunner.RunAsync(services, "rates_preload", "Pre-load", legacy.ConnectionString, "LDESK", dryRun: false, ct);
        foreach (var report in new[] { first, second })
        {
            // Every outcome kind, each from one synthetic case (infra/legacy-oracle/init); March's entries are the personal-rate case.
            var parity = report.For("valuation-parity");
            long Outcome(string code) => parity.Totals.GetValueOrDefault($"outcome:{code}");
            // LegalDesk 12 entries never synced to SISJURI (no TIME_SHEET row), ts-9 included, are legacy-missing. On a mismatch the failure
            // shows every outcome's total and ts-3's parity rows (the no-rate case; once seen as 0 on an Oracle shard, then not again).
            (string Code, long Expected)[] expected =
            [
                (ParityOutcome.LegacyZero, 1), (ParityOutcome.Differs, 1), (ParityOutcome.BilledKept, 1), (ParityOutcome.Rounding, 1),
                (ParityOutcome.Currency, 1), (ParityOutcome.NoRate, 1), (ParityOutcome.LegacyMissing, 6),
            ];
            if (expected.Any(e => Outcome(e.Code) != e.Expected))
            {
                Assert.Fail($"Parity outcomes differ: expected {string.Join(", ", expected.Select(e => $"{e.Code}={e.Expected}"))}; "
                    + $"totals {string.Join(", ", parity.Totals.Where(t => t.Key.StartsWith("outcome:", StringComparison.Ordinal)).OrderBy(t => t.Key, StringComparer.Ordinal).Select(t => $"{t.Key}={t.Value}"))}; "
                    + $"read {parity.Read}; ts-3: {await Ts3Async()}");
            }

            Assert.True(Outcome(ParityOutcome.PersonalRateCategory) > 0);
            Assert.Equal(parity.Read, parity.Totals.Where(t => t.Key.StartsWith("outcome:", StringComparison.Ordinal)).Sum(t => t.Value));
            Assert.Equal(
                ["valuation-currency:ts-bulk-0005", "valuation-differs:ts-bulk-0002", "valuation-legacy-missing:ts-1", "valuation-legacy-missing:ts-2",
                 "valuation-legacy-missing:ts-5", "valuation-legacy-missing:ts-7", "valuation-legacy-missing:ts-8", "valuation-legacy-missing:ts-9", "valuation-no-rate:ts-3"],
                parity.Issues.Select(f => $"{f.Code}:{f.LegacyId}").Order(StringComparer.Ordinal).ToArray());
            Assert.DoesNotContain(parity.Totals.Keys, k => k.EndsWith(":cents", StringComparison.Ordinal)); // no money in the report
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

        // CFO's personal rate: 420 in January and February and from April to June 2024 (March's row was SOC's rate; July on equals ADV's).
        var rules = await db.RateRules.AsNoTracking().ToListAsync(ct);
        Assert.Equal(["2024-01:2024-02", "2024-04:2024-06"], rules.Where(r => r.ScopeKind == RateScope.RateTable).OrderBy(r => r.StartMonth)
            .Select(r => $"{Months.Text(r.StartMonth)}:{Months.Text(r.EndMonth!.Value)}").ToArray());
        Assert.All(rules.Where(r => r.ScopeKind == RateScope.RateTable), r => Assert.Equal((cfo, 420m), (r.TargetId, r.Amount!.Value)));

        // Two open-ended legacy exceptions on m-2: only the last stays open; the first ends the month before the second starts.
        Assert.Equal(["AddAmount:10:2024-01:2024-05", "AddAmount:30:2024-06:open"], rules
            .Where(r => r.ScopeId == matters["m-2"] && r.TargetKind == RateTarget.Category).OrderBy(r => r.StartMonth)
            .Select(r => $"{r.Adjustment}:{r.Amount:0.##}:{Months.Text(r.StartMonth)}:{(r.EndMonth is { } e ? Months.Text(e) : "open")}").ToArray());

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
        // CFO on m-2: 450 in January and February 2020, 500 from March 2020 to December 2030 (a closed row ending after today
        // doesn't stretch the open one), 450 again from January 2031, open.
        Assert.Equal(["Fixed:450:2020-01:2020-02", "Fixed:500:2020-03:2030-12", "Fixed:450:2031-01:open"], rules
            .Where(r => r.ScopeId == matters["m-2"] && r.TargetId == cfo).OrderBy(r => r.StartMonth)
            .Select(r => $"{r.Adjustment}:{r.Amount:0.##}:{Months.Text(r.StartMonth)}:{(r.EndMonth is { } e ? Months.Text(e) : "open")}").ToArray());
        var c = Assert.Single(rules, r => r.ScopeId == matters["m-2"] && r.TargetKind == RateTarget.Professional && r.TargetId != cfo);
        Assert.Equal((RateAdjustment.UseCategoryRate, categories["cat-est"]), (c.Adjustment, c.InvoiceCategoryId!.Value));
        Assert.Equal(HourlyTariff.None, (await db.MatterRateTerms.AsNoTracking().SingleAsync(t => t.MatterId == matters["m-6"], ct)).HourlyTariff);
        Assert.True(await issues.Issues.AnyAsync(i => i.Code == "tariff-without-amount" && i.RecordId == matters["m-6"], ct));

        Assert.Equal(firstIds, rules.ToDictionary(r => r.LegacyId!, r => r.Id)); // a rerun keeps the migrated rules (and their ids)

        // The last two runs are kept; the values match SISJURI's month by month; a rerun keeps the migrated rules' ids.
        var parityRows = await db.ValuationParity.AsNoTracking().ToListAsync(ct);
        Assert.Equal(2, parityRows.Select(p => p.RunId).Distinct().Count());
        var latest = parityRows.Where(p => p.RunAt == parityRows.Max(x => x.RunAt)).ToList();
        Assert.Equal(Bulk, latest.Count(p => p.LegacyId!.StartsWith("ts-bulk-", StringComparison.Ordinal)));
        Assert.Equal([420m, 450m, 405m, 425m, 472.5m],
            latest.Where(p => p.LegacyId!.StartsWith("ts-bulk-", StringComparison.Ordinal) && p.Outcome == ParityOutcome.Equal)
                .GroupBy(p => p.Month).OrderBy(g => g.Key).Select(g => g.First().Rate).Distinct().ToArray());
        Assert.All(latest.Where(p => p.Outcome == ParityOutcome.PersonalRateCategory), p => Assert.Equal((3, 400m, 600m), (p.Month.Month, p.Rate, p.LegacyRate!.Value)));
    }
}
