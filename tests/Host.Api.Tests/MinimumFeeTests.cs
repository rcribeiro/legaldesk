using System.Globalization;
using LegalDesk.Modules.Billing.Domain;

namespace LegalDesk.Host.Api.Tests;

/// <summary>The Valor mínimo arithmetic (docs/specs/billing-methods-m3.md §3.3, examples 4 and 5; SISJURI OBJ:12716-12785).</summary>
public sealed class MinimumFeeTests
{
    [Theory]
    // Plain (example 4): the greater of the hours and the minimum.
    [InlineData("Plain", null, null, "10000", "8000", 480, "10000", "2000")]
    [InlineData("Plain", null, null, "10000", "13500", 810, "13500", "0")]
    [InlineData("Plain", null, null, "10000", "0", 0, "10000", "10000")]
    // A % off the minimum (example 5): the excess plus the discounted minimum, even above it; below it, only the discounted minimum.
    [InlineData("MinimumDiscount", "10", null, "10000", "13500", 810, "12500", "-1000")]
    [InlineData("MinimumDiscount", "10", null, "10000", "8000", 480, "9000", "1000")]
    [InlineData("MinimumDiscount", "33.33", null, "1000.01", "0", 0, "666.71", "666.71")]
    // An hour allowance: the minimum plus the hours above it at the period's average value per hour.
    [InlineData("HourAllowance", null, "2", "1000", "1500", 180, "1500", "0")]
    [InlineData("HourAllowance", null, "2", "1000", "500", 60, "1000", "500")]
    [InlineData("HourAllowance", null, "2", "1000", "1000", 70, "1000", "0")]
    [InlineData("HourAllowance", null, "0.5", "100", "1000.00", 210, "957.14", "-42.86")]
    public void Each_variant_bills_as_the_spec_says(string variant, string? percent, string? allowance, string minimum, string hours, int minutes, string billed, string adjustment)
    {
        var terms = new MinimumTerms { Variant = Enum.Parse<MinimumVariant>(variant), DiscountPercent = D(percent), AllowanceHours = D(allowance) };
        var result = MinimumFee.Compute(terms, D(minimum)!.Value, D(hours)!.Value, minutes);
        Assert.Equal((D(billed), D(adjustment)), (result.Billed, result.Adjustment));
        Assert.Equal(result.Billed, result.Hours + result.Adjustment);
    }

    [Fact]
    public void Periods_run_from_the_reference_start_month_and_only_ended_ones_bill()
    {
        static string[] Text(IReadOnlyList<MinimumPeriod> periods) => [.. periods.Select(p => $"{p.From:yyyy-MM-dd}/{p.To:yyyy-MM-dd}")];

        // Quarterly from 15/01: the first period starts on the 1st of its month.
        Assert.Equal(["2026-01-01/2026-03-31", "2026-04-01/2026-06-30"], Text(MinimumFee.EndedPeriods(new(2026, 1, 15), 3, null, new(2026, 6, 30))));
        Assert.Equal(["2026-01-01/2026-03-31"], Text(MinimumFee.EndedPeriods(new(2026, 1, 15), 3, null, new(2026, 6, 29))));
        // No period starts after the reference end.
        Assert.Equal(["2026-01-01/2026-03-31"], Text(MinimumFee.EndedPeriods(new(2026, 1, 1), 3, new(2026, 3, 31), new(2026, 12, 31))));
        Assert.Empty(MinimumFee.EndedPeriods(new(2026, 11, 1), 1, null, new(2026, 10, 31)));
        Assert.Equal(MinimumFee.MaxPeriods, MinimumFee.EndedPeriods(new(1900, 1, 1), 1, null, new(2026, 10, 31)).Count);
    }

