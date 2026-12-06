using System.Diagnostics;
using LegalDesk.Modules.Billing.Domain;

namespace LegalDesk.Host.Api.Tests;

/// <summary>
/// Edit Total's spread (docs/specs/prebill-review.md §3.5 rules 2, 3, 6; Examples 1–3; LegalDesk 12 BackOffice <c>11-calculos.md</c> §5-§6,
/// the classic <c>AlteraValorCaso</c>): shares in proportion to value, each line to the nearest whole Billing Increment, a tie going up,
/// decided on the exact fraction; the protected lines left alone; a target below them takes the others to 0; the factor cancels per line.
/// The money that follows from the minutes is the valuation's (rate × minutes / 60), so the residue is checked to the cent and the minute.
/// </summary>
public sealed class EditTotalMathTests
{
    private static readonly Guid A = Guid.Parse("00000000-0000-0000-0000-00000000000a");
    private static readonly Guid B = Guid.Parse("00000000-0000-0000-0000-00000000000b");
    private static readonly Guid C = Guid.Parse("00000000-0000-0000-0000-00000000000c");

    /// <summary>Example 1: A 120 min at 600, B 90 at 400, C 60 at 400 protected; 6-minute increment.</summary>
    private static readonly EditTotalLine[] Section =
    [
        new(A, 1200m, 1m, 600m, false),
        new(B, 600m, 1m, 400m, false),
        new(C, 400m, 1m, 400m, true),
    ];

    [Fact]
    public void Example_1_lowers_to_the_target_exactly()
    {
        var spread = EditTotalMath.Distribute(Section, 2000m, 6);
        Assert.Equal((400m, 1800m), (spread.Protected, spread.Adjustable));
        Assert.Equal([(A, 108L), (B, 78L)], spread.Shares.Select(s => (s.LineId, s.Minutes)));
        Assert.Equal(2000m, Reached(spread, Section));
    }

    [Fact]
    public void Example_2_leaves_the_residue_of_whole_increments()
    {
        // S = 1.650: A 1.100 → 18,33 increments → 108 min; B 550 → 13,75 → 14 → 84 min. Gross 2.040, residue −10,00.
        var spread = EditTotalMath.Distribute(Section, 2050m, 6);
        Assert.Equal([(A, 108L), (B, 84L)], spread.Shares.Select(s => (s.LineId, s.Minutes)));
        Assert.Equal(2040m, Reached(spread, Section));
        Assert.Equal(-10m, Reached(spread, Section) - 2050m);
    }

    [Fact]
    public void Example_3_a_target_below_the_protected_takes_the_others_to_zero_never_negative()
    {
        var spread = EditTotalMath.Distribute(Section, 300m, 6);
        Assert.All(spread.Shares, s => Assert.Equal(0L, s.Minutes));
        Assert.Equal(400m, Reached(spread, Section));
        Assert.All(EditTotalMath.Distribute(Section, 400m, 6).Shares, s => Assert.Equal(0L, s.Minutes)); // S = 0 exactly
        Assert.All(EditTotalMath.Distribute(Section, 0m, 6).Shares, s => Assert.Equal(0L, s.Minutes));
    }

    /// <summary>P and V are shown to the reviewer to the cent: fractional values in other currencies (value × factor) come through exactly.</summary>
    [Fact]
    public void Protected_and_adjustable_keep_their_fractions()
    {
        var spread = EditTotalMath.Distribute([new(A, 100.25m, 1m, 600m, true), new(B, 50.125m, 2m, 400m, false)], 300m, 6);
        Assert.Equal((100.25m, 100.25m), (spread.Protected, spread.Adjustable));
    }

