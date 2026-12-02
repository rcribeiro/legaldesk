using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using LegalDesk.Platform.DataIssues.Contracts;
using LegalDesk.Platform.Indicators.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Platform.Indicators.Application;

/// <summary>
/// The Indicators' Data Issue codes (ADR-0028; docs/specs/billing-methods-m3b.md §6.1): currencies, Exchange Rates and Correction
/// Indexes migrated with imperfect legacy data. A currency is keyed by its code, so its issues hang on <see cref="CurrencyRecordId"/>.
/// </summary>
internal static class IndicatorsDataIssues
{
    public const string Currency = "currency";
    public const string ExchangeRate = "exchange-rate";
    public const string Index = "correction-index";

    /// <summary>No ISO 4217 code could be found for a legacy currency: created with its legacy code; PTAX can't import it.</summary>
    public const string IsoUnknown = "currency-iso-unknown";

    /// <summary>Legacy rates of zero or below (on the pair's currency): not stored; the legacy value lists the days.</summary>
    public const string RateNotPositive = "exchange-rate-not-positive";

    /// <summary>Two legacy tables of one pair with different rates on a day: the lowest table's is stored, the other is the legacy value.</summary>
    public const string RateConflict = "exchange-rate-conflict";

    /// <summary>A legacy rate with more than 10 decimal places, rounded half away from zero; the legacy value is the raw one.</summary>
    public const string RateRounded = "exchange-rate-rounded";

    /// <summary>Legacy months without a value (SISJURI read them as 0 %): not stored, so emission raises <c>missing-correction-index</c>.</summary>
    public const string ValueMissing = "index-value-missing";

    /// <summary>Legacy months whose value differs from the Banco Central's: the legacy value is kept, both in the legacy value.</summary>
    public const string ValueDiffers = "index-value-differs";

    /// <summary>Legacy values with more than 10 decimal places, rounded half away from zero.</summary>
    public const string ValueRounded = "index-value-rounded";

    /// <summary>
    /// Informational: two or more legacy rows of a monthly-% index in one month, compounded into the month's value as SISJURI applies
    /// them (<c>RCR.FN_IGPM</c>); the rows and the result are the legacy value.
    /// </summary>
    public const string ValueConflict = "correction-index-conflict";

    /// <summary>Two different legacy levels of an accumulated or factor index in one month: the first day's is kept, both are the legacy value.</summary>
    public const string ValueKeptFirst = "correction-index-kept-first";

    /// <summary>A legacy index value beyond <c>numeric(28,10)</c>: not stored, kept in the Legacy Archive.</summary>
    public const string ValueOutOfRange = "index-value-out-of-range";

    /// <summary>Legacy rates beyond <c>numeric(28,10)</c> (on the pair's currency): not stored, kept in the Legacy Archive.</summary>
    public const string RateOutOfRange = "exchange-rate-out-of-range";

    public static readonly IReadOnlySet<string> CurrencyCodes = new HashSet<string>(StringComparer.Ordinal) { IsoUnknown, RateNotPositive, RateOutOfRange };

    public static readonly IReadOnlySet<string> RateCodes = new HashSet<string>(StringComparer.Ordinal) { RateConflict, RateRounded };

    public static readonly IReadOnlySet<string> IndexCodes = new HashSet<string>(StringComparer.Ordinal) { ValueMissing, ValueDiffers, ValueRounded, ValueConflict, ValueKeptFirst, ValueOutOfRange };

    /// <summary>
    /// The record id of a currency in Data Issues: a currency's key is its code, so the id is derived from it (SHA-256 of the code,
    /// as a version-8 UUID). Stable across runs and instances.
    /// </summary>
    public static Guid CurrencyRecordId(string code)
    {
        Span<byte> hash = stackalloc byte[32];
        SHA256.HashData(Encoding.UTF8.GetBytes("indicators.currency:" + code), hash);
        var bytes = hash[..16];
        bytes[6] = (byte)((bytes[6] & 0x0F) | 0x80); // version 8 (custom), RFC 9562
        bytes[8] = (byte)((bytes[8] & 0x3F) | 0x80); // variant
        return new Guid(bytes, bigEndian: true);
    }
}

/// <summary>Labels of currencies, Exchange Rates and Correction Indexes in the Data Issues list (the Indicators screens link them once they ship).</summary>
internal sealed class IndicatorsDataIssueRecords(IndicatorsDbContext db) : IDataIssueRecords
{
    public IReadOnlyCollection<string> Entities { get; } = [IndicatorsDataIssues.Currency, IndicatorsDataIssues.ExchangeRate, IndicatorsDataIssues.Index];

    public async Task<IReadOnlyDictionary<Guid, DataIssueRecord>> DescribeAsync(string entity, IReadOnlyCollection<Guid> recordIds, CancellationToken ct)
    {
        var result = new Dictionary<Guid, DataIssueRecord>();
        switch (entity)
        {
            case IndicatorsDataIssues.Currency:
                // A Tenant has tens of currencies: their ids are computed from the codes.
                foreach (var c in await db.Currencies.AsNoTracking().Select(c => new { c.Code, c.Name }).ToListAsync(ct))
                {
                    var id = IndicatorsDataIssues.CurrencyRecordId(c.Code);
                    if (recordIds.Contains(id))
                    {
                        result[id] = new($"{c.Code} · {c.Name}", null);
                    }
                }

                break;
            case IndicatorsDataIssues.ExchangeRate:
                foreach (var chunk in recordIds.Chunk(500))
                {
                    foreach (var r in await db.ExchangeRates.AsNoTracking().Where(r => chunk.Contains(r.Id))
                        .Select(r => new { r.Id, r.FromCurrency, r.ToCurrency, r.RateDate }).ToListAsync(ct))
                    {
                        result[r.Id] = new($"{r.FromCurrency} → {r.ToCurrency} · {r.RateDate.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)}", null);
                    }
                }

                break;
            case IndicatorsDataIssues.Index:
                foreach (var chunk in recordIds.Chunk(500))
                {
                    foreach (var i in await db.CorrectionIndexes.AsNoTracking().Where(i => chunk.Contains(i.Id)).Select(i => new { i.Id, i.Code, i.Name }).ToListAsync(ct))
                    {
                        result[i.Id] = new(i.Code == i.Name ? i.Code : $"{i.Code} · {i.Name}", null);
                    }
                }

                break;
        }

        return result;
    }

    /// <summary>Indicators keep no count of their issues: their lists are short and have no "with issues" filter.</summary>
    public Task OpenIssuesChangedAsync(string entity, IReadOnlyDictionary<Guid, int> openIssues, CancellationToken ct) => Task.CompletedTask;
}
