using System.Runtime.CompilerServices;
using LegalDesk.Platform.DataIssues.Contracts;
using LegalDesk.Platform.Indicators.Application;
using LegalDesk.Platform.Indicators.Contracts;
using LegalDesk.Platform.Indicators.Infrastructure;
using LegalDesk.Platform.Indicators.Preload;
using LegalDesk.Platform.Migration.Contracts;
using LegalDesk.Platform.Tenancy;
using LegalDesk.Platform.Tenancy.Application;
using LegalDesk.TestSupport;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace LegalDesk.Host.Api.Tests;

/// <summary>
/// The Indicators Pre-load (docs/specs/billing-methods-m3b.md §6.1): its pure rules, and a run against a fake SISJURI source so the
/// legacy rows can change between runs (the synthetic Oracle runs are in Migration.Tests' IndicatorsLegacyPreloadTests).
/// </summary>
public sealed class IndicatorsPreloadTests(DatabaseFixture database)
{
    [Theory]
    [InlineData("USD", "US$", "USD")] // MOEDAINTEGRACAO first
    [InlineData(null, "R$", "BRL")] // the pilot's official currency R (owner, 2026-12-02)
    [InlineData(" ", " US $ ", "USD")]
    [InlineData("1", "€", "EUR")] // a Protheus number is no ISO code
    [InlineData(null, "eur", "EUR")]
    [InlineData("frf", "F", "FRF")] // three letters in the integration code are taken as given
    [InlineData(null, "PX$", null)]
    [InlineData(null, "XYZ", null)] // three letters outside the fixed list: unknown, never guessed
    [InlineData(null, null, null)]
    public void The_ISO_code_comes_from_the_integration_code_then_the_symbol(string? integration, string? symbol, string? iso) =>
        Assert.Equal(iso, IndicatorsMapping.IsoFor(integration, symbol));

    [Fact]
    public void Index_codes_match_without_punctuation_and_SISJURIs_two_series_keep_their_kind()
    {
        Assert.Equal("IGPM", IndicatorsMapping.NormaliseCode("igp-m"));
        Assert.Equal("IPCFIC", IndicatorsMapping.NormaliseCode(" IPC_FIC "));
        Assert.Equal(CorrectionIndexKind.AccumulatedDecreasing, IndicatorsMapping.KindFor("Selic"));
        Assert.Equal(CorrectionIndexKind.AccumulatedIncreasing, IndicatorsMapping.KindFor("TJ"));
        Assert.Equal(CorrectionIndexKind.MonthlyPercent, IndicatorsMapping.KindFor("IGP-M"));
    }

    [Fact]
    public void Legacy_numbers_keep_ten_places_and_never_overflow()
    {
        Assert.Equal(((decimal?)0.2m, NumberOutcome.Exact), IndicatorsMapping.Number(".2"));
        Assert.Equal(((decimal?)5.1234567890m, NumberOutcome.Rounded), IndicatorsMapping.Number("5.123456789012"));
        Assert.Equal(((decimal?)0.0000000001m, NumberOutcome.Rounded), IndicatorsMapping.Number("0.00000000005")); // half away from zero
        Assert.Equal(((decimal?)100000000m, NumberOutcome.Exact), IndicatorsMapping.Number("100000000")); // numeric(28,10): 18 integer digits
        Assert.Equal(((decimal?)null, NumberOutcome.OutOfRange), IndicatorsMapping.Number("1000000000000000000"));
        Assert.Equal(((decimal?)null, NumberOutcome.OutOfRange), IndicatorsMapping.Number("1E+40"));
        Assert.Equal(((decimal?)null, NumberOutcome.Missing), IndicatorsMapping.Number(null));
        Assert.Equal(((decimal?)-1m, NumberOutcome.Exact), IndicatorsMapping.Number(-1m));
        Assert.Equal(2.131236m, IndicatorsMapping.Compound([1.06m, 1.06m])); // RCR.FN_IGPM applies both rows of a month
        Assert.Equal(-0.5m, IndicatorsMapping.Compound([-0.5m]));
        // Inputs at full precision, rounded once: (1.00123456789012 × 1.005 − 1) × 100 = 0.62407407295706 → 0.6240740730, rounded.
        Assert.Equal((0.6240740730m, true), IndicatorsMapping.CompoundRounded([0.123456789012m, 0.5m]));
        Assert.Equal((1.103m, false), IndicatorsMapping.CompoundRounded([0.5m, 0.6m]));
        Assert.Null(IndicatorsMapping.CompoundRounded([1e16m, 1e16m])); // overflows decimal: the month is out of range, the step never fails
        Assert.Equal(0.0000000001m, IndicatorsMapping.Compound([0.00000000005m, 0.00000000005m])); // 10 places, half away from zero
        Assert.Equal("a; b", IndicatorsMapping.List(["a", "b"]));
        Assert.EndsWith("; … (+5)", IndicatorsMapping.List(Enumerable.Range(1, 25).Select(i => i.ToString(System.Globalization.CultureInfo.InvariantCulture)).ToList()), StringComparison.Ordinal);
        Assert.Equal(IndicatorsDataIssues.CurrencyRecordId("BRL"), IndicatorsDataIssues.CurrencyRecordId("BRL"));
        Assert.NotEqual(IndicatorsDataIssues.CurrencyRecordId("BRL"), IndicatorsDataIssues.CurrencyRecordId("R"));
    }

