using System.Globalization;
using LegalDesk.Host.Migration;
using LegalDesk.Platform.DataIssues.Contracts;
using LegalDesk.Platform.Indicators.Application;
using LegalDesk.Platform.Indicators.Contracts;
using LegalDesk.Platform.Indicators.Infrastructure;
using LegalDesk.Platform.Migration.Contracts;
using LegalDesk.Platform.Tenancy;
using LegalDesk.TestSupport;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace LegalDesk.Migration.Tests;

/// <summary>
/// The Indicators Pre-load (docs/specs/billing-methods-m3b.md §6.1) on 06-indicators-synthetic.sql: LegalDesk 12's own currencies and
/// rates where it was the back-office (the database's default), then SISJURI's with LD_BACKOFFICE switched to S and restored. Runs
/// when LEGALDESK_TEST_LEGACY=1 (CI's Oracle job), on PostgreSQL and Oracle.
/// </summary>
[Collection(nameof(LegacyMutations))] // switches LD_BACKOFFICE in the shared synthetic legacy database: runs alone
public sealed class IndicatorsLegacyPreloadTests(DatabaseFixture database, LegacyOracleFixture legacy, StorageFixture storage)
{
    [Fact]
    public async Task Currencies_rates_and_indices_come_from_the_back_office_with_ISO_codes_winning_and_run_again()
    {
        Assert.SkipUnless(LegacyOracleFixture.Enabled, "Set LEGALDESK_TEST_LEGACY=1 to run Pre-load tests (starts the legacy Oracle).");
        var ct = TestContext.Current.CancellationToken;
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:LegalDesk"] = database.ConnectionString,
            ["Database:Provider"] = database.Provider.ToString(),
        }.Concat(storage.Settings)).Build();
        await using var services = PreloadRunner.BuildServices(configuration);

        // LegalDesk 12 was the back-office: its CAD_MOEDA and CAD_VALORCOTACAO; SISJURI's rates archived only. The whole Pre-load runs.
        var ld12 = await PreloadRunner.RunAsync(services, "ind_ld12", "Pre-load", legacy.ConnectionString, "LDESK", dryRun: false, ct);
        var currencies = ld12.For("currency");
        Assert.Equal((3L, 1L, 2L), (currencies.Read, currencies.Created, currencies.Updated)); // BRL and USD seeded; PTS created
        Assert.Equal(["currency-is-index:ind-ufir"], currencies.Warnings.Select(w => $"{w.Code}:{w.LegacyId}"));
        var rates = ld12.For("exchange-rate");
        Assert.Equal((4L, 2L, 2L), (rates.Read, rates.Created, rates.Merged)); // a conflicting second rate and a negative one not stored
        Assert.Equal((1L, 12L), (rates.Totals["monthlyTableRows"], rates.Totals["sisjuriRatesNotApplied"]));
        var indexes = ld12.For("correction-index");
        Assert.Equal((4L, 3L, 1L), (indexes.Read, indexes.Created, indexes.Updated)); // IGP-M is the seeded IGPM
        var values = ld12.For("correction-index-value");
        Assert.Equal((11L, 8L, 3L), (values.Read, values.Created, values.Merged));
        Assert.Equal(["index-value-same-month:TJ/2025-01-15"], values.Warnings.Select(w => $"{w.Code}:{w.LegacyId}"));
        Assert.All(new[] { currencies, rates, indexes, values }, e => Assert.Empty(e.Problems));
        await using (var tenant = services.CreateTenantScope("ind_ld12"))
        {
            var db = tenant.ServiceProvider.GetRequiredService<IndicatorsDbContext>();
            var issues = tenant.ServiceProvider.GetRequiredService<IDataIssues>();
            Assert.Equal([("BRL", "BRL", true), ("PTS", "moeda-pts", false), ("USD", "USD", true)],
                (await db.Currencies.AsNoTracking().Where(c => c.LegacySource == "ldesk.cad_moeda").OrderBy(c => c.Code).ToListAsync(ct)).Select(c => (c.Code, c.LegacyId!, c.Active)));
            Assert.Equal(["currency-iso-unknown"], (await issues.ForRecordAsync("currency", IndicatorsDataIssues.CurrencyRecordId("PTS"), ct)).Select(i => i.Code));
            Assert.Equal(["exchange-rate-not-positive"], (await issues.ForRecordAsync("currency", IndicatorsDataIssues.CurrencyRecordId("USD"), ct)).Select(i => i.Code));
            var stored = await db.ExchangeRates.AsNoTracking().OrderBy(r => r.RateDate).ToListAsync(ct);
            Assert.Equal([("USD", "BRL", 5.2m, "vc-1"), ("USD", "BRL", 5.3m, "vc-4")], stored.Select(r => (r.FromCurrency, r.ToCurrency, r.Rate, r.LegacyId!)));
            Assert.Equal(["exchange-rate-conflict"], (await issues.ForRecordAsync("exchange-rate", stored[0].Id, ct)).Select(i => i.Code));
            var fic = await db.CorrectionIndexes.AsNoTracking().SingleAsync(i => i.Code == "IPC-FIC", ct);
            Assert.Equal(["correction-index-conflict", "index-value-rounded"], (await issues.ForRecordAsync("correction-index", fic.Id, ct)).Select(i => i.Code).Order(StringComparer.Ordinal));
            // 0,5 % and 0,6 % on two days of January are both applied, as SISJURI's RCR.FN_IGPM does: (1.005 × 1.006 − 1) × 100.
            Assert.Equal(1.103m, (await db.CorrectionIndexValues.AsNoTracking().SingleAsync(v => v.IndexId == fic.Id && v.Month == new DateOnly(2025, 1, 1), ct)).Value);
            var tj = await db.CorrectionIndexes.AsNoTracking().SingleAsync(i => i.Code == "TJ", ct);
            Assert.Equal(CorrectionIndexKind.AccumulatedIncreasing, tj.Kind);
        }

        // SISJURI was the back-office: RCR.MOEDA, RCR.TABCONV and RCR.TABVAL_D; R is the seeded BRL. Only this step, twice.
        await LegacyAsync("UPDATE ldesk.sis_preferencia SET valor = 'S' WHERE nome = 'LD_BACKOFFICE'", ct);
        try
        {
            var first = await RunStepAsync(services, "ind_s", ct);
            var second = await RunStepAsync(services, "ind_s", ct);
            foreach (var (report, created, updated) in new[] { (first, 8L, 0L), (second, 0L, 8L) })
            {
                var r = report.For("exchange-rate");
                Assert.Equal((11L, created, updated, 3L), (r.Read, r.Created, r.Updated, r.Merged));
                Assert.Equal(["exchange-rate-duplicate:4/2025-04-08", "exchange-rate-lookback:RCR.TABVAL_D", "exchange-rate-unit-not-currency:UF"],
                    r.Warnings.Select(w => $"{w.Code}:{w.LegacyId}").Order(StringComparer.Ordinal));
                Assert.Empty(r.Problems);
                Assert.Equal(["currency-is-index:UF"], report.For("currency").Warnings.Select(w => $"{w.Code}:{w.LegacyId}"));
            }

            await using var tenant = services.CreateTenantScope("ind_s");
            var db = tenant.ServiceProvider.GetRequiredService<IndicatorsDbContext>();
            Assert.Equal([("BRL", "R"), ("FRF", "FF"), ("PX", "PX"), ("USD", "US")],
                (await db.Currencies.AsNoTracking().Where(c => c.LegacySource == "rcr.moeda").OrderBy(c => c.Code).ToListAsync(ct)).Select(c => (c.Code, c.LegacyId!)));
            var usdBrl = await db.ExchangeRates.AsNoTracking().Where(r => r.FromCurrency == "USD" && r.ToCurrency == "BRL").OrderBy(r => r.RateDate).ToListAsync(ct);
            Assert.Equal([("2025-04-08", 5.1234567m, "3/2025-04-08"), ("2025-04-09", 5.2m, "3/2025-04-09"), ("2025-04-14", 5.15m, "3/2025-04-14")],
                usdBrl.Select(r => (r.RateDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), r.Rate, r.LegacyId!)));
            Assert.Equal("BCB · Cotação fictícia", usdBrl[1].Note);
            var rateFor = tenant.ServiceProvider.GetRequiredService<IExchangeRates>();
            Assert.Equal(5.2m, (await rateFor.RateForAsync("USD", "BRL", new DateOnly(2025, 4, 10), ct)).Found!.Rate);
            Assert.Equal(2m, (await rateFor.RateForAsync("EUR", "USD", new DateOnly(2025, 6, 10), ct)).Found!.Rate); // 1 / table 2's 0,5
        }
        finally
        {
            await LegacyAsync("UPDATE ldesk.sis_preferencia SET valor = 'L' WHERE nome = 'LD_BACKOFFICE'", ct);
        }
    }

    private async Task<PreloadReport> RunStepAsync(ServiceProvider services, string tenant, CancellationToken ct)
    {
        await using (var scope = services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<LegalDesk.Platform.Tenancy.Application.TenantProvisioner>().ProvisionAsync(tenant, "Synthetic Firm", ct);
        }

        await using var tenantScope = services.CreateTenantScope(tenant);
        var step = tenantScope.ServiceProvider.GetServices<IPreloadStep>().Single(s => s.Name == "indicators.legacy");
        var report = new PreloadReport();
        await step.RunAsync(new PreloadContext(new OracleLegacySource(legacy.ConnectionString, "LDESK"), dryRun: false, report), ct);
        return report;
    }

    private async Task LegacyAsync(string sql, CancellationToken ct)
    {
        await using var connection = new Oracle.ManagedDataAccess.Client.OracleConnection(legacy.ConnectionString);
        await connection.OpenAsync(ct);
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        await command.ExecuteNonQueryAsync(ct);
    }
}
