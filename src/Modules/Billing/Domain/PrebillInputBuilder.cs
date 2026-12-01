using LegalDesk.Modules.Billing.Contracts;

namespace LegalDesk.Modules.Billing.Domain;

/// <summary>What the money function needs of one stored valuation (not its trace). Read in batches by <c>IValuationReader</c>.</summary>
public sealed record ValuedEntry(Guid TimeEntryId, decimal Rate, string? Currency, decimal Value, Guid? CategoryId, Guid? InvoiceCategoryId, string Fingerprint, string? Problem)
{
    /// <summary>The entry as a line of the money function, billed as <paramref name="billedAs"/>; no currency means the arrangement's.</summary>
    public MathTimeLine ToMathLine(Guid billedAs, string arrangementCurrency) =>
        new(billedAs, Rate, InvoiceCategoryId?.ToString(), Currency ?? arrangementCurrency, 1m, Value);
}

/// <summary>An instalment's amount (already in cents) on its Matter.</summary>
public sealed record InstalmentAmount(Guid MatterId, decimal Amount);

/// <summary>
/// The money function's input from an arrangement's terms (spec §3.4 step 7, §3.6): one builder for emission and the Parity Run. Pure.
/// Matters in Matter code order (ties by id); each Matter's discount percent from its fees coverage row covering the batch date; the
/// arrangement's fee discounts in effect in the period, the first one standard when it is a percentage over every Matter.
/// </summary>
public static class PrebillInputBuilder
{
    /// <summary>The arrangement's fee discounts in effect between <paramref name="feesFrom"/> (null: the batch month) and <paramref name="feesTo"/>, in order.</summary>
    public static IReadOnlyList<ArrangementDiscount> Discounts(BillingArrangement arrangement, DateOnly? feesFrom, DateOnly feesTo)
    {
        var last = Months.Start(feesTo);
        var first = Months.Start(feesFrom ?? feesTo);
        return [.. arrangement.Discounts
            .Where(d => d.AppliesToFees && (d.FromMonth is not { } f || f <= last) && (d.ToMonth is not { } t || t >= first))
            .OrderBy(d => d.SortOrder)];
    }

    public static PrebillMathInput Build(
        BillingArrangement arrangement, IReadOnlyList<ArrangementDiscount> discounts, DateOnly feesTo, IReadOnlyDictionary<Guid, string> matterCodes,
        IReadOnlyDictionary<Guid, List<MathTimeLine>> time, IReadOnlyList<InstalmentAmount> instalments, IEnumerable<Guid>? otherMatters = null)
    {
        var feeRows = arrangement.Coverage.Where(c => c.ItemKind == ItemKind.Fees).ToList();
        var matterIds = time.Keys.Concat(instalments.Select(i => i.MatterId)).Concat(otherMatters ?? []).Distinct()
            .OrderBy(m => matterCodes.GetValueOrDefault(m) ?? "", StringComparer.Ordinal).ThenBy(m => m).ToList();
        var matters = matterIds.Select(m => new MathMatter(
            m, matterCodes.GetValueOrDefault(m) ?? "",
            time.TryGetValue(m, out var lines) ? lines : [],
            instalments.Where(i => i.MatterId == m).Select(i => i.Amount).ToList(),
            feeRows.Where(c => c.MatterId == m && c.Covers(feesTo)).Select(c => c.MatterDiscountPercent).FirstOrDefault())).ToList();
        var standard = discounts.FirstOrDefault() is { Kind: DiscountKind.Percentage, MatterIds: null } head
            && head == arrangement.Discounts.OrderBy(d => d.SortOrder).FirstOrDefault() ? head.Id : (Guid?)null;
        return new PrebillMathInput(
            matters,
            discounts.Select(d => new MathDiscount(d.Id.ToString(), d.Kind, d.Value, d.Base, d.MatterIds, d.Id == standard)).ToList(),
            arrangement.Payors.Select(p => new MathPayor(p.Id, p.Share)).ToList());
    }
}
