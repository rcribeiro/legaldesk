using System.Globalization;
using LegalDesk.Platform.Calendar.Contracts;
using LegalDesk.Platform.Configuration.Contracts;
using LegalDesk.Platform.Indicators.Contracts;
using LegalDesk.Platform.Indicators.Domain;
using LegalDesk.Platform.Indicators.Infrastructure;
using LegalDesk.Platform.Jobs.Contracts;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace LegalDesk.Platform.Indicators.Application;

/// <summary>What one import added or changed.</summary>
public sealed record ImportResult(int RatesAdded, int ValuesAdded, int ValuesChanged, IReadOnlyList<string> Failed);

/// <summary>
/// Imports the current Tenant's PTAX rates (its active currencies with an ISO code, against BRL) and the SGS values of its
/// imported indices (spec §3.5). Idempotent: a day or month already there is skipped; an SGS revision of a month it imported
/// replaces it (with a history row), never a value the Tenant typed or the Pre-load brought. A source that fails is named in
/// the result and logged; the other sources still import, and emission raises <c>missing-exchange-rate</c> /
/// <c>missing-correction-index</c> rather than guessing. Offline installations: <see cref="BcbOptions.Enabled"/> off does nothing;
/// left on without internet, each call times out after 30 s and, after <see cref="OfflineAfter"/> failures in a row, the run stops
/// calling (the rest is reported as <c>skipped</c>), so a run never spends more than about a minute; the next try is the job's
/// next interval (6 hours), which is the back-off.
/// </summary>
internal sealed partial class IndicatorsImport(
    IndicatorsDbContext db, BcbClient bcb, BcbOptions options, ITenantSettings settings, IBusinessDays businessDays, TimeProvider clock,
    ILogger<IndicatorsImport> logger)
{
    /// <summary>The first import of a currency or index reaches this far back.</summary>
    public const int PtaxFirstDays = 60;
    public const int SgsMonths = 24;

    /// <summary>Failed calls in a row after which a run assumes the Banco Central is unreachable and stops calling.</summary>
    public const int OfflineAfter = 2;

    public async Task<ImportResult> RunAsync(string by, bool fresh, CancellationToken cancellationToken)
    {
        if (!options.Enabled)
        {
            return new(0, 0, 0, []);
        }

        var failed = new List<string>();
        var inARow = 0;
        bool Offline() => inARow >= OfflineAfter;
        var today = (await businessDays.GetAsync(cancellationToken)).DayOf(clock.GetUtcNow());
        var now = clock.GetUtcNow();
        var ratesAdded = 0;
        if ((await settings.GetAsync(cancellationToken)).Boolean(IndicatorsSettings.ImportPtax))
        {
            var currencies = await db.Currencies.AsNoTracking().Where(c => c.Active && c.IsoCode != null).OrderBy(c => c.Code).ToListAsync(cancellationToken);
            var real = currencies.Where(c => c.IsoCode == "BRL").OrderBy(c => c.Code == "BRL" ? 0 : 1).FirstOrDefault();
            foreach (var currency in real is null ? Enumerable.Empty<Currency>() : currencies.Where(c => c.IsoCode != "BRL"))
            {
                var last = await db.ExchangeRates.AsNoTracking()
                    .Where(r => r.FromCurrency == currency.Code && r.ToCurrency == real!.Code && r.Source == ExchangeRateSource.Ptax)
                    .MaxAsync(r => (DateOnly?)r.RateDate, cancellationToken);
                var from = last?.AddDays(1) ?? today.AddDays(-PtaxFirstDays);
                if (from > today)
                {
                    continue;
                }

                if (Offline())
                {
                    failed.Add($"skipped:ptax:{currency.IsoCode}");
                    continue;
                }

                try
                {
                    foreach (var rate in (await bcb.PtaxAsync(currency.IsoCode!, from, today, fresh, cancellationToken)).Where(r => r.Day >= from && r.Day <= today))
                    {
                        db.ExchangeRates.Add(ExchangeRate.Create(currency.Code, real!.Code, rate.Day, decimal.Round(rate.Sell, ExchangeRate.RateScale),
                            ExchangeRateSource.Ptax, rate.Bulletin, null, by, now));
                        ratesAdded++;
                    }

                    inARow = 0;
                }
                catch (Exception e) when (e is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException)
                {
                    failed.Add($"ptax:{currency.IsoCode}");
                    inARow++;
                    LogFailed(e, "PTAX", currency.IsoCode!);
                }
            }
        }

        var (added, changed) = (0, 0);
        var indexes = await db.CorrectionIndexes.AsNoTracking()
            .Where(i => i.Active && i.Source == IndexSource.BcbSgs && i.SeriesCode != null).OrderBy(i => i.Code).ToListAsync(cancellationToken);
        var since = IndexSeries.Month(today).AddMonths(-SgsMonths);
        foreach (var index in indexes)
        {
            if (Offline())
            {
                failed.Add($"skipped:sgs:{index.Code}");
                continue;
            }

            try
            {
                var fetched = await bcb.SgsAsync(index.SeriesCode!.Value, since, today, fresh, cancellationToken);
                var stored = await db.CorrectionIndexValues.Where(v => v.IndexId == index.Id && v.Month >= since).ToDictionaryAsync(v => v.Month, cancellationToken);
                foreach (var value in fetched)
                {
                    var rounded = decimal.Round(value.Value, 10);
                    if (!stored.TryGetValue(value.Month, out var row))
                    {
                        db.CorrectionIndexValues.Add(CorrectionIndexValue.Create(index.Id, value.Month, rounded, "sgs", null, by, now));
                        added++;
                    }
                    else if (row.Origin == "sgs" && row.Value != rounded)
                    {
                        db.Changes.Add(IndicatorChange.Of("index-value", $"{index.Code} {value.Month:yyyy-MM}", Text(row.Value), Text(rounded), by, now));
                        row.Change(rounded, "sgs", null, by, now);
                        changed++;
                    }
                }

                inARow = 0;
            }
            catch (Exception e) when (e is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException)
            {
                failed.Add($"sgs:{index.Code}");
                inARow++;
                LogFailed(e, "SGS", index.Code);
            }
        }

        if (ratesAdded + added + changed > 0)
        {
            db.Changes.Add(IndicatorChange.Of("import", "BCB", null, $"+{ratesAdded} rates, +{added} values, {changed} revised", by, now));
            await IndicatorChanges.SaveAsync(db, cancellationToken);
        }

        return new(ratesAdded, added, changed, failed);
    }

    private static string Text(decimal value) => value.ToString(CultureInfo.InvariantCulture);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Indicators import: {Source} failed for {Code}")]
    private partial void LogFailed(Exception error, string source, string code);
}

/// <summary>The nightly import for every Tenant (the worker's periodic loop; every 6 hours, idempotent).</summary>
internal sealed class IndicatorsImportJob(IndicatorsImport import) : IPeriodicJob
{
    public string Name => "indicators-import";

    public TimeSpan Interval => TimeSpan.FromHours(6);

    public Task RunAsync(CancellationToken cancellationToken) => import.RunAsync("system", fresh: false, cancellationToken);
}
