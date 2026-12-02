using LegalDesk.Modules.Billing.Contracts;

namespace LegalDesk.Modules.Billing.Domain;

/// <summary>What the money function needs of one stored valuation (not its trace). Read in batches by <c>IValuationReader</c>.</summary>
public sealed record ValuedEntry(Guid TimeEntryId, decimal Rate, string? Currency, decimal Value, Guid? CategoryId, Guid? InvoiceCategoryId, string Fingerprint, string? Problem)
{
    /// <summary>The entry as a line of the money function, billed as <paramref name="billedAs"/>; no currency means the arrangement's.</summary>
    /// <param name="month">The first day of the entry's month, so a Pre-bill split by month applies that month's discounts to it.</param>
    public MathTimeLine ToMathLine(Guid billedAs, string arrangementCurrency, DateOnly? month = null) =>
        new(billedAs, Rate, InvoiceCategoryId?.ToString(), Currency ?? arrangementCurrency, 1m, Value, month);
}

/// <summary>An instalment's amount (already in cents) on its Matter, and the first day of its reference month.</summary>
public sealed record InstalmentAmount(Guid MatterId, decimal Amount, DateOnly? Month = null);

/// <summary>
/// The money function's input from an arrangement's terms (spec §3.4 step 7, §3.6): one builder for emission and the Parity Run. Pure.
/// Matters in Matter code order (ties by id); the arrangement's fee discounts and each Matter's own discount (its fees coverage rows)
/// in force in each month billed. When they are the same in every month the Pre-bill takes them once, as for a single month; when they
/// differ, the Pre-bill is split by month and each month's fees take that month's discounts (owner decision 7C, spec §3.6 step 3).
/// </summary>
public static class PrebillInputBuilder
{
    /// <summary>
    /// The arrangement's fee discounts in force in each of <paramref name="months"/> (<see cref="ArrangementMath.FeesDiscounts"/>:
    /// print order, the standard one marked), every one of them in print order, and their terms.
    /// </summary>
    public static PrebillDiscounts Discounts(BillingArrangement arrangement, IReadOnlyCollection<DateOnly> months)
    {
        var byMonth = new SortedDictionary<DateOnly, IReadOnlyList<MathDiscount>>();
        foreach (var month in months)
        {
            byMonth[Months.Start(month)] = ArrangementMath.FeesDiscounts(arrangement, month);
        }

        var terms = arrangement.Discounts.ToDictionary(d => d.Id.ToString());
        var all = byMonth.Count == 1 ? byMonth.Values.First()
            : byMonth.Values.SelectMany(l => l).DistinctBy(d => d.Id).OrderBy(d => terms[d.Id].SortOrder).ThenBy(d => terms[d.Id].Id).ToList();
        return new PrebillDiscounts(all, [.. all.Select(d => terms[d.Id])], byMonth);
    }

    /// <summary>Each Matter's own discount (the percent on its fees coverage row) in force in each month billed for it.</summary>
    public static IReadOnlyDictionary<Guid, IReadOnlyDictionary<DateOnly, decimal?>> MatterDiscounts(
        BillingArrangement arrangement, IReadOnlyDictionary<Guid, HashSet<DateOnly>> monthsByMatter)
    {
        var rows = arrangement.Coverage.Where(c => c.ItemKind == ItemKind.Fees).ToList();
        var result = new Dictionary<Guid, IReadOnlyDictionary<DateOnly, decimal?>>();
        foreach (var (matterId, months) in monthsByMatter)
        {
            result[matterId] = months.ToDictionary(m => Months.Start(m), m => rows.Where(c => c.MatterId == matterId && c.Covers(m)).Select(c => c.MatterDiscountPercent).FirstOrDefault());
        }

        return result;
    }

