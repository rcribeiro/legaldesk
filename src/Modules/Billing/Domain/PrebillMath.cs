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
public sealed record MathTimeLine(Guid BilledAs, decimal Rate, string? InvoiceCategory, string RateCurrency, decimal Factor, decimal Value);

/// <summary>A Matter of the Pre-bill with its fees: valued time and fixed-fee instalments (already in cents).</summary>
/// <param name="MatterDiscountPercent">The coverage row's Matter discount, replacing the standard discount for this Matter.</param>
public sealed record MathMatter(Guid MatterId, string Code, IReadOnlyList<MathTimeLine> Time, IReadOnlyList<decimal> Instalments, decimal? MatterDiscountPercent = null);

/// <summary>A discount in force for the period, in the arrangement's order (spec billing-arrangements.md §3).</summary>
/// <param name="Value">A percentage (two decimals; negative is a surcharge) or an amount in the Pre-bill currency.</param>
/// <param name="Matters">The Matters it applies to; null for all.</param>
/// <param name="Standard">The standard discount (a percentage on fees for all Matters): a Matter discount replaces it.</param>
public sealed record MathDiscount(string Id, DiscountKind Kind, decimal Value, DiscountBase Base = DiscountBase.Gross, IReadOnlyCollection<Guid>? Matters = null, bool Standard = false);

/// <summary>A Payor in the arrangement's order, its share (two decimals; all add up to 100) and its own discount (%), if any.</summary>
public sealed record MathPayor(Guid PayorId, decimal Share, decimal? DiscountPercent = null);

/// <summary>A discount typed by a reviewer: an amount, or a percentage of the fees; replacing the percentage discounts or added to them.</summary>
public sealed record MathInvoiceDiscount(DiscountKind Kind, decimal Value, bool Replace = true);

public sealed record PrebillMathInput(
    IReadOnlyList<MathMatter> Matters, IReadOnlyList<MathDiscount> Discounts, IReadOnlyList<MathPayor> Payors, MathInvoiceDiscount? InvoiceDiscount = null);

/// <summary>Time of one Matter billed as one Professional at one rate, Category, currency and factor: rounded once (SISJURI's rounding group).</summary>
public sealed record RoundingGroup(Guid MatterId, Guid BilledAs, decimal Rate, string? InvoiceCategory, string RateCurrency, decimal Factor, int Lines, decimal Amount);

public sealed record MatterAmounts(Guid MatterId, decimal Time, decimal Instalments, decimal Gross, decimal Discounts, decimal Net);

/// <param name="DiscountId">The arrangement discount's id (null for Matter, Payor and invoice discounts).</param>
/// <param name="PayorId">Null when the line applies to every Payor of the Matter.</param>
/// <param name="Percent">The percentage when the line is one; null for amounts.</param>
/// <param name="Base">What the percentage was taken on, or the base the amount was spread by.</param>
public sealed record DiscountLine(Guid MatterId, Guid? PayorId, DiscountSource Source, string? DiscountId, DiscountKind Kind, decimal? Percent, decimal Base, decimal Amount, int Order);

public sealed record PayorAmount(Guid PayorId, Guid MatterId, decimal Gross, decimal Discounts, decimal Net);

public sealed record PrebillTotals(decimal Gross, decimal Discounts, decimal Net);

/// <summary>A problem the function detects; the emission turns it into a Billing Issue (prebill-emission.md §3.9).</summary>
/// <param name="Detail">Per Matter or Payor: the discounts, the amount they apply to and the excess.</param>
public sealed record MathIssue(string Code, Guid? MatterId, Guid? PayorId, decimal Discounts, decimal Amount);

public sealed record PrebillMathResult(
    IReadOnlyList<RoundingGroup> Groups, IReadOnlyList<MatterAmounts> Matters, IReadOnlyList<DiscountLine> Discounts, IReadOnlyList<PayorAmount> Payors,
    PrebillTotals Totals, IReadOnlyList<MathIssue> Issues);

