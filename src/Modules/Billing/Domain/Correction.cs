using LegalDesk.Platform.Indicators.Contracts;

namespace LegalDesk.Modules.Billing.Domain;

/// <summary>One month a Monetary Correction used: the month whose index value it took (first day) and that month's % change.</summary>
public sealed record CorrectionMonth(DateOnly Month, decimal Rate);

/// <summary>
/// How a fixed amount was corrected (docs/specs/billing-methods-m3b.md §3.3), kept on the line that bills it ("Memória da correção"):
/// the kind, the index or rate pair, the base and its month, the target month, the periodicity, the months used with their values, the
/// factor (10 decimals) and the corrected amount (cents), both in <see cref="Currency"/>, the fixed fee's (before any conversion).
/// </summary>
public sealed record CorrectionTrace(
    string Kind, string? Index, decimal Base, DateOnly BaseMonth, DateOnly TargetMonth, int? PeriodicityMonths, IReadOnlyList<CorrectionMonth> Months,
    decimal Factor, decimal Corrected, decimal? RateAtBase = null, decimal? RateAtTarget = null)
{
    /// <summary>The currency of <see cref="Base"/> and <see cref="Corrected"/>: the fixed fee's.</summary>
    public string? Currency { get; init; }
}

/// <summary>What a correction found: the trace, or the months whose value is missing (never 0 %, unlike SISJURI).</summary>
public sealed record CorrectionResult(CorrectionTrace? Trace, IReadOnlyList<DateOnly> MissingMonths)
{
    public bool Missing => Trace is null;
}

/// <summary>
/// Monetary Correction of a fixed amount (glossary; docs/specs/billing-methods-m3b.md §3.3), reproducing SISJURI's
/// <c>SSJR.FAT_CORRECAOINDICE</c>: for each month <i>m</i> after the base month up to the target month the running factor is multiplied by
/// (1 + r(m − 1) / 100), r the index's rate of the <b>previous</b> month; the amount changes only in anniversary months (the base month
/// plus a multiple of the periodicity), where the running factor is captured; the result is base × the last captured factor. Days are
/// ignored; negative rates reduce the amount; no rounding inside (one <see cref="Money.Round"/> on the result). Pure, decimal only.
/// Tested by <c>tests/conformance/correction.json</c>.
/// </summary>
public static class Correction
{
    public const string IndexKind = "index";
    public const string RateKind = "conversionTable";

    /// <summary>
    /// The first day of the last anniversary month at or before <paramref name="targetMonth"/>, or null when none has come yet (or the
    /// periodicity is null or 0: never corrected).
    /// </summary>
    public static DateOnly? LastAnniversary(DateOnly baseMonth, DateOnly targetMonth, int? periodicityMonths)
    {
        if (periodicityMonths is not > 0 || IndexSeries.Month(targetMonth) <= IndexSeries.Month(baseMonth))
        {
            return null;
        }

        var b = IndexSeries.Month(baseMonth);
        var t = IndexSeries.Month(targetMonth);
        var months = (t.Year - b.Year) * 12 + t.Month - b.Month;
        var n = months / periodicityMonths.Value;
        return n == 0 ? null : b.AddMonths(n * periodicityMonths.Value);
    }

    /// <summary>
    /// The months whose value a correction to <paramref name="targetMonth"/> needs (from the base month to the month before the last
    /// anniversary); empty when nothing is corrected yet.
    /// </summary>
    public static (DateOnly From, DateOnly To)? NeededMonths(DateOnly baseMonth, DateOnly targetMonth, int? periodicityMonths) =>
        LastAnniversary(baseMonth, targetMonth, periodicityMonths) is { } last ? (IndexSeries.Month(baseMonth), last.AddMonths(-1)) : null;

    /// <summary>
    /// <paramref name="baseAmount"/> corrected by <paramref name="series"/> from <paramref name="baseMonth"/> to <paramref name="targetMonth"/>;
    /// the months used are the months whose values were multiplied (the month before each corrected month). A month the correction needs
    /// without a value makes the result missing, listing those months.
    /// </summary>
    public static CorrectionResult Apply(decimal baseAmount, DateOnly baseMonth, DateOnly targetMonth, int? periodicityMonths, IndexSeries series)
    {
        ArgumentNullException.ThrowIfNull(series);
        var b = IndexSeries.Month(baseMonth);
        var t = IndexSeries.Month(targetMonth);
        var used = new List<CorrectionMonth>();
        var factor = 1m;
        if (LastAnniversary(b, t, periodicityMonths) is { } last)
        {
            var missing = series.MissingMonths(b, last.AddMonths(-1));
            if (missing.Count > 0)
            {
                return new CorrectionResult(null, missing);
            }

            for (var m = b.AddMonths(1); m <= last; m = m.AddMonths(1))
            {
                var rate = series.MonthlyRate(m.AddMonths(-1))!.Value;
                factor *= 1m + (rate / 100m);
                used.Add(new CorrectionMonth(m.AddMonths(-1), rate));
            }
        }

        var corrected = Money.Round(baseAmount * factor);
        return new CorrectionResult(
            new CorrectionTrace(IndexKind, series.Code, baseAmount, b, t, periodicityMonths, used, PrebillConversion.Factor(factor), corrected), []);
    }

    /// <summary>
    /// Correction by an Exchange Rate pair (SISJURI <c>SSJR.FAT_CORRECAOTABCONV</c>): base × rate at the target / rate at the base, each the
    /// rate of the day before its date (exact days, no periodicity).
    /// </summary>
    public static CorrectionTrace ApplyRate(decimal baseAmount, DateOnly baseDate, DateOnly targetDate, string pair, decimal rateAtBase, decimal rateAtTarget)
    {
        if (rateAtBase <= 0m)
        {
            throw new ArgumentOutOfRangeException(nameof(rateAtBase), "A rate is above zero.");
        }

        var factor = rateAtTarget / rateAtBase;
        return new CorrectionTrace(RateKind, pair, baseAmount, baseDate, targetDate, null, [], PrebillConversion.Factor(factor), Money.Round(baseAmount * factor), rateAtBase, rateAtTarget);
    }
}
