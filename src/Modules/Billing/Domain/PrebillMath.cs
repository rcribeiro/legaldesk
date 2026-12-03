namespace LegalDesk.Modules.Billing.Domain;

/// <summary>
/// Spreads an amount over parts in proportion to their bases, to the cent, so the parts always add up to the amount
/// (ADR-0055 §4; spec prebill-emission.md §3.6). One routine for every spread: fixed discounts over Matters, amounts over
/// Payors, later amounts over e-billing lines. Each part is <see cref="Money.Round"/>ed; the remainder (positive or negative)
/// goes back cent by cent, largest base first, ties to the earliest part (product owner decision 35, ADR-0045 §5; extended to
/// Payors by ADR-0055), never taking a part past zero.
/// </summary>
public static class Allocation
{
    /// <param name="amount">In cents (two decimals).</param>
    /// <param name="bases">Each part's base, already in the Pre-bill currency, in the order that breaks ties (lowest Matter code, first Payor).</param>
    /// <remarks>
    /// Each part is first <see cref="Money.Round"/>ed; the remainder is then given back cent by cent, to the parts in order of
    /// largest base (ties to the earliest), so a one-cent remainder goes whole to the largest part (decision 35) and no part
    /// ever crosses zero: a positive amount never has a negative part, and the other way round.
    /// </remarks>
    public static decimal[] Spread(decimal amount, IReadOnlyList<decimal> bases)
    {
        var parts = new decimal[bases.Count];
        if (parts.Length == 0)
        {
            return parts;
        }

        // Cents only: an amount with more decimals would leave a remainder no number of cents can give back.
        amount = Money.Round(amount);

        var total = 0m;
        foreach (var b in bases)
        {
            total += b;
        }

        if (total == 0m)
        {
            // Nothing to be proportional to: the whole amount goes to the earliest part.
            parts[0] = amount;
            return parts;
        }

        var sum = 0m;
        for (var i = 0; i < parts.Length; i++)
        {
            parts[i] = Money.Round(amount * bases[i] / total);
            sum += parts[i];
        }

        var remainder = amount - sum;
        if (remainder == 0m)
        {
            return parts;
        }

        // Largest base first, ties to the earliest part.
        var order = new int[parts.Length];
        for (var i = 0; i < order.Length; i++)
        {
            order[i] = i;
        }

        Array.Sort(order, (a, b) => bases[b] != bases[a] ? bases[b].CompareTo(bases[a]) : a.CompareTo(b));
        var cent = remainder > 0 ? 0.01m : -0.01m;
        var sign = Math.Sign(amount);
        while (remainder != 0m)
        {
            var moved = false;
            foreach (var i in order)
            {
                if (remainder == 0m)
                {
                    break;
                }

                // Never take a part past zero.
                if (Math.Sign(parts[i] + cent) == -sign && parts[i] + cent != 0m)
                {
                    continue;
                }

                parts[i] += cent;
                remainder -= cent;
                moved = true;
            }

            if (!moved)
            {
                parts[order[0]] += remainder; // unreachable for consistent input; keeps the sum exact
                break;
            }
        }

        return parts;
    }
}

/// <summary>How a discount is given (spec billing-arrangements.md §3).</summary>
[System.Text.Json.Serialization.JsonConverter(typeof(System.Text.Json.Serialization.JsonStringEnumConverter<DiscountKind>))]
public enum DiscountKind
{
    Percentage,
    FixedAmount,
}

/// <summary>What a percentage discount is computed on: the fees before discounts (SISJURI's default) or after the discounts above it.</summary>
[System.Text.Json.Serialization.JsonConverter(typeof(System.Text.Json.Serialization.JsonStringEnumConverter<DiscountBase>))]
public enum DiscountBase
{
    Gross,
    AfterAbove,
}

/// <summary>Where a discount line comes from (prebill-emission.md §3.1, <c>prebill_discount.source</c>).</summary>
[System.Text.Json.Serialization.JsonConverter(typeof(System.Text.Json.Serialization.JsonStringEnumConverter<DiscountSource>))]
public enum DiscountSource
{
    /// <summary>One of the arrangement's discounts.</summary>
    Arrangement,

    /// <summary>A coverage row's Matter discount, replacing the standard discount for that Matter.</summary>
    Matter,

    /// <summary>A Payor's own discount, replacing the arrangement's percentage discounts on its share.</summary>
    Payor,

    /// <summary>The discount a reviewer types on the Pre-bill (Pre-bill review; the Parity Run replays SISJURI's).</summary>
    Invoice,
}

/// <summary>A valued Time Entry line, as the money function needs it (prebill-emission.md §3.1).</summary>
/// <param name="Value">The valuation's value in the Rate Table currency (raw or two decimals, per the Tenant's rounding mode).</param>
/// <param name="Factor">Conversion to the Pre-bill currency; 1 when the currencies are the same.</param>
/// <param name="Month">The first day of the entry's month: when the Pre-bill is split by month, that month's discounts apply to it (§3.6).</param>
public sealed record MathTimeLine(Guid BilledAs, decimal Rate, string? InvoiceCategory, string RateCurrency, decimal Factor, decimal Value, DateOnly? Month = null)
{
    /// <summary>
    /// A Minimum Period's first day: its time is rounded apart from other periods', so each period's hours are exactly what its
    /// minimum was compared with (billing-methods-m3.md §3.3). Null for every other line (rounding as before).
    /// </summary>
    public DateOnly? RoundingPeriod { get; init; }

