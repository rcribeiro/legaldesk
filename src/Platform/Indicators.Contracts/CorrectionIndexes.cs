namespace LegalDesk.Platform.Indicators.Contracts;

/// <summary>Correction Indexes (glossary; docs/specs/billing-methods-m3b.md §3.3, §3.5) and their values per month.</summary>
public interface ICorrectionIndexes
{
    /// <summary>
    /// The index <paramref name="code"/> with its values from the month before <paramref name="fromMonth"/> (accumulated and factor
    /// kinds need it) to <paramref name="toMonth"/>; null when no such index exists.
    /// </summary>
    Task<IndexSeries?> SeriesAsync(string code, DateOnly fromMonth, DateOnly toMonth, CancellationToken cancellationToken);

    /// <summary>The index <paramref name="code"/> without its values (one indexed read), or null when the Tenant has none.</summary>
    Task<CorrectionIndexRef?> FindAsync(string code, CancellationToken cancellationToken);

    /// <summary>
    /// The indexes the Pre-load brought from <paramref name="legacySource"/> (<see cref="CorrectionIndexLegacy.Sisjuri"/>), by their legacy code
    /// (SISJURI's <c>IGP-M</c> may be the Tenant's <c>IGPM</c>). Tens of rows, one query.
    /// </summary>
    Task<IReadOnlyDictionary<string, CorrectionIndexRef>> ByLegacyCodeAsync(string legacySource, CancellationToken cancellationToken);
}

/// <summary>Where a Correction Index came from in the legacy systems.</summary>
public static class CorrectionIndexLegacy
{
    /// <summary>SISJURI's <c>RCR.TABIND</c>: the legacy id is its <c>CODIGO</c>.</summary>
    public const string Sisjuri = "rcr.tabind";
}

/// <summary>A Correction Index by its code: whether it can be chosen now (active).</summary>
public sealed record CorrectionIndexRef(Guid Id, string Code, string Name, bool Active);

/// <summary>
/// How an index's stored values give a month's rate (replacing SISJURI's hard-coded codes <c>SELIC</c> and <c>TJ</c>,
/// <c>SSJR.FAT_CORRECAOINDICE</c>; docs/legacy/billing-open-points-research.md §b item 9).
/// </summary>
[System.Text.Json.Serialization.JsonConverter(typeof(System.Text.Json.Serialization.JsonStringEnumConverter<CorrectionIndexKind>))]
public enum CorrectionIndexKind
{
    /// <summary>The value is the month's % change (IPCA, INPC, IGP-M, IGP-DI as the SGS publishes them).</summary>
    MonthlyPercent,

    /// <summary>An accumulated % that decreases month by month (Receita Federal's SELIC table): month p = A(p−1) − A(p).</summary>
    AccumulatedDecreasing,

    /// <summary>An accumulated % that grows month by month (SISJURI's <c>TJ</c>): month p = A(p) − A(p−1).</summary>
    AccumulatedIncreasing,

    /// <summary>A level (a court's "Tabela Prática"): month p = (F(p) / F(p−1) − 1) × 100.</summary>
    Factor,
}

/// <summary>An index's values by month (first day of the month), and the month's rate its kind gives.</summary>
public sealed record IndexSeries(Guid Id, string Code, string Name, CorrectionIndexKind Kind, IReadOnlyDictionary<DateOnly, decimal> Values)
{
    /// <summary>The % change of <paramref name="month"/>; null when a value it needs is missing (never 0 %, unlike SISJURI).</summary>
    public decimal? MonthlyRate(DateOnly month)
    {
        var m = Month(month);
        decimal? Value(DateOnly d) => Values.TryGetValue(d, out var v) ? v : null;
        var current = Value(m);
        if (Kind == CorrectionIndexKind.MonthlyPercent)
        {
            return current;
        }

        var previous = Value(m.AddMonths(-1));
        if (current is not { } c || previous is not { } p)
        {
            return null;
        }

        return Kind switch
        {
            CorrectionIndexKind.AccumulatedDecreasing => p - c,
            CorrectionIndexKind.AccumulatedIncreasing => c - p,
            _ => p == 0m ? null : (c / p - 1m) * 100m,
        };
    }

    /// <summary>The months from <paramref name="fromMonth"/> to <paramref name="toMonth"/> whose rate is missing, in order.</summary>
    public IReadOnlyList<DateOnly> MissingMonths(DateOnly fromMonth, DateOnly toMonth)
    {
        var missing = new List<DateOnly>();
        for (var m = Month(fromMonth); m <= Month(toMonth); m = m.AddMonths(1))
        {
            if (MonthlyRate(m) is null)
            {
                missing.Add(m);
            }
        }

        return missing;
    }

    /// <summary>The first day of <paramref name="day"/>'s month: how months are keyed.</summary>
    public static DateOnly Month(DateOnly day) => new(day.Year, day.Month, 1);
}
