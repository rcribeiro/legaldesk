namespace LegalDesk.Modules.Billing.Contracts;

/// <summary>
/// The kinds of billable items Billing Coverage routes (ADR-0045 §2). Declared in this order on purpose: screens and lists
/// show them so.
/// </summary>
[System.Text.Json.Serialization.JsonConverter(typeof(System.Text.Json.Serialization.JsonStringEnumConverter<ItemKind>))]
public enum ItemKind
{
    /// <summary>Time Entries and what the Fee Type computes from or instead of them (fixed fees, caps, minimums).</summary>
    Fees,

    /// <summary>Flat-fee services (tabelado).</summary>
    Services,

    Expenses,

    /// <summary>From the Matter's success-fee conditions.</summary>
    SuccessFees,
}

/// <summary>
/// Routing (ADR-0045 §2): which Billing Arrangement bills an item. Other modules ask it, for example to show a Matter's
/// unbilled items "not covered by any Billing Arrangement", or to check a Time Entry's codes against the arrangement that bills it.
/// </summary>
public interface IBillingCoverage
{
    /// <summary>
    /// The arrangement whose coverage of the Matter and kind includes the month of <paramref name="day"/> (a Time Entry's day, an
    /// expense's date); null when none does, and then the item is not billed.
    /// </summary>
    Task<CoveringArrangement?> ArrangementForAsync(Guid matterId, ItemKind kind, DateOnly day, CancellationToken cancellationToken);

    /// <summary>The same for many items at once (a Pre-bill's, a report's), in one query per 500 Matters.</summary>
    Task<IReadOnlyDictionary<CoverageQuestion, CoveringArrangement?>> ArrangementsForAsync(IReadOnlyCollection<CoverageQuestion> items, CancellationToken cancellationToken);

    /// <summary>
    /// For each of these Matters, the arrangements that bill any of its kinds in the month of <paramref name="day"/>, with the kinds
    /// each bills, in the order of <see cref="ItemKind"/> (the Matters list's column, a page or an export batch at once: one query
    /// per 500 Matters). A Matter no arrangement covers that month is left out.
    /// </summary>
    Task<IReadOnlyDictionary<Guid, IReadOnlyList<MatterArrangement>>> ArrangementsOfMattersAsync(
        IReadOnlyCollection<Guid> matterIds, DateOnly day, CancellationToken cancellationToken);

    /// <summary>
    /// The Matters that these arrangements bill (any kind) in the month of <paramref name="day"/>, at most <paramref name="limit"/>
    /// plus one, so the caller can tell when there are more (the Matters list's filter).
    /// </summary>
    Task<IReadOnlyList<Guid>> MattersCoveredByAsync(IReadOnlyCollection<Guid> arrangementIds, DateOnly day, int limit, CancellationToken cancellationToken);
}

/// <summary>An arrangement that bills a Matter, with the kinds of its items it bills.</summary>
public sealed record MatterArrangement(Guid Id, string Code, string Name, bool Active, IReadOnlyList<ItemKind> Kinds);

/// <summary>Which arrangement bills this kind of item of this Matter on this day.</summary>
public sealed record CoverageQuestion(Guid MatterId, ItemKind Kind, DateOnly Day);

/// <summary>An arrangement as other modules see it.</summary>
public sealed record CoveringArrangement(Guid Id, string Code, string Name, bool Active);