    [Fact]
    public void An_adjustment_is_spread_over_the_periods_Matters_by_their_hours_and_no_Matter_goes_below_zero()
    {
        // An hour allowance covering all the hours: 30.000,00 of hours over three Matters, minimum 10.000,00 → −20.000,00.
        var (m1, m2, m3, cf) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        var terms = new MinimumTerms { Variant = MinimumVariant.HourAllowance, AllowanceHours = 100m };
        var result = MinimumFee.Compute(terms, 10000m, 30000m, 75 * 60);
        Assert.Equal(-20000m, result.Adjustment);
        var spread = MinimumFee.Spread(result.Adjustment, [(m1, 15000m), (m2, 10000m), (m3, 5000m)], m1);
        Assert.Equal([(m1, -10000m), (m2, -6666.67m), (m3, -3333.33m)], spread);

        // Through the money function: each Matter at its share of the minimum, never negative, adding up to it exactly.
        var input = new PrebillMathInput(
            [
                new MathMatter(m1, "1", [new MathTimeLine(cf, 400m, null, "BRL", 1m, 15000m)], [], Adjustments: [spread[0].Amount]),
                new MathMatter(m2, "2", [new MathTimeLine(cf, 400m, null, "BRL", 1m, 10000m)], [], Adjustments: [spread[1].Amount]),
                new MathMatter(m3, "3", [new MathTimeLine(cf, 400m, null, "BRL", 1m, 5000m)], [], Adjustments: [spread[2].Amount]),
            ],
            [], [new MathPayor(Guid.NewGuid(), 100m)]);
        var math = PrebillMath.Compute(input);
        Assert.Equal([5000m, 3333.33m, 1666.67m], math.Matters.Select(m => m.Gross));
        Assert.Equal(10000m, math.Totals.Gross);

        // A period with no hours: the whole adjustment on the lead Matter.
        Assert.Equal([(m2, 10000m)], MinimumFee.Spread(10000m, [], m2));
        Assert.Equal([(m2, 10000m)], MinimumFee.Spread(10000m, [(m1, 0m)], m2));
    }

    [Fact]
    public void Two_periods_on_one_Pre_bill_each_reach_their_minimum_to_the_cent()
    {
        // Raw values (the Tenant rounds at the Pre-bill): 100,005 in each period. Rounded together they'd be 200,01; per period, as
        // the minimum compares them, 100,01 each. The time is rounded per period, so the fees are exactly the two minimums.
        var (m1, cf) = (Guid.NewGuid(), Guid.NewGuid());
        var (january, february) = (new DateOnly(2027, 1, 1), new DateOnly(2027, 2, 1));
        var terms = new MinimumTerms { Variant = MinimumVariant.Plain };
        var first = MinimumFee.Compute(terms, 150m, 100.01m, 30);
        var second = MinimumFee.Compute(terms, 150m, 100.01m, 30);
        var input = new PrebillMathInput(
            [new MathMatter(m1, "1",
                [
                    new MathTimeLine(cf, 200m, null, "BRL", 1m, 100.005m, january) { RoundingPeriod = january },
                    new MathTimeLine(cf, 200m, null, "BRL", 1m, 100.005m, february) { RoundingPeriod = february },
                ],
                [], Adjustments: [first.Adjustment, second.Adjustment])],
            [], [new MathPayor(Guid.NewGuid(), 100m)]);
        Assert.Equal(300.00m, PrebillMath.Compute(input).Totals.Gross);
    }

    /// <summary>
    /// A Minimum Period holds its first and last day (billing-methods-m3.md §3.3: quarterly from January, Jan–Mar), and a periodicity is
    /// at least one month (BA §4.2, <c>fixedPeriodicityMonths</c>).
    /// </summary>
    [Fact]
    public void A_period_holds_its_first_and_last_day_and_a_periodicity_is_at_least_a_month()
    {
        var quarter = new MinimumPeriod(new(2027, 1, 1), new(2027, 3, 31));
        Assert.True(quarter.Contains(new(2027, 1, 1)));
        Assert.True(quarter.Contains(new(2027, 2, 15)));
        Assert.True(quarter.Contains(new(2027, 3, 31)));
        Assert.False(quarter.Contains(new(2026, 12, 31)));
        Assert.False(quarter.Contains(new(2027, 4, 1)));

        Assert.Throws<ArgumentOutOfRangeException>(() => MinimumFee.EndedPeriods(new(2027, 1, 1), 0, null, new(2027, 12, 31)));
    }

    /// <summary>A period that bills exactly its hours has no adjustment line: a part of zero is left out, even with no hours (§3.3 as built).</summary>
    [Fact]
    public void No_adjustment_means_no_adjustment_line()
    {
        var (m1, m2) = (Guid.NewGuid(), Guid.NewGuid());
        Assert.Empty(MinimumFee.Spread(0m, [], m1));
        Assert.Empty(MinimumFee.Spread(0m, [(m1, 0m)], m2));
        Assert.Empty(MinimumFee.Spread(0m, [(m1, 13500m), (m2, 0m)], m1));

        // A Matter with no hours in the period takes no part of the complement (Example 4: 10.000,00 minimum, 8.000,00 of hours).
        Assert.Equal([(m1, 2000m)], MinimumFee.Spread(2000m, [(m1, 8000m), (m2, 0m)], m2));
    }

    private static decimal? D(string? value) => value is null ? null : decimal.Parse(value, CultureInfo.InvariantCulture);
}