    [Fact]
    public async Task SISJURIs_currencies_rates_and_indices_land_on_the_ISO_currencies_and_a_rerun_changes_nothing()
    {
        const string tenant = "ind_preload";
        var ct = TestContext.Current.CancellationToken;
        await using var factory = new ApiFactory(database);
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<TenantProvisioner>().ProvisionAsync(tenant, "Synthetic Firm", ct);
        }

        var source = new FakeSource();
        var first = await RunAsync(factory, tenant, source, ct);

        // Currencies: R is the seeded BRL and US the seeded USD (the ISO code wins, the legacy code is the legacy key); PX has no ISO code.
        var currencies = first.For("currency");
        Assert.Equal((4L, 2L, 2L), (currencies.Read, currencies.Created, currencies.Updated));
        Assert.Equal(["currency-is-index:UF"], currencies.Warnings.Select(w => $"{w.Code}:{w.LegacyId}")); // IG (IGP-M) is the seeded index
        Assert.Contains("WHEN 'R' THEN 'BRL'", source.RatesSql, StringComparison.Ordinal); // ordered by the pair rates are stored under

        // Rates: 8 read; the second table's same rate and its different one on a day, and a zero rate, are not stored.
        var rates = first.For("exchange-rate");
        Assert.Equal((9L, 5L, 0L, 4L), (rates.Read, rates.Created, rates.Updated, rates.Merged));
        Assert.Equal(["exchange-rate-duplicate:4/2025-04-08", "exchange-rate-lookback:RCR.TABVAL_D", "exchange-rate-unit-not-currency:UF"],
            rates.Warnings.Select(w => $"{w.Code}:{w.LegacyId}").Order(StringComparer.Ordinal));
        Assert.Equal(1L, rates.Totals["monthlyTableRows"]);

        var indexes = first.For("correction-index");
        Assert.Equal((3L, 2L, 1L), (indexes.Read, indexes.Created, indexes.Updated)); // IGP-M is the seeded IGPM
        var values = first.For("correction-index-value");
        Assert.Equal((13L, 6L, 7L), (values.Read, values.Created, values.Merged)); // a blank month, four second days of a month, a month too large
        Assert.Equal(["index-value-same-month:TJ/2025-01-15"], values.Warnings.Select(w => $"{w.Code}:{w.LegacyId}")); // a level kept once; a monthly % compounds
        Assert.All(new[] { currencies, rates, indexes, values }, e => Assert.Empty(e.Problems));