    /// <summary>
    /// How many Time Entries this line stands for: 1 for an entry; a stored rounding group's count when the line is that group's exact
    /// sum (docs/specs/prebill-review.md §3.8.1). Only <see cref="RoundingGroup.Lines"/> reads it: the amounts are the same, because a
    /// group is rounded once from the exact sum of its values whichever way the sum was taken.
    /// </summary>
    public int Count { get; init; } = 1;
}

/// <summary>A Matter of the Pre-bill with its fees: valued time and fixed-fee instalments (already in cents).</summary>
/// <param name="MatterDiscountPercent">The coverage row's Matter discount, replacing the standard discount for this Matter (when not split by month).</param>
/// <param name="InstalmentMonths">Each instalment's reference month, in the order of <paramref name="Instalments"/>; null when undated.</param>
/// <param name="MatterDiscountByMonth">When split by month: the Matter discount in force in each month (a missing month or null: none).</param>
/// <param name="Adjustments">Step 2's amounts (billing-methods-m3.md §3.3): what takes a Minimum Period's hours to what it bills, in cents,
/// signed; fees like the time, so the discounts apply to them.</param>
/// <param name="AdjustmentMonths">Each adjustment's month (its period's first), in the order of <paramref name="Adjustments"/>, when split.</param>
public sealed record MathMatter(
    Guid MatterId, string Code, IReadOnlyList<MathTimeLine> Time, IReadOnlyList<decimal> Instalments, decimal? MatterDiscountPercent = null,
    IReadOnlyList<DateOnly>? InstalmentMonths = null, IReadOnlyDictionary<DateOnly, decimal?>? MatterDiscountByMonth = null,
    IReadOnlyList<decimal>? Adjustments = null, IReadOnlyList<DateOnly>? AdjustmentMonths = null);

/// <summary>A discount in force for the period, in the arrangement's order (spec billing-arrangements.md §3).</summary>
/// <param name="Value">A percentage (two decimals; negative is a surcharge) or an amount in the Pre-bill currency.</param>
/// <param name="Matters">The Matters it applies to; null for all.</param>
/// <param name="Standard">The standard discount (a percentage on fees for all Matters): a Matter discount replaces it.</param>
public sealed record MathDiscount(string Id, DiscountKind Kind, decimal Value, DiscountBase Base = DiscountBase.Gross, IReadOnlyCollection<Guid>? Matters = null, bool Standard = false);

/// <summary>A Payor in the arrangement's order, its share (two decimals; all add up to 100) and its own discount (%), if any.</summary>
public sealed record MathPayor(Guid PayorId, decimal Share, decimal? DiscountPercent = null);

/// <summary>A discount typed by a reviewer: an amount, or a percentage of the fees; replacing the percentage discounts or added to them.</summary>
public sealed record MathInvoiceDiscount(DiscountKind Kind, decimal Value, bool Replace = true);

/// <param name="Discounts">The discounts in force, in print order. When <paramref name="DiscountsByMonth"/> is given, every discount of any
/// month, in print order (it numbers the lines); every item then has a month.</param>
/// <param name="DiscountsByMonth">Null: one set of discounts for the whole Pre-bill. Given: the Pre-bill is split by month (owner decision
/// 7C): each Matter's fees are split by the month of their items and each month takes the discounts in force in it (spec §3.6 step 3).</param>
/// <param name="Cap">An hourly arrangement's caps (billing-methods-m3.md §3.4-3.5); null without caps.</param>
public sealed record PrebillMathInput(
    IReadOnlyList<MathMatter> Matters, IReadOnlyList<MathDiscount> Discounts, IReadOnlyList<MathPayor> Payors, MathInvoiceDiscount? InvoiceDiscount = null,
    IReadOnlyDictionary<DateOnly, IReadOnlyList<MathDiscount>>? DiscountsByMonth = null, MathCap? Cap = null);

/// <summary>
/// An hourly arrangement's caps as emission finds them (billing-methods-m3.md §3.4-3.5), in the Pre-bill's currency (a cap in another
/// currency never reaches the money function: <c>missing-exchange-rate</c>). Amounts in cents.
/// </summary>
/// <param name="InvoiceCap">The per-invoice cap (SISJURI <c>VALORLIMITEFAT</c>); null without one.</param>
/// <param name="Carried">The Carried Balance before this Pre-bill: what earlier Pre-bills cut above the per-invoice cap.</param>
/// <param name="Remaining">What is left of the overall cap (SISJURI <c>RCR.LIMITE</c>); null without an overall cap; 0,00 or less: exhausted.</param>
/// <param name="BillWhenExhausted">Tenant Setting <c>billing.billWhenCapExhausted</c> (SISJURI <c>EMIPREFATLIMTOTALEXCEDIDO</c>): an exhausted
/// overall cap still yields a Pre-bill, its fees cut to 0,00, instead of the Billing Issue <c>cap-exhausted</c>.</param>
public sealed record MathCap(decimal? InvoiceCap, decimal Carried, decimal? Remaining, bool BillWhenExhausted);

