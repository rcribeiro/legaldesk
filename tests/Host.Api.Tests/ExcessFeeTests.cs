using LegalDesk.Modules.Billing.Domain;

namespace LegalDesk.Host.Api.Tests;

/// <summary>The Misto excess (docs/specs/billing-methods-m3.md §3.2, examples 1-3; SISJURI OBJ:12743-12765).</summary>
public sealed class ExcessFeeTests
{
    [Theory]
    // A value allowance: the hours above it (example 1), none below (example 3).
    [InlineData("Value", 30000, null, 33000, 3960, 3000, -30000)]
    [InlineData("Value", 30000, null, 25000, 3000, 0, -25000)]
    // No allowance (a migrated Caso with LIMHORADESC null): every hour is excess.
    [InlineData("Value", 0, null, 1200, 180, 1200, 0)]
    // An hours allowance (example 2): 60 h included, 66 h worth 33.000,00 → 6 h at the average 500,00.
    [InlineData("Hours", null, 60, 33000, 3960, 3000, -30000)]
    [InlineData("Hours", null, 60, 25000, 3000, 0, -25000)]
    public void The_excess_is_the_hours_above_the_allowance(string kind, int? value, int? hoursIncluded, int hours, int minutes, int excess, int adjustment)
    {
        var terms = new ExcessTerms { FrequencyMonths = 3, AllowanceKind = Enum.Parse<AllowanceKind>(kind), AllowanceValue = value, AllowanceHours = hoursIncluded };
        var result = ExcessFee.Compute(terms, hours, minutes);
        Assert.Equal(((decimal)excess, (decimal)adjustment), (result.Billed, result.Adjustment));
        Assert.Equal(result.Billed, result.Hours + result.Adjustment);
    }
}
