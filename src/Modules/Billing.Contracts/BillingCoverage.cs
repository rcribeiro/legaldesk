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
}

/// <summary>Which arrangement bills this kind of item of this Matter on this day.</summary>
public sealed record CoverageQuestion(Guid MatterId, ItemKind Kind, DateOnly Day);

/// <summary>An arrangement as other modules see it.</summary>
public sealed record CoveringArrangement(Guid Id, string Code, string Name, bool Active);