        await using (var scope = factory.Services.CreateTenantScope(tenant))
        {
            var db = scope.ServiceProvider.GetRequiredService<IndicatorsDbContext>();
            var issues = scope.ServiceProvider.GetRequiredService<IDataIssues>();
            var saved = await db.Currencies.AsNoTracking().Where(c => c.LegacyId != null).OrderBy(c => c.Code).ToListAsync(ct);
            Assert.Equal([("BRL", "BRL", "R", true), ("FRF", "FRF", "FF", false), ("PX", (string?)null, "PX", true), ("USD", "USD", "US", true)],
                saved.Select(c => (c.Code, c.IsoCode, c.LegacyId!, c.Active)));
            Assert.Equal([("currency-iso-unknown", "PX$")], (await issues.ForRecordAsync("currency", IndicatorsDataIssues.CurrencyRecordId("PX"), ct)).Select(i => (i.Code, i.LegacyValue)));
            Assert.Equal(
                [("exchange-rate-not-positive", "USD→BRL 2025-04-12: 0 [3/2025-04-12]"), ("exchange-rate-out-of-range", "USD→BRL 2025-04-15: 100000000000000000000 [3/2025-04-15]")],
                (await issues.ForRecordAsync("currency", IndicatorsDataIssues.CurrencyRecordId("USD"), ct)).Select(i => (i.Code, i.LegacyValue!)).Order());

            var stored = await db.ExchangeRates.AsNoTracking().OrderBy(r => r.FromCurrency).ThenBy(r => r.ToCurrency).ThenBy(r => r.RateDate).ToListAsync(ct);
            Assert.Equal(
                [
                    ("BRL", "PX", "2025-04-09", 0.5m, "5/2025-04-09"), ("BRL", "UF", "2025-04-09", 1.0641m, "6/2025-04-09"),
                    ("USD", "BRL", "2025-04-08", 5.1234567m, "3/2025-04-08"), ("USD", "BRL", "2025-04-09", 5.2m, "3/2025-04-09"),
                    ("USD", "BRL", "2025-04-14", 5.1234567890m, "3/2025-04-14"),
                ],
                stored.Select(r => (r.FromCurrency, r.ToCurrency, r.RateDate.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture), r.Rate, r.LegacyId!)));
            Assert.All(stored, r => Assert.Equal((ExchangeRateSource.Legacy, "rcr.tabval_d"), (r.Source, r.LegacySource)));
            Assert.Equal("BCB · fictícia", stored[3].Note);
            Assert.Equal([("exchange-rate-conflict", "5.3 [4/2025-04-09]")], (await issues.ForRecordAsync("exchange-rate", stored[3].Id, ct)).Select(i => (i.Code, i.LegacyValue)));
            Assert.Equal([("exchange-rate-rounded", "5.123456789012")], (await issues.ForRecordAsync("exchange-rate", stored[4].Id, ct)).Select(i => (i.Code, i.LegacyValue)));

            // RateFor reads the migrated history: the day before, else 1 / the inverse pair.
            var rateFor = scope.ServiceProvider.GetRequiredService<IExchangeRates>();
            Assert.Equal(5.2m, (await rateFor.RateForAsync("USD", "BRL", new DateOnly(2025, 4, 10), ct)).Found!.Rate);
            Assert.Equal(2m, (await rateFor.RateForAsync("PX", "BRL", new DateOnly(2025, 4, 10), ct)).Found!.Rate);