    /// <summary>
    /// The input. Split by month only when the discounts in force (the arrangement's, or a Matter's own) differ between the months
    /// billed; otherwise one set for the whole Pre-bill, exactly as a single month computes.
    /// </summary>
    public static PrebillMathInput Build(
        BillingArrangement arrangement, PrebillDiscounts discounts, IReadOnlyDictionary<Guid, IReadOnlyDictionary<DateOnly, decimal?>> matterDiscounts,
        IReadOnlyDictionary<Guid, string> matterCodes, IReadOnlyDictionary<Guid, List<MathTimeLine>> time, IReadOnlyList<InstalmentAmount> instalments,
        IEnumerable<Guid>? otherMatters = null, IReadOnlyList<InstalmentAmount>? adjustments = null)
    {
        adjustments ??= [];
        var byMonth = discounts.ByMonth;
        var split = byMonth is { Count: > 1 }
            && (byMonth.Values.Skip(1).Any(l => !l.Select(d => (d.Id, d.Standard)).SequenceEqual(byMonth.Values.First().Select(d => (d.Id, d.Standard))))
                || matterDiscounts.Values.Any(d => d.Values.Distinct().Count() > 1));
        var matters = MattersInOrder(matterCodes, time, instalments, otherMatters?.Concat(adjustments.Select(a => a.MatterId)) ?? adjustments.Select(a => a.MatterId)).Select(m =>
        {
            var own = matterDiscounts.GetValueOrDefault(m);
            var mine = instalments.Where(i => i.MatterId == m).ToList();
            var adjusted = adjustments.Where(a => a.MatterId == m).ToList();
            return new MathMatter(
                m, matterCodes.GetValueOrDefault(m) ?? "",
                time.TryGetValue(m, out var lines) ? lines : [],
                [.. mine.Select(i => i.Amount)],
                own is { Count: > 0 } ? own.Values.First() : null,
                split ? mine.Select(i => i.Month is { } month ? Months.Start(month) : DateOnly.MinValue).ToList() : null,
                split ? own : null,
                adjusted.Count > 0 ? [.. adjusted.Select(a => a.Amount)] : null,
                split && adjusted.Count > 0 ? adjusted.Select(a => a.Month is { } month ? Months.Start(month) : DateOnly.MinValue).ToList() : null);
        }).ToList();
        return new PrebillMathInput(
            matters, discounts.Math, arrangement.PayorsInOrder().Select(p => new MathPayor(p.Id, p.Share, p.DiscountOverride)).ToList(), // a Payor's own discount replaces the arrangement's for its part (§3.6)
            DiscountsByMonth: split ? byMonth : null);
    }

    /// <summary>
    /// The same input from terms given directly: the Payors in order, the discounts in force and an invoice discount, never split by
    /// month (the legacy's terms are undated). The Pre-bill Parity Run replays a legacy pre-bill on the legacy's own terms with it
    /// (spec §7.1); emission goes through the overload above.
    /// </summary>
    public static PrebillMathInput Build(
        IReadOnlyList<MathPayor> payors, IReadOnlyList<MathDiscount> discounts, IReadOnlyDictionary<Guid, decimal?> matterDiscounts,
        IReadOnlyDictionary<Guid, string> matterCodes, IReadOnlyDictionary<Guid, List<MathTimeLine>> time, IReadOnlyList<InstalmentAmount> instalments,
        IEnumerable<Guid>? otherMatters = null, MathInvoiceDiscount? invoiceDiscount = null)
    {
        var matters = MattersInOrder(matterCodes, time, instalments, otherMatters).Select(m => new MathMatter(
            m, matterCodes.GetValueOrDefault(m) ?? "",
            time.TryGetValue(m, out var lines) ? lines : [],
            instalments.Where(i => i.MatterId == m).Select(i => i.Amount).ToList(),
            matterDiscounts.GetValueOrDefault(m))).ToList();
        return new PrebillMathInput(matters, discounts, payors, invoiceDiscount);
    }

    /// <summary>The Matters in Matter code order, ties by id.</summary>
    private static List<Guid> MattersInOrder(
        IReadOnlyDictionary<Guid, string> matterCodes, IReadOnlyDictionary<Guid, List<MathTimeLine>> time, IReadOnlyList<InstalmentAmount> instalments, IEnumerable<Guid>? otherMatters) =>
        time.Keys.Concat(instalments.Select(i => i.MatterId)).Concat(otherMatters ?? []).Distinct()
            .OrderBy(m => matterCodes.GetValueOrDefault(m) ?? "", StringComparer.Ordinal).ThenBy(m => m).ToList();
}

/// <summary>
/// The discounts a Pre-bill applies: as the money function takes them (every one in print order), the arrangement's rows they come
/// from (labels, snapshot), and those in force in each month billed.
/// </summary>
public sealed record PrebillDiscounts(IReadOnlyList<MathDiscount> Math, IReadOnlyList<ArrangementDiscount> Terms, IReadOnlyDictionary<DateOnly, IReadOnlyList<MathDiscount>>? ByMonth = null);
