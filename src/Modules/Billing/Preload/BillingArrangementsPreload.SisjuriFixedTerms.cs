using System.Globalization;
using LegalDesk.Modules.Billing.Domain;
using LegalDesk.Modules.Legal.Contracts;
using LegalDesk.Platform.Indicators.Contracts;
using LegalDesk.Platform.Migration.Contracts;

namespace LegalDesk.Modules.Billing.Preload;

/// <summary>
/// The fixed-fee terms of a SISJURI group's mother Caso (docs/specs/billing-arrangements.md §4.1, §8; billing-methods-m3b.md §6.1), for the
/// fixed, mixed and minimum-value Fee Types: currency (<c>MOEDACOND</c>, else the Caso's), base value and date, billing periodicity, reference
/// period and first due date, open-ended and "at the end of the Matter", the invoice description, and the Monetary Correction
/// (<c>TIPOCORRECAO</c> N/I/T with <c>INDICECONV</c>, <c>TABELACONV</c> and <c>PERCORRECAO</c>).
/// <list type="bullet">
/// <item>Correction terms SISJURI can't compute (an index or a table missing, here or there, no periodicity, no base date) become
/// <i>None</i> with Data Issue <c>correction-terms-incomplete</c>, never a guess; a periodicity of 1-11 months is kept with Data Issue
/// <c>correction-periodicity-under-a-year</c> (Law 10.192/2001 art. 2 §1; Domain Expert answer 1a: warn, never block).</item>
/// <item>With the correction mapped the platform computes the corrected amount itself, so the base is <c>VALORBASE</c> (a Misto allowance
/// and a Valor mínimo too): SISJURI's stored <c>VALORATUALIZADO</c> is archived, and when it differs from what the terms give at its
/// <c>DATAATUALIZACAO</c> the warning <c>correction-stale-legacy</c> shows both (billing-methods-m3b.md §6.1). Without correction the
/// value SISJURI bills, <c>nvl(VALORATUALIZADO, VALORBASE)</c>, is kept, as before.</item>
/// </list>
/// The Tenant's Correction Indexes (by SISJURI code), their values and the conversion tables are read once per run (tens of rows each).
/// </summary>
internal sealed partial class BillingArrangementsPreload
{
    private IReadOnlyDictionary<string, CorrectionIndexRef> _indexesByLegacyCode = new Dictionary<string, CorrectionIndexRef>();
    private readonly Dictionary<string, IndexSeries> _series = new(StringComparer.Ordinal);
    private readonly Dictionary<string, (string From, string To)> _conversionTables = new(StringComparer.Ordinal);

    /// <summary>The fixed-fee terms read from the mother Caso, whether its correction was mapped, and its Data Issues.</summary>
    private sealed record FixedTermsRead(FixedFeeTerms? Terms, bool Corrected, IReadOnlyList<(string Code, string Value)> Issues, string? Stale);

    /// <summary>The Tenant's indexes the Indicators Pre-load brought, their values, and <c>RCR.TABCONV</c>'s pairs: once per run.</summary>
    private async Task LoadCorrectionReferencesAsync(PreloadContext context, CancellationToken ct)
    {
        _indexesByLegacyCode = await correctionIndexes.ByLegacyCodeAsync(CorrectionIndexLegacy.Sisjuri, ct);
        foreach (var index in _indexesByLegacyCode.Values.DistinctBy(i => i.Code))
        {
            if (await correctionIndexes.SeriesAsync(index.Code, new DateOnly(1980, 1, 1), clock.Today, ct) is { } series)
            {
                _series[index.Code] = series;
            }
        }

        try
        {
            await foreach (var r in context.Source.QueryAsync("SELECT cod_conv, codigo, codigo2 FROM rcr.tabconv", ct))
            {
                if (Text(r, "COD_CONV") is { } table && Text(r, "CODIGO") is { } to && Text(r, "CODIGO2") is { } from)
                {
                    _conversionTables[Code(table)] = (from.Trim(), to.Trim()); // "1 CODIGO2 = v CODIGO" (research §b)
                }
            }
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            // No conversion tables in this legacy database: a correction by table is then incomplete (below).
        }
    }