/// <summary>
/// The one money function of a Pre-bill (ADR-0055 §4; spec prebill-emission.md §3.6): pure, decimal only, no I/O, no clock.
/// Emission, the Pre-bill review's recomputation, Check only and the Pre-bill Parity Run all call it. Amounts are rounded
/// with <see cref="Money.Round"/> only per rounding group, per discount per Matter and per spread part; every total is a sum
/// of rounded amounts. Tested by <c>tests/conformance/prebill-math.json</c>.
/// </summary>
public static class PrebillMath
{
    /// <summary>Stored on each Pre-bill (<c>engineVersion</c>): a change to the arithmetic is a new version.</summary>
    public const string Version = "prebill-math/1";

    public const string DiscountsExceedAmount = "discounts-exceed-amount";

    private readonly record struct GroupKey(Guid MatterId, Guid BilledAs, decimal Rate, string? InvoiceCategory, string RateCurrency, decimal Factor);

    public static PrebillMathResult Compute(PrebillMathInput input)
    {
        ArgumentNullException.ThrowIfNull(input);
        var matters = input.Matters;
        var groups = new List<RoundingGroup>();
        var gross = new decimal[matters.Count];
        var amounts = new MatterAmounts[matters.Count];

        // 1. Rounding groups: Round(Σ values × factor) per Matter, billed-as, rate, invoice Category, currency and factor
        // (SISJURI SSJR.FAT_VW_FATURAMENTO_TS_RESADVG, 00 - Atualizacao.sql:2243-2254). Instalments are already in cents.
        for (var m = 0; m < matters.Count; m++)
        {
            var matter = matters[m];
            var sums = new Dictionary<GroupKey, (decimal Sum, int Lines)>();
            var keys = new List<GroupKey>();
            foreach (var line in matter.Time)
            {
                var key = new GroupKey(matter.MatterId, line.BilledAs, line.Rate, line.InvoiceCategory, line.RateCurrency, line.Factor);
                if (!sums.TryGetValue(key, out var acc))
                {
                    keys.Add(key);
                }

                sums[key] = (acc.Sum + line.Value, acc.Lines + 1);
            }

            var time = 0m;
            foreach (var key in keys)
            {
                var (sum, count) = sums[key];
                var amount = Money.Round(sum * key.Factor);
                groups.Add(new RoundingGroup(key.MatterId, key.BilledAs, key.Rate, key.InvoiceCategory, key.RateCurrency, key.Factor, count, amount));
                time += amount;
            }

            var instalments = 0m;
            foreach (var i in matter.Instalments)
            {
                instalments += i;
            }

            gross[m] = time + instalments;
            amounts[m] = new MatterAmounts(matter.MatterId, time, instalments, gross[m], 0m, 0m);
        }

        // 2. Cap excess and the minimum (milestone 3): nothing yet.
        var lines = new List<DiscountLine>();
        var taken = new decimal[matters.Count]; // discounts so far per Matter, for "after the discounts above it"
        var order = 0;
        var invoice = input.InvoiceDiscount;
        var replacePercentages = invoice is { Replace: true };

        // 3 and 4. The arrangement's discounts, in its order: percentages per Matter, fixed amounts spread over the Matters.
        foreach (var discount in input.Discounts)
        {
            order++;
            var applies = Enumerable.Range(0, matters.Count).Where(m => discount.Matters is null || discount.Matters.Contains(matters[m].MatterId)).ToList();
            if (discount.Kind == DiscountKind.Percentage)
            {
                if (replacePercentages)
                {
                    continue;
                }

                foreach (var m in applies)
                {
                    var source = DiscountSource.Arrangement;
                    var percent = discount.Value;
                    if (discount.Standard && matters[m].MatterDiscountPercent is { } own)
                    {
                        source = DiscountSource.Matter;
                        percent = own;
                    }

                    var @base = discount.Base == DiscountBase.Gross ? gross[m] : gross[m] - taken[m];
                    var amount = Money.Round(@base * percent / 100m);
                    if (amount != 0m)
                    {
                        lines.Add(new DiscountLine(matters[m].MatterId, null, source, source == DiscountSource.Arrangement ? discount.Id : null, DiscountKind.Percentage, percent, @base, amount, order));
                        taken[m] += amount;
                    }
                }
            }
            else
            {
                var bases = applies.Select(m => discount.Base == DiscountBase.Gross ? gross[m] : gross[m] - taken[m]).ToList();
                var parts = Allocation.Spread(discount.Value, bases);
                for (var k = 0; k < applies.Count; k++)
                {
                    var m = applies[k];
                    if (parts[k] != 0m)
                    {
                        lines.Add(new DiscountLine(matters[m].MatterId, null, DiscountSource.Arrangement, discount.Id, DiscountKind.FixedAmount, null, bases[k], parts[k], order));
                        taken[m] += parts[k];
                    }
                }
            }
        }

        // A Matter discount with no standard discount in the list still applies, as its own line on the Matter's fees.
        if (!replacePercentages && !input.Discounts.Any(d => d.Standard))
        {
            order++;
            for (var m = 0; m < matters.Count; m++)
            {
                if (matters[m].MatterDiscountPercent is { } own && Money.Round(gross[m] * own / 100m) is var amount && amount != 0m)
                {
                    lines.Add(new DiscountLine(matters[m].MatterId, null, DiscountSource.Matter, null, DiscountKind.Percentage, own, gross[m], amount, order));
                    taken[m] += amount;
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
        // gets Round(its gross × its %) instead of its part of the percentage lines (ADR-0045 §4, billing-arrangements.md §3 step 5).
        var payors = input.Payors;
        var shares = payors.Select(p => p.Share).ToList();
        var payorRows = new List<PayorAmount>();
        var finalLines = new List<DiscountLine>();
        var ownDiscount = !replacePercentages && payors.Any(p => p.DiscountPercent is not null);
        var payorOrder = order + 1;
        for (var m = 0; m < matters.Count; m++)
        {
            var matterId = matters[m].MatterId;
            var grossParts = Allocation.Spread(gross[m], shares);
            var payorDiscounts = new decimal[payors.Count];
            foreach (var line in lines.Where(l => l.MatterId == matterId))
            {
                var parts = Allocation.Spread(line.Amount, shares);
                var kept = line.Amount;
                for (var p = 0; p < payors.Count; p++)
                {
                    if (ownDiscount && line.Kind == DiscountKind.Percentage && line.Source != DiscountSource.Invoice && payors[p].DiscountPercent is not null)
                    {
                        kept -= parts[p]; // replaced by the Payor's own discount below
                    }
                    else
                    {
                        payorDiscounts[p] += parts[p];
                    }
                }

                if (kept != 0m)
                {
                    finalLines.Add(line with { Amount = kept });
                }
            }

            if (ownDiscount)
            {
                for (var p = 0; p < payors.Count; p++)
                {
                    if (payors[p].DiscountPercent is { } percent && Money.Round(grossParts[p] * percent / 100m) is var amount && amount != 0m)
                    {
                        finalLines.Add(new DiscountLine(matterId, payors[p].PayorId, DiscountSource.Payor, null, DiscountKind.Percentage, percent, grossParts[p], amount, payorOrder));
                        payorDiscounts[p] += amount;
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
                matterDiscounts = lines.Where(l => l.MatterId == matterId).Sum(l => l.Amount);
            }

            amounts[m] = amounts[m] with { Discounts = matterDiscounts, Net = gross[m] - matterDiscounts };
        }

        if (payors.Count == 0)
        {
            finalLines = lines;
        }

        // 5. Discounts never exceed the amount they apply to: per Matter, per Payor and in total (billing-arrangements.md §3 step 8).
        var issues = new List<MathIssue>();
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

        // 7. Totals: sums of the rounded amounts, never rounded again.
        return new PrebillMathResult(groups, amounts, finalLines.OrderBy(l => l.Order).ThenBy(l => IndexOf(matters, l.MatterId)).ThenBy(l => l.PayorId is null ? -1 : IndexOf(payors, l.PayorId.Value)).ToList(),
            payorRows, new PrebillTotals(totalGrossAll, totalDiscounts, totalGrossAll - totalDiscounts), issues);
    }

    private static int IndexOf(IReadOnlyList<MathMatter> matters, Guid id)
    {
        for (var i = 0; i < matters.Count; i++)
        {
            if (matters[i].MatterId == id)
            {
                return i;
            }
        }

        return int.MaxValue;
    }

    private static int IndexOf(IReadOnlyList<MathPayor> payors, Guid id)
    {
        for (var i = 0; i < payors.Count; i++)
        {
            if (payors[i].PayorId == id)
            {
                return i;
            }
        }

        return int.MaxValue;
    }
}