/// <summary>What a cap line does to a Matter's fees (billing-methods-m3.md §3.4-3.5); the Pre-bill line kinds of the same names.</summary>
[System.Text.Json.Serialization.JsonConverter(typeof(System.Text.Json.Serialization.JsonStringEnumConverter<CapLineKind>))]
public enum CapLineKind
{
    /// <summary>"Excedente do limite por fatura": the fees above the per-invoice cap, carried to later Pre-bills (negative).</summary>
    InvoiceCapExcess,

    /// <summary>"Saldo de faturas anteriores": drawn from the Carried Balance up to the per-invoice cap (positive).</summary>
    CarriedBalanceDraw,

    /// <summary>"Excedente do limite do contrato": the fees above what is left of the overall cap (negative).</summary>
    OverallCapExcess,
}

/// <summary>One cap amount on one Matter (in cents, signed).</summary>
public sealed record CapLine(Guid MatterId, CapLineKind Kind, decimal Amount);

/// <summary>
/// What the caps did (billing-methods-m3.md §3.4-3.5): the fees before them and what the Pre-bill bills after them; what it reserves of
/// the overall cap, adds to the Carried Balance and draws from it (all ≥ 0; the Cap Ledger writes the draw as a negative row); the lines,
/// per kind in Matter order.
/// </summary>
public sealed record CapOutcome(decimal Fees, decimal Billed, decimal Reserve, decimal Carry, decimal Draw, IReadOnlyList<CapLine> Lines);

/// <summary>Time of one Matter billed as one Professional at one rate, Category, currency and factor: rounded once (SISJURI's rounding group).</summary>
public sealed record RoundingGroup(Guid MatterId, Guid BilledAs, decimal Rate, string? InvoiceCategory, string RateCurrency, decimal Factor, int Lines, decimal Amount);

/// <param name="Caps">What the caps added to (draw) or took from (cuts) the Matter's fees; part of <paramref name="Gross"/>.</param>
public sealed record MatterAmounts(Guid MatterId, decimal Time, decimal Instalments, decimal Gross, decimal Discounts, decimal Net, decimal Adjustments = 0m, decimal Caps = 0m);

/// <param name="DiscountId">The arrangement discount's id (null for Matter, Payor and invoice discounts).</param>
/// <param name="PayorId">Null when the line applies to every Payor of the Matter.</param>
/// <param name="Percent">The percentage when the line is one; null for amounts.</param>
/// <param name="Base">What the percentage was taken on, or the base the amount was spread by.</param>
/// <param name="Month">The month whose fees the line discounts, when the Pre-bill is split by month; null otherwise.</param>
public sealed record DiscountLine(Guid MatterId, Guid? PayorId, DiscountSource Source, string? DiscountId, DiscountKind Kind, decimal? Percent, decimal Base, decimal Amount, int Order, DateOnly? Month = null);

public sealed record PayorAmount(Guid PayorId, Guid MatterId, decimal Gross, decimal Discounts, decimal Net);

/// <summary>One Matter split over the Payors in their order: gross and Matter-wide discount parts, and the lines with what is left of each.</summary>
public sealed record PayorSplit(decimal[] Gross, decimal[] Discounts, IReadOnlyList<DiscountLine> KeptLines);

public sealed record PrebillTotals(decimal Gross, decimal Discounts, decimal Net);

/// <summary>A problem the function detects; the emission turns it into a Billing Issue (prebill-emission.md §3.9).</summary>
/// <param name="Detail">Per Matter or Payor: the discounts, the amount they apply to and the excess.</param>
public sealed record MathIssue(string Code, Guid? MatterId, Guid? PayorId, decimal Discounts, decimal Amount);

/// <param name="Cap">What the caps did; null when the input had none.</param>
public sealed record PrebillMathResult(
    IReadOnlyList<RoundingGroup> Groups, IReadOnlyList<MatterAmounts> Matters, IReadOnlyList<DiscountLine> Discounts, IReadOnlyList<PayorAmount> Payors,
    PrebillTotals Totals, IReadOnlyList<MathIssue> Issues, CapOutcome? Cap = null);

/// <summary>
/// The one money function of a Pre-bill (ADR-0055 §4; spec prebill-emission.md §3.6): pure, decimal only, no I/O, no clock.
/// Emission, the Pre-bill review's recomputation, Check only and the Pre-bill Parity Run all call it. Amounts are rounded
/// with <see cref="Money.Round"/> only per rounding group, per discount per Matter (and month) and per spread part; every total is a
/// sum of rounded amounts. Tested by <c>tests/conformance/prebill-math.json</c>.
/// </summary>
public static class PrebillMath
{
    /// <summary>Stored on each Pre-bill (<c>engineVersion</c>): a change to the arithmetic is a new version. 2: dated discounts per month; 3: converted inputs (billing-methods-m3b.md §3.4).</summary>
    public const string Version = "prebill-math/3";

