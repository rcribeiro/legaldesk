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
/// and a Valor mínimo too): SISJURI's stored <c>VALORATUALIZADO</c> is archived, and when it differs from what the terms give at SISJURI's
/// target (the latest pending instalment's end, else the batch's hours end, else <c>DATAREFFIM</c>; <c>DATAATUALIZACAO</c> is only a
/// <c>SYSDATE</c> stamp) the warning <c>correction-stale-legacy</c> shows both (billing-methods-m3b.md §6.1). Without correction the
/// value SISJURI bills, <c>nvl(VALORATUALIZADO, VALORBASE)</c>, is kept, as before.</item>
/// </list>
/// The Tenant's Correction Indexes (by SISJURI code), their values and the conversion tables are read once per run (tens of rows each).
/// </summary>
internal sealed partial class BillingArrangementsPreload
{
    private IReadOnlyDictionary<string, CorrectionIndexRef> _indexesByLegacyCode = new Dictionary<string, CorrectionIndexRef>();
    private readonly Dictionary<string, IndexSeries> _series = new(StringComparer.Ordinal);
    private readonly Dictionary<string, (string From, string To, string Kind)> _conversionTables = new(StringComparer.Ordinal);
    private readonly Dictionary<string, DateOnly> _pendingInstalmentEnd = new(StringComparer.Ordinal);

    /// <summary>The fixed-fee terms read from the mother Caso, whether its correction was mapped, and its Data Issues.</summary>
    private sealed record FixedTermsRead(FixedFeeTerms? Terms, bool Corrected, IReadOnlyList<(string Code, string Value)> Issues, string? Stale);

