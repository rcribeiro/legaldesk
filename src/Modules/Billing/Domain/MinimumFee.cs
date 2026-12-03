namespace LegalDesk.Modules.Billing.Domain;

/// <summary>A Minimum Period: its first and last day (glossary; billing-methods-m3.md §3.3).</summary>
public sealed record MinimumPeriod(DateOnly From, DateOnly To)
{
    public bool Contains(DateOnly day) => day >= From && day <= To;
}

/// <summary>What one Minimum Period bills: the minimum, the hours, the result and the adjustment that takes the hours to it.</summary>
/// <param name="Hours">The value of the period's hours, in cents.</param>
/// <param name="Billed">What the period bills (spec §3.3 table), in cents.</param>
/// <param name="Adjustment"><paramref name="Billed"/> − <paramref name="Hours"/>: positive is the complement to the minimum, negative
/// the discount on the minimum (or the hours an allowance covers).</param>
public sealed record MinimumResult(decimal Minimum, decimal Hours, int Minutes, decimal Billed, decimal Adjustment);

/// <summary>
/// The Valor mínimo arithmetic (billing-methods-m3.md §3.3; billing-arrangements.md §4.2): which periods a Pre-bill bills and what each
/// bills. Pure, decimal only. SISJURI <c>FAT_FATURAMENTO.pdCalculaValor</c>, OBJ:12716-12785; tested by
/// <c>tests/conformance/minimum-fee.json</c>.
/// </summary>
public static class MinimumFee
{
    /// <summary>At most this many periods at once (50 years of months): a reference start far in the past never runs away.</summary>
    public const int MaxPeriods = 600;

    /// <summary>
    /// More ended periods than this in one batch (a new arrangement with a reference start in the past) wait for a User to confirm
    /// billing them all, or to move the reference start (Billing Issue <c>minimum-many-periods</c>).
    /// </summary>
    public const int PeriodsWithoutConfirmation = 3;

    /// <summary>
    /// The periods, from the reference start every <paramref name="periodicityMonths"/> months (while they start on or before the
    /// reference end, when there is one), that ended on or before <paramref name="through"/>.
    /// </summary>
    public static IReadOnlyList<MinimumPeriod> EndedPeriods(DateOnly referenceStart, int periodicityMonths, DateOnly? referenceEnd, DateOnly through)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(periodicityMonths, 1);
        var periods = new List<MinimumPeriod>();
        var from = Months.Start(referenceStart);
        while (periods.Count < MaxPeriods && (referenceEnd is not { } end || from <= end))
        {
            var next = from.AddMonths(periodicityMonths);
            var to = next.AddDays(-1);
            if (to > through)
            {
                break;
            }

            periods.Add(new MinimumPeriod(from, to));
            from = next;
        }