    public const string DiscountsExceedAmount = "discounts-exceed-amount";

    /// <summary>The overall cap is used up and the Tenant doesn't bill an exhausted cap at 0,00 (billing-methods-m3.md §3.4, §3.7).</summary>
    public const string CapExhausted = "cap-exhausted";

    /// <summary>The one "month" of a Pre-bill not split by month (an undated item of a split one is an error); sorts before every month.</summary>
    private static readonly DateOnly Undated = DateOnly.MinValue;

    private readonly record struct GroupKey(Guid MatterId, Guid BilledAs, decimal Rate, string? InvoiceCategory, string RateCurrency, decimal Factor, DateOnly? Period);

    public static PrebillMathResult Compute(PrebillMathInput input)
    {
        ArgumentNullException.ThrowIfNull(input);
        var matters = input.Matters;
        var byMonth = input.DiscountsByMonth;
        var split = byMonth is not null;
        var groups = new List<RoundingGroup>();
        var gross = new decimal[matters.Count];
        var amounts = new MatterAmounts[matters.Count];

        // Per Matter, its months (one undated "month" when not split) and each month's share of the Matter's gross.
        var months = new DateOnly[matters.Count][];
        var monthBase = new decimal[matters.Count][];
        var monthTaken = new decimal[matters.Count][];
        var firstMonth = split && byMonth!.Count > 0 ? byMonth.Keys.Min() : Undated;

        // 1. Rounding groups: Round(Σ values × factor) per Matter, billed-as, rate, invoice Category, currency and factor
        // (SISJURI SSJR.FAT_VW_FATURAMENTO_TS_RESADVG, 00 - Atualizacao.sql:2243-2254). Instalments are already in cents.
        // Split by month, the groups are the same (so are the time amounts); each group's rounded amount is then spread over its
        // months by their exact sums, so the months of a Matter add up to its gross to the cent.
        for (var m = 0; m < matters.Count; m++)
        {
            var matter = matters[m];
            var sums = new Dictionary<GroupKey, (decimal Sum, int Lines)>();
            var keys = new List<GroupKey>();
            var monthSums = split ? new Dictionary<(GroupKey, DateOnly), decimal>() : null;
            var seen = split ? new SortedSet<DateOnly>() : null;
            foreach (var line in matter.Time)
            {
                var key = new GroupKey(matter.MatterId, line.BilledAs, line.Rate, line.InvoiceCategory, line.RateCurrency, line.Factor, line.RoundingPeriod);
                if (!sums.TryGetValue(key, out var acc))
                {
                    keys.Add(key);
                }

                sums[key] = (acc.Sum + line.Value, acc.Lines + line.Count);
                if (split)
                {
                    var month = line.Month ?? Undated;
                    seen!.Add(month);
                    monthSums![(key, month)] = monthSums.GetValueOrDefault((key, month)) + line.Value;
                }
            }

            var time = 0m;
            var groupAmounts = new decimal[keys.Count];
            for (var k = 0; k < keys.Count; k++)
            {
                var key = keys[k];
                var (sum, count) = sums[key];
                var amount = Money.Round(sum * key.Factor);
                groups.Add(new RoundingGroup(key.MatterId, key.BilledAs, key.Rate, key.InvoiceCategory, key.RateCurrency, key.Factor, count, amount));
                groupAmounts[k] = amount;
                time += amount;
            }

            var instalments = 0m;
            for (var i = 0; i < matter.Instalments.Count; i++)
            {
                instalments += matter.Instalments[i];
                if (split)
                {
                    seen!.Add(InstalmentMonth(matter, i));
                }
            }

            // 2. The minimum's adjustments (billing-methods-m3.md §3.3): already in cents, part of the fees the discounts apply to.
            var adjustments = 0m;
            var adjustmentList = matter.Adjustments ?? [];
            for (var i = 0; i < adjustmentList.Count; i++)
            {
                adjustments += adjustmentList[i];
                if (split)
                {
                    seen!.Add(AdjustmentMonth(matter, i));
                }
            }

            gross[m] = time + instalments + adjustments;
            amounts[m] = new MatterAmounts(matter.MatterId, time, instalments, gross[m], 0m, 0m, adjustments);
            if (!split)
            {
                months[m] = [Undated];
                monthBase[m] = [gross[m]];
            }
            else
            {
                months[m] = seen!.Count > 0 ? seen.ToArray() : new[] { firstMonth };
                var bases = new decimal[months[m].Length];
                for (var k = 0; k < keys.Count; k++)
                {
                    var weights = new decimal[bases.Length];
                    for (var b = 0; b < bases.Length; b++)
                    {
                        weights[b] = monthSums!.GetValueOrDefault((keys[k], months[m][b]));
                    }

                    var parts = Allocation.Spread(groupAmounts[k], weights);
                    for (var b = 0; b < bases.Length; b++)
                    {
                        bases[b] += parts[b];
                    }
                }

                for (var i = 0; i < matter.Instalments.Count; i++)
                {
                    bases[Array.IndexOf(months[m], InstalmentMonth(matter, i))] += matter.Instalments[i];
                }

                for (var i = 0; i < adjustmentList.Count; i++)
                {
                    bases[Array.IndexOf(months[m], AdjustmentMonth(matter, i))] += adjustmentList[i];
                }

                monthBase[m] = bases;
            }

            monthTaken[m] = new decimal[months[m].Length];
        }

        // Split by month, every item has a month with its discounts: never one month's discounts for undated work.
        IReadOnlyList<MathDiscount> ListFor(DateOnly month) =>
            !split ? input.Discounts
            : month == Undated ? throw new ArgumentException("An item without a month in a Pre-bill split by month.", nameof(input))
            : byMonth!.TryGetValue(month, out var list) ? list
            : throw new ArgumentException($"No discounts given for {month:yyyy-MM}.", nameof(input));

        decimal? OwnFor(MathMatter matter, DateOnly month) =>
            split && month != Undated && matter.MatterDiscountByMonth is { } own ? own.GetValueOrDefault(month) : matter.MatterDiscountPercent;

        DateOnly? MonthOf(DateOnly month) => split && month != Undated ? month : null;

        // 2. The caps (billing-methods-m3.md §3.4-3.5), on the rounded fees, before the discounts (so they apply to the billed fees, as
        //    SISJURI takes descontoexcedido before DESCPADRAO, OBJ:12929-12965); the minimum's adjustments are in the gross above.
        var capIssues = new List<MathIssue>();
        var cap = input.Cap is { } capTerms ? Caps(capTerms, matters, gross, monthBase, amounts, capIssues) : null;

        var lines = new List<DiscountLine>();
        var taken = new decimal[matters.Count]; // discounts so far per Matter
        var order = 0;
        var invoice = input.InvoiceDiscount;
        var replacePercentages = invoice is { Replace: true };

        // 3 and 4. The arrangement's discounts, in its order: percentages per Matter (and month), fixed amounts spread over the
        // Matters by the base of the months they are in force in, then over those months.
        foreach (var discount in input.Discounts)
        {
            order++;
            if (discount.Kind == DiscountKind.Percentage)
            {
                if (replacePercentages)
                {
                    continue;
                }

                for (var m = 0; m < matters.Count; m++)
                {
                    if (discount.Matters is not null && !discount.Matters.Contains(matters[m].MatterId))
                    {
                        continue;
                    }

                    for (var b = 0; b < months[m].Length; b++)
                    {
                        if (Find(ListFor(months[m][b]), discount.Id) is not { } inForce)
                        {
                            continue;
                        }

                        var source = DiscountSource.Arrangement;
                        var percent = inForce.Value;
                        if (inForce.Standard && OwnFor(matters[m], months[m][b]) is { } own)
                        {
                            source = DiscountSource.Matter;
                            percent = own;
                        }

                        var @base = inForce.Base == DiscountBase.Gross ? monthBase[m][b] : monthBase[m][b] - monthTaken[m][b];
                        var amount = Money.Round(@base * percent / 100m);
                        if (amount != 0m)
                        {
                            lines.Add(new DiscountLine(matters[m].MatterId, null, source, source == DiscountSource.Arrangement ? discount.Id : null, DiscountKind.Percentage, percent, @base, amount, order, MonthOf(months[m][b])));
                            monthTaken[m][b] += amount;
                            taken[m] += amount;
                        }
                    }
                }
            }
            else
            {
                var applies = new List<int>();
                var bases = new List<decimal>();
                for (var m = 0; m < matters.Count; m++)
                {
                    if (discount.Matters is not null && !discount.Matters.Contains(matters[m].MatterId))
                    {
                        continue;
                    }

                    var matterBase = 0m;
                    var inForce = false;
                    for (var b = 0; b < months[m].Length; b++)
                    {
                        if (Find(ListFor(months[m][b]), discount.Id) is not null)
                        {
                            inForce = true;
                            matterBase += discount.Base == DiscountBase.Gross ? monthBase[m][b] : monthBase[m][b] - monthTaken[m][b];
                        }
                    }

                    if (inForce)
                    {
                        applies.Add(m);
                        bases.Add(matterBase);
                    }
                }

                var parts = Allocation.Spread(discount.Value, bases);
                for (var k = 0; k < applies.Count; k++)
                {
                    var m = applies[k];
                    var inMonths = new List<int>();
                    var monthBases = new List<decimal>();
                    for (var b = 0; b < months[m].Length; b++)
                    {
                        if (Find(ListFor(months[m][b]), discount.Id) is not null)
                        {
                            inMonths.Add(b);
                            monthBases.Add(discount.Base == DiscountBase.Gross ? monthBase[m][b] : monthBase[m][b] - monthTaken[m][b]);
                        }
                    }

                    var monthParts = Allocation.Spread(parts[k], monthBases); // one month: the Matter's part itself
                    for (var j = 0; j < inMonths.Count; j++)
                    {
                        if (monthParts[j] != 0m)
                        {
                            var b = inMonths[j];
                            lines.Add(new DiscountLine(matters[m].MatterId, null, DiscountSource.Arrangement, discount.Id, DiscountKind.FixedAmount, null, monthBases[j], monthParts[j], order, MonthOf(months[m][b])));
                            monthTaken[m][b] += monthParts[j];
                            taken[m] += monthParts[j];
                        }
                    }
                }
            }
        }

        // A Matter discount in a month with no standard discount still applies, as its own line on that month's fees.
        // Whether some month has no standard discount, over the Pre-bill's months (not its Matters'), so the lines' print order is the
        // same when a section is recomputed alone (prebill-review §3.8.2). Every month of a Matter is one of them.
        var withoutStandard = matters.Count > 0 && (split ? byMonth!.Values.Any(l => !l.Any(d => d.Standard)) : !input.Discounts.Any(d => d.Standard));

        if (!replacePercentages && withoutStandard)
        {
            order++;
            for (var m = 0; m < matters.Count; m++)
            {
                for (var b = 0; b < months[m].Length; b++)
                {
                    if (!ListFor(months[m][b]).Any(d => d.Standard) && OwnFor(matters[m], months[m][b]) is { } own
                        && Money.Round(monthBase[m][b] * own / 100m) is var amount && amount != 0m)
                    {
                        lines.Add(new DiscountLine(matters[m].MatterId, null, DiscountSource.Matter, null, DiscountKind.Percentage, own, monthBase[m][b], amount, order, MonthOf(months[m][b])));
                        monthTaken[m][b] += amount;
                        taken[m] += amount;
                    }
                }
            }
        }

        // 6. The reviewer's invoice discount, spread over the Matters by their fees (SISJURI replaces, OBJ:13192-13216).
        if (invoice is not null)
        {
            order++;
            var totalGross = gross.Sum();
            var value = invoice.Kind == DiscountKind.Percentage ? Money.Round(totalGross * invoice.Value / 100m) : invoice.Value;
            var parts = Allocation.Spread(value, gross);
            for (var m = 0; m < matters.Count; m++)
            {
                if (parts[m] != 0m)
                {
                    lines.Add(new DiscountLine(matters[m].MatterId, null, DiscountSource.Invoice, null, invoice.Kind, invoice.Kind == DiscountKind.Percentage ? invoice.Value : null, gross[m], parts[m], order));
                    taken[m] += parts[m];
                }
            }
        }

        // Payor split: gross and every Matter-wide line by share (Σ Payors = Matter, to the cent). A Payor with its own discount
        // gets Round(its gross × its %) instead of its part of the percentage lines (ADR-0045 §4, billing-arrangements.md §3 step 5);
        // split by month, its gross is spread over the Matter's months and each month gets its own line.
        var payors = input.Payors;
        var payorRows = new List<PayorAmount>();
        var finalLines = new List<DiscountLine>();
        var ownDiscount = !replacePercentages && payors.Any(p => p.DiscountPercent is not null);
        var payorOrder = order + 1;
        var linesByMatter = lines.ToLookup(l => l.MatterId);
        for (var m = 0; m < matters.Count; m++)
        {
            var matterId = matters[m].MatterId;
            var payorSplit = SplitSection(gross[m], linesByMatter[matterId], payors, ownDiscount);
            var grossParts = payorSplit.Gross;
            var payorDiscounts = payorSplit.Discounts;
            finalLines.AddRange(payorSplit.KeptLines);

            if (ownDiscount)
            {
                for (var p = 0; p < payors.Count; p++)
                {
                    if (payors[p].DiscountPercent is not { } percent)
                    {
                        continue;
                    }

                    var monthParts = Allocation.Spread(grossParts[p], monthBase[m]); // one month: the Payor's gross itself
                    for (var b = 0; b < monthParts.Length; b++)
                    {
                        if (Money.Round(monthParts[b] * percent / 100m) is var amount && amount != 0m)
                        {
                            finalLines.Add(new DiscountLine(matterId, payors[p].PayorId, DiscountSource.Payor, null, DiscountKind.Percentage, percent, monthParts[b], amount, payorOrder, MonthOf(months[m][b])));
                            payorDiscounts[p] += amount;
                        }
                    }
                }
            }

            var matterDiscounts = 0m;
            for (var p = 0; p < payors.Count; p++)
            {
                payorRows.Add(new PayorAmount(payors[p].PayorId, matterId, grossParts[p], payorDiscounts[p], grossParts[p] - payorDiscounts[p]));
                matterDiscounts += payorDiscounts[p];
            }

            if (payors.Count == 0)
            {
                matterDiscounts = linesByMatter[matterId].Sum(l => l.Amount);
            }

            amounts[m] = amounts[m] with { Discounts = matterDiscounts, Net = gross[m] - matterDiscounts };
        }

        if (payors.Count == 0)
        {
            finalLines = lines;
        }

        // 5. Discounts never exceed the amount they apply to: per Matter, per Payor and in total (billing-arrangements.md §3 step 8).
        var issues = new List<MathIssue>(capIssues);
        foreach (var a in amounts.Where(a => a.Discounts > a.Gross))
        {
            issues.Add(new MathIssue(DiscountsExceedAmount, a.MatterId, null, a.Discounts, a.Gross));
        }

        foreach (var r in payorRows.Where(r => r.Discounts > r.Gross && amounts.All(a => a.MatterId != r.MatterId || a.Discounts <= a.Gross)))
        {
            issues.Add(new MathIssue(DiscountsExceedAmount, r.MatterId, r.PayorId, r.Discounts, r.Gross));
        }

        var totalGrossAll = amounts.Sum(a => a.Gross);
        var totalDiscounts = amounts.Sum(a => a.Discounts);
        if (totalDiscounts > totalGrossAll && issues.Count == 0)
        {
            issues.Add(new MathIssue(DiscountsExceedAmount, null, null, totalDiscounts, totalGrossAll));
        }

        // 7. Totals: sums of the rounded amounts, never rounded again. Lines in print order, then Matter, month and Payor.
        var matterIndex = new Dictionary<Guid, int>();
        for (var m = 0; m < matters.Count; m++)
        {
            matterIndex.TryAdd(matters[m].MatterId, m);
        }

        var payorIndex = new Dictionary<Guid, int>();
        for (var p = 0; p < payors.Count; p++)
        {
            payorIndex.TryAdd(payors[p].PayorId, p);
        }

        return new PrebillMathResult(groups, amounts,
            finalLines.OrderBy(l => l.Order).ThenBy(l => matterIndex.GetValueOrDefault(l.MatterId, int.MaxValue)).ThenBy(l => l.Month ?? Undated)
                .ThenBy(l => l.PayorId is { } p ? payorIndex.GetValueOrDefault(p, int.MaxValue) : -1).ToList(),
            payorRows, new PrebillTotals(totalGrossAll, totalDiscounts, totalGrossAll - totalDiscounts), issues, cap);
    }