            var igpm = await db.CorrectionIndexes.AsNoTracking().SingleAsync(i => i.Code == "IGPM", ct);
            Assert.Equal(("rcr.tabind", "IGP-M"), (igpm.LegacySource, igpm.LegacyId));
            Assert.Equal(["correction-index-conflict:2025-02: 1.06 [IGP-M/2025-02-01] × 1.060 [IGP-M/2025-02-15] = 2.131236", "index-value-missing:2025-03"],
                (await issues.ForRecordAsync("correction-index", igpm.Id, ct)).Select(i => $"{i.Code}:{i.LegacyValue}").Order(StringComparer.Ordinal));
            // SISJURI applies both February rows (RCR.FN_IGPM): the month holds their compounded equivalent, (1.0106 × 1.0106 − 1) × 100.
            Assert.Equal(2.131236m, (await db.CorrectionIndexValues.AsNoTracking().SingleAsync(v => v.IndexId == igpm.Id && v.Month == new DateOnly(2025, 2, 1), ct)).Value);
            var selic = await db.CorrectionIndexes.AsNoTracking().SingleAsync(i => i.Code == "SELIC", ct);
            Assert.Equal((CorrectionIndexKind.AccumulatedDecreasing, Platform.Indicators.Domain.IndexSource.Tenant), (selic.Kind, selic.Source));
            var series = await scope.ServiceProvider.GetRequiredService<ICorrectionIndexes>().SeriesAsync("SELIC", new DateOnly(2025, 2, 1), new DateOnly(2025, 2, 1), ct);
            Assert.Equal(1.1m, series!.MonthlyRate(new DateOnly(2025, 2, 1))); // 30.5 − 29.4: the first day of February kept, the 20th merged
            Assert.Equal([("correction-index-kept-first", "2025-02: 29.4 [SELIC/2025-02-01] / 28 [SELIC/2025-02-20]")],
                (await issues.ForRecordAsync("correction-index", selic.Id, ct)).Select(i => (i.Code, i.LegacyValue)));
            // Two garbage rows whose product overflows decimal: the month is out of range, the step goes on.
            var xz = await db.CorrectionIndexes.AsNoTracking().SingleAsync(i => i.Code == "XZ", ct);
            Assert.Equal(["index-value-out-of-range:2025-01: 10000000000000000 × 10000000000000000 [XZ/2025-01-01]"],
                (await issues.ForRecordAsync("correction-index", xz.Id, ct)).Where(i => i.Code != "correction-index-conflict").Select(i => $"{i.Code}:{i.LegacyValue}"));
            Assert.False(await db.CorrectionIndexValues.AnyAsync(v => v.IndexId == xz.Id, ct));

            // Values without a TABIND row get their index; two rows of a month compound at full precision, rounded once, and say so.
            var orfao = await db.CorrectionIndexes.AsNoTracking().SingleAsync(i => i.Code == "ORFAO", ct);
            Assert.Equal(0.6240740730m, (await db.CorrectionIndexValues.AsNoTracking().SingleAsync(v => v.IndexId == orfao.Id, ct)).Value);
            Assert.Equal(["correction-index-conflict", "index-value-rounded:2025-01: 0.123456789012 × 0.5 = 0.624074073"],
                (await issues.ForRecordAsync("correction-index", orfao.Id, ct)).Select(i => i.Code == "index-value-rounded" ? $"{i.Code}:{i.LegacyValue}" : i.Code).Order(StringComparer.Ordinal));