        return periods;
    }

    /// <summary>
    /// What a period bills. <paramref name="minimumBase"/> is the fixed base value, already corrected (SISJURI reads
    /// <c>nvl(VALORATUALIZADO, VALORBASE)</c>, ATU:4168); <paramref name="index"/> is the exchange rate from the fixed-fee currency to
    /// the Pre-bill currency, not a correction (SISJURI's <c>indice</c> is <c>fat_fn_indicemult(moeda, moedacond, …)</c>, OBJ:12538-12539;
    /// billing-methods-m3b.md §3.3-3.4), 1 in one currency. <paramref name="hours"/> is the period's hours value, <paramref name="minutes"/>
    /// their billable minutes.
    /// </summary>
    public static MinimumResult Compute(MinimumTerms terms, decimal minimumBase, decimal hours, int minutes, decimal index = 1m)
    {
        var variant = terms.Variant ?? throw new ArgumentException("The minimum has no calculation.", nameof(terms));
        var minimum = Money.Round(index * minimumBase); // SISJURI ROUND(indice * valorbase, 2), OBJ:12764, 12778
        hours = Money.Round(hours);
        var billed = variant switch
        {
            // The greater of the hours and the minimum (decided 2026-11-29).
            MinimumVariant.Plain => Math.Max(hours, minimum),

            // The excess over the minimum plus the minimum less p%, even when the hours exceed it (OBJ:12764, 12780).
            MinimumVariant.MinimumDiscount => Math.Max(hours - minimum, 0m)
                + Money.Round(index * (minimumBase - minimumBase * (terms.DiscountPercent ?? throw new ArgumentException("No discount.", nameof(terms))) / 100m)),

            // The minimum plus the hours above the allowance at the period's average value per hour (OBJ:12743-12756, 12778); one
            // rounding at the end, where SISJURI rounds the average first (Parity Run: misto-average-rounding).
            MinimumVariant.HourAllowance => minimum + Excess(hours, minutes, (int)Math.Round((terms.AllowanceHours ?? throw new ArgumentException("No allowance.", nameof(terms))) * 60m)),

            _ => throw new ArgumentOutOfRangeException(nameof(terms), variant, null),
        };

        return new MinimumResult(minimum, hours, minutes, billed, billed - hours);
    }

    /// <summary>
    /// A period's adjustment over its Matters in proportion to their hours (SISJURI <c>CValorHDRateado</c>, OBJ:12641-12663), to the
    /// cent (<see cref="Allocation.Spread"/>): no Matter's fees go below zero. <paramref name="matters"/> in Matter code order (ties go to
    /// the earliest); with no hours, the whole adjustment goes to <paramref name="lead"/>. Parts of zero are left out.
    /// </summary>
    public static IReadOnlyList<(Guid Matter, decimal Amount)> Spread(decimal adjustment, IReadOnlyList<(Guid Matter, decimal Hours)> matters, Guid lead)
    {
        if (matters.Count == 0 || matters.Sum(m => m.Hours) == 0m)
        {
            return adjustment == 0m ? [] : [(lead, adjustment)];
        }

        var parts = Allocation.Spread(adjustment, [.. matters.Select(m => m.Hours)]);
        return [.. matters.Select((m, i) => (m.Matter, parts[i])).Where(p => p.Item2 != 0m)];
    }

    /// <summary>The value of the minutes above <paramref name="allowance"/>, at the average value per minute; 0 without minutes.</summary>
    private static decimal Excess(decimal hours, int minutes, int allowance) =>
        minutes <= 0 || minutes <= allowance ? 0m : Money.Round(hours * (minutes - allowance) / minutes);
}

/// <summary>
/// The Misto excess (billing-methods-m3.md §3.2; billing-arrangements.md §4.3): what one Excess Period's hours bill above the Allowance.
/// Pure, decimal only. SISJURI <c>pdCalculaValor</c>, OBJ:12743-12765; tested by <c>ExcessFeeTests</c>.
/// </summary>
public static class ExcessFee
{
    /// <summary>
    /// The excess of a period whose hours are worth <paramref name="hours"/> over <paramref name="minutes"/>: as a value, max(H − A, 0); as
    /// hours, the minutes above the allowance at the period's average value per minute (one rounding at the end, where SISJURI rounds
    /// the average first: Parity Run <c>misto-average-rounding</c>). <see cref="MinimumResult.Billed"/> is the excess,
    /// <see cref="MinimumResult.Minimum"/> the allowance in value (0 for an hours allowance).
    /// </summary>
    public static MinimumResult Compute(ExcessTerms terms, decimal hours, int minutes, decimal index = 1m)
    {
        hours = Money.Round(hours);
        var (allowance, excess) = terms.AllowanceKind switch
        {
            // A value in the fixed fee's currency: Round(rate × value) (billing-methods-m3b.md §3.4; SISJURI OBJ:12764).
            AllowanceKind.Value => (Money.Round(index * (terms.AllowanceValue ?? throw new ArgumentException("No allowance.", nameof(terms)))),
                Math.Max(hours - Money.Round(index * terms.AllowanceValue.Value), 0m)),
            AllowanceKind.Hours => (0m, Above(hours, minutes, (int)Math.Round((terms.AllowanceHours ?? throw new ArgumentException("No allowance.", nameof(terms))) * 60m))),
            _ => throw new ArgumentException("The excess has no allowance.", nameof(terms)),
        };
        return new MinimumResult(allowance, hours, minutes, excess, excess - hours);
    }

    private static decimal Above(decimal hours, int minutes, int allowance) =>
        minutes <= 0 || minutes <= allowance ? 0m : Money.Round(hours * (minutes - allowance) / minutes);
}