    /// <summary>
    /// The Tenant's indexes the Indicators Pre-load brought (on a Readiness Scan, which writes nothing, the codes it will bring: <c>RCR.TABIND</c>
    /// and <c>RCR.TABIND_M</c>), their values, <c>RCR.TABCONV</c>'s pairs, and the latest reference end of each Caso's pending instalments
    /// (SISJURI's correction target, below): once per run, each table probed first like the other optional ones.
    /// </summary>
    private async Task LoadCorrectionReferencesAsync(PreloadContext context, CancellationToken ct)
    {
        if (context.DryRun)
        {
            var codes = new Dictionary<string, CorrectionIndexRef>(StringComparer.Ordinal);
            foreach (var sql in (string[])["SELECT codigo FROM rcr.tabind", "SELECT DISTINCT codigo FROM rcr.tabind_m"])
            {
                if (await TableReadableAsync(context, $"{sql} WHERE 1 = 0", ct))
                {
                    await foreach (var r in context.Source.QueryAsync(sql, ct))
                    {
                        if (Text(r, "CODIGO")?.Trim() is { Length: > 0 } code)
                        {
                            codes.TryAdd(code, new CorrectionIndexRef(Guid.Empty, code, code, Active: true));
                        }
                    }
                }
            }

            _indexesByLegacyCode = codes;
        }
        else
        {
            _indexesByLegacyCode = await correctionIndexes.ByLegacyCodeAsync(CorrectionIndexLegacy.Sisjuri, ct);
            foreach (var index in _indexesByLegacyCode.Values.DistinctBy(i => i.Code))
            {
                if (await correctionIndexes.SeriesAsync(index.Code, new DateOnly(1980, 1, 1), clock.Today, ct) is { } series)
                {
                    _series[index.Code] = series;
                }
            }
        }

        if (await TableReadableAsync(context, "SELECT cod_conv, codigo, codigo2, tipo FROM rcr.tabconv WHERE 1 = 0", ct))
        {
            await foreach (var r in context.Source.QueryAsync("SELECT cod_conv, codigo, codigo2, tipo FROM rcr.tabconv", ct))
            {
                if (Text(r, "COD_CONV") is { } table && Text(r, "CODIGO") is { } to && Text(r, "CODIGO2") is { } from)
                {
                    _conversionTables[Code(table)] = (from.Trim(), to.Trim(), Text(r, "TIPO")?.Trim().ToUpperInvariant() ?? ""); // "1 CODIGO2 = v CODIGO" (research §b)
                }
            }
        }

        const string pending = """
            SELECT cod_cliente, pasta, TO_CHAR(MAX(datafinal), 'YYYY-MM-DD') AS fim FROM ssjr.fat_condvencimentos WHERE situacao = 'N' GROUP BY cod_cliente, pasta
            """;
        if (!context.DryRun && await TableReadableAsync(context, "SELECT cod_cliente, pasta, datafinal, situacao FROM ssjr.fat_condvencimentos WHERE 1 = 0", ct))
        {
            await foreach (var r in context.Source.QueryAsync(pending, ct))
            {
                if (Text(r, "COD_CLIENTE") is { } client && Text(r, "PASTA") is { } pasta && Text(r, "FIM") is { } end)
                {
                    _pendingInstalmentEnd[CasoKey(client, pasta)] = DateOnly.ParseExact(end.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture);
                }
            }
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
                // Only a daily table (TIPO D) is a rate the platform has per day; any other is incomplete, never read as daily.
                if (c.CorrectionTable is not { } table || !_conversionTables.TryGetValue(Code(table), out var pair)
                    || _sisjuriCurrencies.IsoFor(pair.From) is not { } from || _sisjuriCurrencies.IsoFor(pair.To) is not { } to)
                {
                    missing.Add($"TABELACONV={c.CorrectionTable?.Trim()}");
                }
                else if (pair.Kind != "D")
                {
                    missing.Add($"TABELACONV={c.CorrectionTable.Trim()} (TIPO={pair.Kind})");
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

        // Terms the arrangement can't hold as they are: left blank (or the description's first 200 characters kept), with a Data Issue.
        var invalid = new List<string>();
        if (c.FixedMonths is { } months && months is not (>= 1m and <= 120m))
        {
            invalid.Add($"PERCOBFIXO={Number(months)}");
        }

        if (baseValue is <= 0m)
        {
            invalid.Add($"{(corrected || c.UpdatedBase is not > 0m ? "VALORBASE" : "VALORATUALIZADO")}={Number(baseValue)}");
        }

        if (description is { Length: > FixedFeeTerms.DescriptionMaxLength })
        {
            invalid.Add(string.Create(CultureInfo.InvariantCulture, $"DESCRICAORELAT: {description.Length} > {FixedFeeTerms.DescriptionMaxLength}"));
        }

        if (invalid.Count > 0)
        {
            issues.Add((MatterPayorIssues.FixedTermsInvalid, string.Join("; ", invalid)));
        }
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
            Description = description is null ? null : description[..Math.Min(description.Length, FixedFeeTerms.DescriptionMaxLength)].TrimEnd(),
        };

        // SISJURI writes VALORATUALIZADO on the Caso only with TPCOBHORA and TPCOBFIXO = S, a Misto or a Valor mínimo (ATU:11086-11087).
        var stale = correction == FixedFeeCorrection.Index && c.Hourly && c.Fixed ? Stale(c, index!, periodicity) : null;
        return new(terms, corrected, issues, stale);
    }

    /// <summary>
    /// SISJURI's stored corrected value against what the terms give at SISJURI's own target (<c>correction-stale-legacy</c>): both values, or
    /// null when they agree, nothing is stored, or a month it needs has no value (nothing to compare). <c>FAT_CORRECAOCASOMISTO</c> (ATU:11089-11103)
    /// corrects to the latest reference end of the Caso's pending instalments, else to the pre-bill batch's hours end (not stored; usually the
    /// month before the run that stamped <c>DATAATUALIZACAO</c>, or that month), else <c>DATAREFFIM</c>; so without pending instalments any of
    /// those months that gives the stored value agrees.
    /// </summary>
    private string? Stale(Caso c, string index, int? periodicity) =>
        c.UpdatedBase is > 0m && c.BaseDate is { } baseDate && c.Base is { } value && _series.TryGetValue(index, out var series)
            ? StaleCorrection(c.UpdatedBase.Value, value, baseDate, CorrectionTargets(c.UpdatedOn, c.ReferenceEnd, _pendingInstalmentEnd.TryGetValue(c.Key, out var end) ? end : null),
                periodicity, series)
            : null;

    /// <summary>
    /// The months SISJURI may have corrected a Caso to: the latest reference end of its pending instalments when it has any, else the
    /// month before <c>DATAATUALIZACAO</c> or that month (the batch's hours end) or <c>DATAREFFIM</c>.
    /// </summary>
    internal static IReadOnlyList<DateOnly> CorrectionTargets(DateOnly? updatedOn, DateOnly? referenceEnd, DateOnly? pendingInstalmentEnd) =>
        pendingInstalmentEnd is { } pending ? [pending] : [.. new[] { updatedOn?.AddMonths(-1), updatedOn, referenceEnd }.OfType<DateOnly>().Distinct()];

    /// <summary>
    /// The stored value against the terms at each target: null when one gives it (or none can be computed: a month has no value), else
    /// both values at the first target that computes.
    /// </summary>
    internal static string? StaleCorrection(decimal stored, decimal baseValue, DateOnly baseDate, IReadOnlyList<DateOnly> targets, int? periodicity, IndexSeries series)
    {
        var legacy = decimal.Round(stored, 2);
        (DateOnly On, decimal Corrected)? first = null;
        foreach (var target in targets)
        {
            if (Correction.Apply(baseValue, baseDate, target, periodicity, series).Trace is not { } trace)
            {
                continue;
            }

            if (trace.Corrected == legacy)
            {
                return null;
            }

            first ??= (target, trace.Corrected);
        }

        return first is not { } f ? null
            : string.Create(CultureInfo.InvariantCulture, $"VALORATUALIZADO={legacy}; pelas condições={f.Corrected} em {f.On:yyyy-MM}");
    }

    private static string Number(decimal? value) => value?.ToString(CultureInfo.InvariantCulture) ?? "";
}