    [Fact]
    public void An_increment_below_one_minute_or_a_negative_target_is_an_error()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => EditTotalMath.Distribute(Section, 2000m, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => EditTotalMath.Distribute(Section, -0.01m, 6));
    }

    [Fact]
    public void Adjustable_lines_worth_nothing_leave_nothing_to_adjust()
    {
        var spread = EditTotalMath.Distribute([new(A, 0m, 1m, 600m, false), new(C, 400m, 1m, 400m, true)], 300m, 6);
        Assert.Empty(spread.Shares);
        Assert.Equal((400m, 0m), (spread.Protected, spread.Adjustable));
    }

    [Fact]
    public void Only_protected_lines_leave_nothing_to_adjust()
    {
        var spread = EditTotalMath.Distribute([new(C, 400m, 1m, 400m, true)], 300m, 6);
        Assert.Empty(spread.Shares);
        Assert.Equal(0m, spread.Adjustable);
    }

    [Fact]
    public void An_exact_half_increment_goes_up_and_its_neighbours_stay_on_their_side()
    {
        // BackOffice's example (VH 600, UT 10): A 200 and B 100 adjustable, 100 protected, target 250: B's share is exactly half an increment.
        EditTotalLine[] lines = [new(A, 200m, 1m, 600m, false), new(B, 100m, 1m, 600m, false), new(C, 100m, 1m, 600m, true)];
        var spread = EditTotalMath.Distribute(lines, 250m, 10);
        Assert.Equal([(A, 10L), (B, 10L)], spread.Shares.Select(s => (s.LineId, s.Minutes)));
        Assert.Equal(300m, Reached(spread, lines));

        // One cent either side of the tie decides by the real side: B's share 49,99 → 0,4999 → 0; 50,01 → 0,5001 → 1.
        Assert.Equal(0L, EditTotalMath.Distribute([new(B, 100m, 1m, 600m, false)], 49.99m, 10).Shares[0].Minutes);
        Assert.Equal(10L, EditTotalMath.Distribute([new(B, 100m, 1m, 600m, false)], 50.01m, 10).Shares[0].Minutes);
    }

    [Fact]
    public void A_tie_hidden_behind_a_repeating_decimal_is_decided_exactly()
    {
        // A is 1/3 of the scope (0,333… as a decimal): q = 100 × 450 / 300 = 150 at 300/h with a 60-minute increment → exactly 0,5 → up.
        EditTotalLine[] lines = [new(A, 100m, 1m, 300m, false), new(B, 200m, 1m, 300m, false)];
        var spread = EditTotalMath.Distribute(lines, 450m, 60);
        Assert.Equal([(A, 60L), (B, 60L)], spread.Shares.Select(s => (s.LineId, s.Minutes)));
    }

    [Fact]
    public void The_exchange_rate_cancels_per_line()
    {
        // A in USD at factor 5,1234 (value 100 USD = 512,34 BRL), B in BRL. Target 768,51 BRL (2/3 of 1.152,51 rounded): each line keeps
        // its share of the scope in its own currency, so the same minutes come out as without conversion at the same proportions.
        EditTotalLine[] lines = [new(A, 100m, 5.1234m, 200m, false), new(B, 640.17m, 1m, 640.17m, false)];
        var spread = EditTotalMath.Distribute(lines, 1152.51m * 2 / 3, 1);
        // A: q = 100 × 768,34 / 1.152,51 = 66,666… USD → 66,666 × 60 / 200 = 20,0 min; B: 640,17 × 2/3 = 426,78 BRL → 40,0 min.
        Assert.Equal([(A, 20L), (B, 40L)], spread.Shares.Select(s => (s.LineId, s.Minutes)));
    }

    [Fact]
    public void A_zero_valued_line_stays_at_zero_without_dividing_by_zero()
    {
        EditTotalLine[] lines = [new(A, 0m, 1m, 600m, false), new(B, 600m, 1m, 400m, false)];
        var spread = EditTotalMath.Distribute(lines, 300m, 6);
        Assert.Equal([(A, 0L), (B, 48L)], spread.Shares.Select(s => (s.LineId, s.Minutes)));
    }

    /// <summary>
    /// Scale and the residue bound: 200,000 lines (the target Pre-bill's order of magnitude for one Professional across Matters), random
    /// values, rates and increments. Each line lands within half an increment of its exact share, so |residue| ≤ Σ rate × increment / 120;
    /// the spread is O(lines) and stays well under a second.
    /// </summary>
    [Fact]
    public void Two_hundred_thousand_lines_stay_within_half_an_increment_each()
    {
        var random = new Random(20261204);
        foreach (var increment in new[] { 1, 6, 10, 15 })
        {
            var lines = Enumerable.Range(0, 200_000).Select(i =>
            {
                var rate = random.Next(100, 1500);
                var minutes = random.Next(1, 48) * increment;
                return new EditTotalLine(Guid.CreateVersion7(), rate * minutes / 60m, 1m, rate, i % 17 == 0);
            }).ToList();
            var gross = lines.Sum(l => l.Value);
            var target = decimal.Round(gross * 0.83m, 2);
            var watch = Stopwatch.StartNew();
            var spread = EditTotalMath.Distribute(lines, target, increment);
            watch.Stop();
            Assert.True(watch.Elapsed < TimeSpan.FromSeconds(5), $"{watch.Elapsed} for 200,000 lines");
            var reached = Reached(spread, lines);
            var bound = lines.Where(l => !l.Protected).Sum(l => l.Rate * increment / 120m);
            Assert.True(Math.Abs(reached - target) <= bound, $"residue {reached - target} above {bound}");
            Assert.All(spread.Shares, s => Assert.Equal(0L, s.Minutes % increment));
        }
    }

    /// <summary>What the scope reaches once each adjustable line takes its minutes (rate × minutes / 60, the valuation's two-decimal mode).</summary>
    private static decimal Reached(EditTotalSpread spread, IReadOnlyList<EditTotalLine> lines)
    {
        var minutes = spread.Shares.ToDictionary(s => s.LineId, s => s.Minutes);
        return lines.Sum(l => Money.Round((minutes.TryGetValue(l.LineId, out var m) ? Money.Round(l.Rate * m / 60m) : l.Value) * l.Factor));
    }
}