    /// <summary>
    /// One Matter's gross and Matter-wide discount lines split over the Payors by share, each with the leftover-cent rule inside the
    /// Matter (Σ Payors = Matter, to the cent). With <paramref name="ownDiscount"/>, a Payor with its own discount takes no part of the
    /// percentage lines (but invoice ones): its own discount replaces them, added by the caller. <see cref="PrebillMathResult"/> keeps
    /// each line with what is left of it (<see cref="PayorSplit.KeptLines"/>). Emission and the Pre-bill page's Payor views run this
    /// same function (docs/specs/prebill-review.md §3.8.1: Payor × Matter amounts are computed on read for the page asked).
    /// </summary>
    public static PayorSplit SplitSection(decimal gross, IEnumerable<DiscountLine> matterLines, IReadOnlyList<MathPayor> payors, bool ownDiscount)
    {
        var shares = payors.Select(p => p.Share).ToList();
        var grossParts = Allocation.Spread(gross, shares);
        var payorDiscounts = new decimal[payors.Count];
        var keptLines = new List<DiscountLine>();
        foreach (var line in matterLines)
        {
            var parts = Allocation.Spread(line.Amount, shares);
            var kept = line.Amount;
            for (var p = 0; p < payors.Count; p++)
            {
                if (ReplacedByOwnDiscount(line, ownDiscount) && payors[p].DiscountPercent is not null)
                {
                    kept -= parts[p]; // replaced by the Payor's own discount
                }
                else
                {
                    payorDiscounts[p] += parts[p];
                }
            }

            if (kept != 0m)
            {
                keptLines.Add(line with { Amount = kept });
            }
        }

        return new PayorSplit(grossParts, payorDiscounts, keptLines);
    }

