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

    private static decimal? D(string? value) => value is null ? null : decimal.Parse(value, CultureInfo.InvariantCulture);
}
