using LegalDesk.Modules.Billing.Preload;
using LegalDesk.Platform.Indicators.Contracts;

namespace LegalDesk.Host.Api.Tests;

/// <summary>
/// The Pre-load's check of SISJURI's stored corrected value (<c>correction-stale-legacy</c>, billing-methods-m3b.md §6.1) at the months
/// <c>FAT_CORRECAOCASOMISTO</c> corrects to. Synthetic index values.
/// </summary>
public sealed class SisjuriFixedTermsTests
{
    private static readonly IndexSeries Igpm = new(Guid.Empty, "IGPM", "IGP-M", CorrectionIndexKind.MonthlyPercent, new Dictionary<DateOnly, decimal>
    {
        [new DateOnly(2025, 1, 1)] = 0.27m,
        [new DateOnly(2025, 2, 1)] = 1.06m,
    });

    private static string? Stale(decimal stored, IReadOnlyList<DateOnly> targets) =>
        BillingArrangementsPreload.StaleCorrection(stored, 30000m, new DateOnly(2025, 1, 15), targets, 1, Igpm);

    [Fact]
    public void The_stored_value_agrees_at_any_month_SISJURI_may_have_corrected_to()
    {
        // No pending instalments: the month before the update (the batch's hours end), the update's month, or DATAREFFIM.
        var targets = BillingArrangementsPreload.CorrectionTargets(new DateOnly(2025, 3, 10), new DateOnly(2025, 12, 31), null);
        Assert.Equal([new DateOnly(2025, 2, 10), new DateOnly(2025, 3, 10), new DateOnly(2025, 12, 31)], targets);

        Assert.Null(Stale(30081.00m, targets)); // 30.000,00 × 1,0027 to February
        Assert.Null(Stale(30399.86m, targets)); // × 1,0106 to March
        Assert.Equal("VALORATUALIZADO=31500.50; pelas condições=30081.00 em 2025-02", Stale(31500.50m, targets));
    }

    [Fact]
    public void With_pending_instalments_only_their_latest_reference_end_counts_and_a_month_without_a_value_compares_nothing()
    {
        Assert.Equal([new DateOnly(2025, 2, 28)], BillingArrangementsPreload.CorrectionTargets(new DateOnly(2025, 3, 10), null, new DateOnly(2025, 2, 28)));
        Assert.Equal("VALORATUALIZADO=30399.86; pelas condições=30081.00 em 2025-02", Stale(30399.86m, [new DateOnly(2025, 2, 28)]));
        Assert.Null(Stale(31500.50m, [new DateOnly(2026, 12, 31)])); // March 2025 on has no value
    }
}