    /// <summary>
    /// A stored Matter-wide line as <see cref="SplitSection"/> took it: a percentage line that the own-discount Payors' parts were
    /// taken out of is stored with what was left, and its whole amount is Round(base × % / 100), as steps 3 and 4 computed it.
    /// </summary>
    public static DiscountLine AsSplit(DiscountLine stored, bool ownDiscount) =>
        ReplacedByOwnDiscount(stored, ownDiscount) && stored.Percent is { } percent ? stored with { Amount = Money.Round(stored.Base * percent / 100m) } : stored;

    private static bool ReplacedByOwnDiscount(DiscountLine line, bool ownDiscount) =>
        ownDiscount && line.Kind == DiscountKind.Percentage && line.Source != DiscountSource.Invoice;

    /// <summary>
    /// Step 2's caps, in SISJURI's order (OBJ:12887-12929): the per-invoice cap on the Pre-bill's fees <i>F</i>, then the overall cap on
    /// the result. Per-invoice: <i>F</i> ≥ cap cuts <i>F</i> − cap and carries it; under the cap, draws min(cap − <i>F</i>, carried). Overall
    /// (SISJURI <c>RCR.FNLIMITE('i', F, remaining)</c> = max(<i>F</i> − remaining, 0)): above the remaining, cuts the difference and reserves
    /// the remaining; within it, reserves <i>F</i>; exhausted (remaining ≤ 0,00), cuts everything when the Tenant bills an exhausted cap,
    /// else raises <see cref="CapExhausted"/>. Every amount is spread over the Matters by their fees, then over each Matter's months,
    /// with the leftover-cent rule (<see cref="Allocation.Spread"/>) and never past a Matter's (or month's) fees; it changes their gross,
    /// so the discounts that follow apply to what is billed.
    /// </summary>
    private static CapOutcome Caps(MathCap terms, IReadOnlyList<MathMatter> matters, decimal[] gross, decimal[][] monthBase, MatterAmounts[] amounts, List<MathIssue> issues)
    {
        var fees = 0m;
        foreach (var g in gross)
        {
            fees += g;
        }

        var lines = new List<CapLine>();
        void Apply(decimal amount, CapLineKind kind)
        {
            if (amount == 0m)
            {
                return;
            }

            var parts = Bounded(amount, gross);
            for (var m = 0; m < parts.Length; m++)
            {
                if (parts[m] == 0m)
                {
                    continue;
                }

                var monthParts = Bounded(parts[m], monthBase[m]);
                for (var b = 0; b < monthParts.Length; b++)
                {
                    monthBase[m][b] += monthParts[b];
                }

                gross[m] += parts[m];
                amounts[m] = amounts[m] with { Gross = gross[m], Caps = amounts[m].Caps + parts[m] };
                lines.Add(new CapLine(matters[m].MatterId, kind, parts[m]));
            }
        }

        // Per-invoice cap with carried balance (§3.5; OBJ:12887-12918).
        var (carry, draw) = (0m, 0m);
        if (terms.InvoiceCap is { } invoiceCap)
        {
            invoiceCap = Math.Max(Money.Round(invoiceCap), 0m);
            if (fees >= invoiceCap)
            {
                carry = fees - invoiceCap;
                Apply(-carry, CapLineKind.InvoiceCapExcess);
            }
            else if (terms.Carried > 0m)
            {
                draw = Math.Min(invoiceCap - fees, Money.Round(terms.Carried));
                Apply(draw, CapLineKind.CarriedBalanceDraw);
            }
        }

        var billed = fees - carry + draw;

        // Overall cap on the result (§3.4; OBJ:12929).
        var reserve = 0m;
        if (terms.Remaining is { } left)
        {
            var remaining = Math.Max(Money.Round(left), 0m);
            if (billed > remaining)
            {
                if (remaining == 0m && !terms.BillWhenExhausted)
                {
                    issues.Add(new MathIssue(CapExhausted, null, null, billed, remaining));
                }

                Apply(remaining - billed, CapLineKind.OverallCapExcess);
                billed = remaining;
            }

            reserve = billed;
        }

        return new CapOutcome(fees, billed, reserve, carry, draw, lines);
    }

