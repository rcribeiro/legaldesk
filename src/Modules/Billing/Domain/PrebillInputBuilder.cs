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
/// arrangement's fee discounts in force in the months billed.
/// </summary>
public static class PrebillInputBuilder
{
    /// <summary>
    /// The arrangement's fee discounts in force in every one of <paramref name="months"/> (<see cref="ArrangementMath.FeesDiscounts"/>:
    /// print order, the standard one marked) and their terms; null when they differ between those months (the Pre-bill is not built:
    /// one month's discounts never apply to another month's work).
    /// </summary>
    public static PrebillDiscounts? Discounts(BillingArrangement arrangement, IReadOnlyCollection<DateOnly> months)
    {
        IReadOnlyList<MathDiscount>? first = null;
        foreach (var month in months.Order())
        {
            var inForce = ArrangementMath.FeesDiscounts(arrangement, month);
            if (first is null)
            {
                first = inForce;
            }
            else if (!inForce.Select(d => (d.Id, d.Standard)).SequenceEqual(first.Select(d => (d.Id, d.Standard))))
            {
                return null;
            }
        }

        first ??= [];
        var terms = arrangement.Discounts.ToDictionary(d => d.Id.ToString());
        return new PrebillDiscounts(first, [.. first.Select(d => terms[d.Id])]);
    }

    public static PrebillMathInput Build(
        BillingArrangement arrangement, PrebillDiscounts discounts, DateOnly feesTo, IReadOnlyDictionary<Guid, string> matterCodes,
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
        return new PrebillMathInput(matters, discounts.Math, arrangement.Payors.Select(p => new MathPayor(p.Id, p.Share, p.DiscountOverride)).ToList()); // a Payor's own discount replaces the arrangement's for its part (§3.6)
    }
}

/// <summary>The discounts a Pre-bill applies: as the money function takes them, and the arrangement's rows they come from (labels, snapshot).</summary>
public sealed record PrebillDiscounts(IReadOnlyList<MathDiscount> Math, IReadOnlyList<ArrangementDiscount> Terms);