            // The Banco Central's value for January differs: the next run keeps the legacy one and says so.
            var january = await db.CorrectionIndexValues.SingleAsync(v => v.IndexId == igpm.Id && v.Month == new DateOnly(2025, 1, 1), ct);
            january.Change(0.30m, "sgs", null, "system", DateTimeOffset.UtcNow);
            await db.SaveChangesAsync(ct);
        }

        var second = await RunAsync(factory, tenant, source, ct);
        Assert.Equal((0L, 4L), (second.For("currency").Created, second.For("currency").Updated));
        Assert.Equal((0L, 5L, 4L), (second.For("exchange-rate").Created, second.For("exchange-rate").Updated, second.For("exchange-rate").Merged));
        Assert.Equal((0L, 6L), (second.For("correction-index-value").Created, second.For("correction-index-value").Updated));
        await using (var scope = factory.Services.CreateTenantScope(tenant))
        {
            var db = scope.ServiceProvider.GetRequiredService<IndicatorsDbContext>();
            Assert.Equal(5, await db.ExchangeRates.CountAsync(ct));
            var igpm = await db.CorrectionIndexes.AsNoTracking().SingleAsync(i => i.Code == "IGPM", ct);
            var january = await db.CorrectionIndexValues.AsNoTracking().SingleAsync(v => v.IndexId == igpm.Id && v.Month == new DateOnly(2025, 1, 1), ct);
            Assert.Equal((0.27m, "legacy"), (january.Value, january.Origin));
            var issues = await scope.ServiceProvider.GetRequiredService<IDataIssues>().ForRecordAsync("correction-index", igpm.Id, ct);
            Assert.Equal(["correction-index-conflict:2025-02: 1.06 [IGP-M/2025-02-01] × 1.060 [IGP-M/2025-02-15] = 2.131236", "index-value-differs:2025-01: 0.27 (SGS 0.3)", "index-value-missing:2025-03"],
                issues.Select(i => $"{i.Code}:{i.LegacyValue}").Order(StringComparer.Ordinal));
        }

        // The legacy zero rate is fixed: its issue on USD is settled by the next run.
        source.ZeroRate = "5.25";
        var third = await RunAsync(factory, tenant, source, ct);
        Assert.Equal(1L, third.For("exchange-rate").Created);
        await using (var scope = factory.Services.CreateTenantScope(tenant))
        {
            var issues = await scope.ServiceProvider.GetRequiredService<IDataIssues>().ForRecordAsync("currency", IndicatorsDataIssues.CurrencyRecordId("USD"), ct);
            Assert.Equal(DataIssueStatus.Resolved, issues.Single(i => i.Code == "exchange-rate-not-positive").Status);
        }
    }

    [Fact]
    public async Task A_Readiness_Scan_reports_what_the_Pre_load_would_and_writes_nothing()
    {
        const string tenant = "ind_scan";
        var ct = TestContext.Current.CancellationToken;
        await using var factory = new ApiFactory(database);
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<TenantProvisioner>().ProvisionAsync(tenant, "Synthetic Firm", ct);
        }

        // PX is created by this run but not saved: its rates must not read as a unit that is no currency.
        var scan = await RunAsync(factory, tenant, new FakeSource(), ct, dryRun: true);
        var rates = scan.For("exchange-rate");
        Assert.Equal((9L, 5L, 4L), (rates.Read, rates.Created, rates.Merged));
        Assert.Equal(["exchange-rate-duplicate:4/2025-04-08", "exchange-rate-lookback:RCR.TABVAL_D", "exchange-rate-unit-not-currency:UF"],
            rates.Warnings.Select(w => $"{w.Code}:{w.LegacyId}").Order(StringComparer.Ordinal));
        Assert.Equal((2L, 2L), (scan.For("currency").Created, scan.For("currency").Updated));
        await using (var scope = factory.Services.CreateTenantScope(tenant))
        {
            var db = scope.ServiceProvider.GetRequiredService<IndicatorsDbContext>();
            Assert.Equal((0, 0), (await db.ExchangeRates.CountAsync(ct), await db.Currencies.CountAsync(c => c.LegacyId != null, ct)));
        }
    }

    private static async Task<PreloadReport> RunAsync(ApiFactory factory, string tenant, FakeSource source, CancellationToken ct, bool dryRun = false)
    {
        await using var scope = factory.Services.CreateTenantScope(tenant);
        var step = scope.ServiceProvider.GetServices<IPreloadStep>().Single(s => s.Name == "indicators.legacy");
        var report = new PreloadReport();
        await step.RunAsync(new PreloadContext(source, dryRun, report), ct);
        return report;
    }

    /// <summary>SISJURI as the back-office, with synthetic currencies, rates and indices; rows in the order the step's SQL asks for.</summary>
    private sealed class FakeSource : ILegacySource
    {
        public string ZeroRate { get; set; } = "0";

        public string RatesSql { get; private set; } = "";

        public string Schema => "LDESK";

        public async IAsyncEnumerable<IReadOnlyDictionary<string, object?>> QueryAsync(string sql, [EnumeratorCancellation] CancellationToken cancellationToken)
        {
            await Task.Yield();
            IEnumerable<Dictionary<string, object?>> rows = [];
            if (sql.Contains("all_tables", StringComparison.Ordinal))
            {
                rows = new[] { "RCR.MOEDA", "RCR.TABCONV", "RCR.TABVAL_D", "RCR.TABIND", "RCR.TABIND_M", "LDESK.SIS_PREFERENCIA" }
                    .Select(t => new Dictionary<string, object?> { ["OWNER"] = t.Split('.')[0], ["TABLE_NAME"] = t.Split('.')[1] });
            }
            else if (sql.Contains("sis_preferencia", StringComparison.Ordinal))
            {
                rows = [new() { ["VALOR"] = "S" }];
            }
            else if (sql.Contains("rcr.tabind_m", StringComparison.Ordinal))
            {
                rows =
                [
                    Value("2025-01-01", "IGP-M", "0.27"), Value("2025-02-01", "IGP-M", "1.06"), Value("2025-02-15", "IGP-M", "1.060"),
                    Value("2025-03-01", "IGP-M", null), Value("2025-01-01", "ORFAO", "0.123456789012"), Value("2025-01-31", "ORFAO", "0.5"), Value("2025-01-01", "SELIC", "30.5"), Value("2025-02-01", "SELIC", "29.4"), Value("2025-02-20", "SELIC", "28"),
                    Value("2025-01-01", "TJ", "100.1"), Value("2025-01-15", "TJ", "100.1"),
                    Value("2025-01-01", "XZ", "10000000000000000"), Value("2025-01-02", "XZ", "10000000000000000"),
                ];
            }
            else if (sql.Contains("rcr.tabind", StringComparison.Ordinal))
            {
                rows = new[] { "IGP-M", "SELIC", "TJ" }.Select(c => new Dictionary<string, object?> { ["CODIGO"] = c });
            }
            else if (sql.Contains("rcr.moeda", StringComparison.Ordinal))
            {
                rows =
                [
                    Currency("FF", "FRF", "M", "2001-12-31", "FRF"), Currency("IG", "IGP-M", "I", null, null), Currency("PX", "PX$", "M", null, null),
                    Currency("R", "R$", "M", null, null), Currency("UF", "UFIR", "I", null, null), Currency("US", "US$", "M", null, "USD"),
                ];
            }
            else if (sql.Contains("tc.tipo <> 'D'", StringComparison.Ordinal))
            {
                rows = [new() { ["N"] = 1m }];
            }
            else if (sql.Contains("rcr.tabval_d", StringComparison.Ordinal))
            {
                RatesSql = sql;
                rows =
                [
                    Rate(5, "R", "PX", "2025-04-09", "0.5"), Rate(6, "R", "UF", "2025-04-09", "1.0641"),
                    Rate(3, "US", "R", "2025-04-08", "5.1234567"), Rate(4, "US", "R", "2025-04-08", "5.1234567"),
                    Rate(3, "US", "R", "2025-04-09", "5.2", "BCB", "fictícia"), Rate(4, "US", "R", "2025-04-09", "5.3"),
                    Rate(3, "US", "R", "2025-04-12", ZeroRate), Rate(3, "US", "R", "2025-04-14", "5.123456789012"),
                    Rate(3, "US", "R", "2025-04-15", "100000000000000000000"),
                ];
            }

            foreach (var row in rows)
            {
                yield return row;
            }
        }

        private static Dictionary<string, object?> Value(string month, string code, string? value) =>
            new() { ["MES"] = month, ["CODIGO"] = code, ["VALOR"] = value, ["FONTE"] = null, ["OBS"] = null };

        private static Dictionary<string, object?> Currency(string code, string symbol, string type, string? end, string? integration) => new()
        {
            ["CHAVE"] = code,
            ["CODIGO"] = code,
            ["SIGLA"] = symbol,
            ["DESCRICAO"] = symbol,
            ["TIPO"] = type,
            ["ATIVO"] = "S",
            ["FIM"] = end,
            ["INTEGRACAO"] = integration,
        };

        private static Dictionary<string, object?> Rate(int table, string from, string to, string day, string value, string? source = null, string? note = null) => new()
        {
            ["CHAVE"] = $"{table}/{day}",
            ["TABELA"] = table.ToString(System.Globalization.CultureInfo.InvariantCulture),
            ["DE"] = from,
            ["PARA"] = to,
            ["DIA"] = day,
            ["VALOR"] = value,
            ["FONTE"] = source,
            ["OBS"] = note,
        };

        public Task<IReadOnlyList<LegacyTable>> ListTablesAsync(IReadOnlyCollection<string> schemas, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<long> CountAsync(LegacyTable table, CancellationToken cancellationToken) => throw new NotSupportedException();

        public IAsyncEnumerable<LegacyRow> ReadTableAsync(LegacyTable table, CancellationToken cancellationToken) => throw new NotSupportedException();
    }
}