    /// <summary>
    /// <see cref="Allocation.Spread"/> of a cap amount over parts by their bases; a negative amount (a cut, never more than the bases' sum)
    /// never takes a part below zero: a cent the leftover rule pushed past a part's base goes to the next part with room, largest base
    /// first (ties to the earliest).
    /// </summary>
    internal static decimal[] Bounded(decimal amount, IReadOnlyList<decimal> bases)
    {
        var parts = Allocation.Spread(amount, bases);
        if (amount >= 0m)
        {
            return parts;
        }

        var over = 0m; // ≤ 0: what parts took past their base
        for (var i = 0; i < parts.Length; i++)
        {
            var floor = -Math.Max(bases[i], 0m);
            if (parts[i] < floor)
            {
                over += parts[i] - floor;
                parts[i] = floor;
            }
        }

        if (over == 0m)
        {
            return parts;
        }

        var order = Enumerable.Range(0, parts.Length).OrderByDescending(i => bases[i]).ThenBy(i => i);
        foreach (var i in order)
        {
            var room = Math.Max(bases[i], 0m) + parts[i]; // ≥ 0
            var take = Math.Max(over, -room);
            parts[i] += take;
            over -= take;
            if (over == 0m)
            {
                break;
            }
        }

        if (over != 0m && parts.Length > 0)
        {
            parts[0] += over; // the cut exceeds every base: unreachable (a cut is never more than the fees); keeps the sum exact
        }

        return parts;
    }

    private static DateOnly InstalmentMonth(MathMatter matter, int index) =>
        matter.InstalmentMonths is { } months && index < months.Count ? months[index] : Undated;

    private static DateOnly AdjustmentMonth(MathMatter matter, int index) =>
        matter.AdjustmentMonths is { } months && index < months.Count ? months[index] : Undated;

    private static MathDiscount? Find(IReadOnlyList<MathDiscount> discounts, string id)
    {
        foreach (var d in discounts)
        {
            if (d.Id == id)
            {
                return d;
            }
        }

        return null;
    }
}
