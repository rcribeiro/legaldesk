using LegalDesk.Modules.Billing.Preload;

namespace LegalDesk.Migration.Tests;

/// <summary>
/// Billing's Pre-load reads legacy currency codes as ISO codes through the currencies the Indicators Pre-load brought
/// (billing-methods-m3b.md §6.1): never the default currency, never a guess. Synthetic codes only.
/// </summary>
public sealed class LegacyCurrenciesTests
{
    private static readonly LegacyCurrencies Sisjuri = LegacyCurrencies.Of(
        new Dictionary<string, string?> { ["R"] = "BRL", ["US"] = "USD", ["PX"] = null }, "BRL", "USD", "EUR", "GBP");

    [Fact]
    public void A_legacy_code_maps_through_the_migrated_currency_and_an_ISO_code_stands_for_itself()
    {
        Assert.Equal(("BRL", "USD"), (Sisjuri.IsoFor("R"), Sisjuri.IsoFor(" US ")));
        Assert.Equal(("EUR", "GBP"), (Sisjuri.IsoFor("EUR"), Sisjuri.IsoFor("gbp"))); // already an ISO code of a Tenant currency
        Assert.False(Sisjuri.Unmapped("R"));
        Assert.False(Sisjuri.Unmapped(null)); // blank: no legacy currency at all, nothing to flag
        Assert.False(Sisjuri.Unmapped("  "));
    }

    [Fact]
    public void A_legacy_currency_with_no_ISO_code_is_unmapped_never_guessed()
    {
        Assert.Null(Sisjuri.IsoFor("PX")); // migrated under its legacy code (Indicators' currency-iso-unknown)
        Assert.True(Sisjuri.Unmapped("PX"));
        Assert.Null(Sisjuri.IsoFor("XYZ")); // three letters, but no Tenant currency has that ISO code
        Assert.True(Sisjuri.Unmapped("XYZ"));
        Assert.True(Sisjuri.Unmapped("R$"));
    }
}