    private FixedTermsRead FixedTermsFor(Caso c, string? feeTypeCode)
    {
        if (feeTypeCode is not ("FIXO" or "MISTO" or "MINIMO"))
        {
            return new(null, false, [], null);
        }

        var issues = new List<(string Code, string Value)>();
        var correction = FixedFeeCorrection.None;
        string? index = null;
        string? rateFrom = null, rateTo = null;
        int? periodicity = c.CorrectionMonths is >= 1m and <= 120m ? (int)c.CorrectionMonths.Value : null;
        var type = c.CorrectionType?.Trim().ToUpperInvariant();
        if (type is "I" or "T")
        {
            var missing = new List<string>();
            if (type == "I")
            {
                if (c.CorrectionIndex is not { } code || !_indexesByLegacyCode.TryGetValue(code.Trim(), out var found))
                {
                    missing.Add($"INDICECONV={c.CorrectionIndex?.Trim()}");
                }
                else
                {
                    index = found.Code;
                }

                if (periodicity is null)
                {
                    missing.Add($"PERCORRECAO={Number(c.CorrectionMonths)}");
                }
            }
            else
            {
                if (c.CorrectionTable is not { } table || !_conversionTables.TryGetValue(Code(table), out var pair)
                    || _sisjuriCurrencies.IsoFor(pair.From) is not { } from || _sisjuriCurrencies.IsoFor(pair.To) is not { } to)
                {
                    missing.Add($"TABELACONV={c.CorrectionTable?.Trim()}");
                }
                else
                {
                    (rateFrom, rateTo) = (from, to);
                }
            }

            if (c.BaseDate is null)
            {
                missing.Add("DATA_BASE=");
            }

            if (missing.Count > 0)
            {
                issues.Add((MatterPayorIssues.CorrectionTermsIncomplete, $"TIPOCORRECAO={type}; {string.Join("; ", missing)}"));
                (index, rateFrom, rateTo) = (null, null, null);
            }
            else
            {
                correction = type == "I" ? FixedFeeCorrection.Index : FixedFeeCorrection.ConversionTable;
            }
        }

        if (correction == FixedFeeCorrection.Index && periodicity is >= 1 and < 12)
        {
            issues.Add((MatterPayorIssues.CorrectionPeriodicityUnderAYear, $"PERCORRECAO={periodicity}"));
        }

        var corrected = correction != FixedFeeCorrection.None;
        var baseValue = corrected ? c.Base : c.UpdatedBase is > 0m ? c.UpdatedBase : c.Base;
        var description = string.IsNullOrWhiteSpace(c.FixedDescription) ? null : c.FixedDescription.Trim();
        var terms = new FixedFeeTerms
        {
            Currency = _sisjuriCurrencies.IsoFor(c.FixedCurrency) ?? _sisjuriCurrencies.IsoFor(c.Currency),
            BaseValue = baseValue is > 0m ? decimal.Round(baseValue.Value, 2) : null,
            BaseDate = c.BaseDate,
            PeriodicityMonths = c.FixedMonths is >= 1m and <= 120m ? (int)c.FixedMonths.Value : null,
            ReferenceStart = c.ReferenceStart,
            ReferenceEnd = c.ReferenceEnd,
            FirstDueDate = c.FirstDue,
            Correction = correction,
            CorrectionIndex = correction == FixedFeeCorrection.Index ? index : null,
            CorrectionPeriodicityMonths = corrected ? periodicity : null,
            CorrectionRateFrom = correction == FixedFeeCorrection.ConversionTable ? rateFrom : null,
            CorrectionRateTo = correction == FixedFeeCorrection.ConversionTable ? rateTo : null,
            OpenEnded = c.OpenEnded,
            BillAtMatterEnd = c.AtMatterEnd,
            Description = description is null ? null : description[..Math.Min(description.Length, FixedFeeTerms.DescriptionMaxLength)],
        };

        return new(terms, corrected, issues, correction == FixedFeeCorrection.Index ? Stale(c, index!, periodicity) : null);
    }

    /// <summary>
    /// SISJURI's stored corrected value against what the terms give at its update date (<c>correction-stale-legacy</c>): both values, or
    /// null when they agree, nothing is stored, or a month it needs has no value (nothing to compare).
    /// </summary>
    private string? Stale(Caso c, string index, int? periodicity)
    {
        if (c.UpdatedBase is not > 0m || c.UpdatedOn is not { } on || c.BaseDate is not { } baseDate || c.Base is not { } value
            || !_series.TryGetValue(index, out var series) || Correction.Apply(value, baseDate, on, periodicity, series).Trace is not { } trace)
        {
            return null;
        }

        var legacy = decimal.Round(c.UpdatedBase.Value, 2);
        return legacy == trace.Corrected ? null
            : string.Create(CultureInfo.InvariantCulture, $"VALORATUALIZADO={legacy} em {on:yyyy-MM-dd}; pelas condições={trace.Corrected}");
    }

    private static string Number(decimal? value) => value?.ToString(CultureInfo.InvariantCulture) ?? "";
}
