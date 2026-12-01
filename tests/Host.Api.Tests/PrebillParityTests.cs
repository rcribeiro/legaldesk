using LegalDesk.Modules.Billing.Domain;

namespace LegalDesk.Host.Api.Tests;

/// <summary>
/// The Pre-bill Parity Run's classifier (docs/specs/prebill-emission.md §7.1): each outcome from a unit built by hand, with the
/// legacy amounts as SISJURI computes them and ours from the one money function.
/// </summary>
public sealed class PrebillParityTests
{
    private static readonly Guid M1 = Guid.Parse("00000000-0000-0000-0000-0000000000a1");
    private static readonly Guid M2 = Guid.Parse("00000000-0000-0000-0000-0000000000a2");
    private static readonly Guid Cfo = Guid.Parse("00000000-0000-0000-0000-0000000000b1");
    private static readonly Guid E1 = Guid.Parse("00000000-0000-0000-0000-0000000000c1");
    private static readonly Guid E2 = Guid.Parse("00000000-0000-0000-0000-0000000000c2");

    /// <summary>The input the run builds: the lines' values (legacy or ours), each Matter's standard %, the legacy shares, the spread discount.</summary>
    private static PrebillMathResult Compute(ParityUnit unit, bool legacyValues, decimal standardPercent = 10m) =>
        PrebillMath.Compute(new(
            [.. unit.Matters.Select(m => new MathMatter(m.MatterId, m.Code,
                [.. unit.Lines.Where(l => l.MatterId == m.MatterId && l.EntryId is not null)
                    .Select(l => new MathTimeLine(Cfo, 450m, null, "BRL", 1m, legacyValues ? l.LegacyValue : l.OurValue ?? 0m))],
                [], standardPercent == 0m ? null : standardPercent))],
            [],
            [.. unit.Payors.Select((p, i) => new MathPayor(PrebillParity.PayorId(i), p.Share))],
            unit.Matters.Sum(m => m.SpreadDiscount) is var spread && spread != 0m ? new MathInvoiceDiscount(DiscountKind.FixedAmount, spread) : null));

    private static ParityResult Classify(ParityUnit unit, decimal standardPercent = 10m) =>
        PrebillParity.Classify(unit, Compute(unit, legacyValues: true, standardPercent), Compute(unit, legacyValues: false, standardPercent));

    private static ParityUnit Open(decimal time, decimal standard, IReadOnlyList<ParityLine> lines, IReadOnlyList<ParityPayor>? payors = null, decimal spread = 0m) =>
        new("rcr.pre_fatura:1", ParityUnitKind.Open, [new ParityMatter(M1, "103/0001", time, 0m, spread)], lines,
            payors ?? [new ParityPayor("103", 100m)], standard, time - standard - spread);

    private static ParityLine Line(Guid entry, decimal legacy, decimal? ours = null, string? outcome = null) =>
        new(entry.ToString(), entry, M1, legacy, ours ?? legacy, outcome);

    [Fact]
    public void Equal_when_every_amount_matches()
    {
        var result = Classify(Open(450m, 45m, [Line(E1, 225m), Line(E2, 225m)]));
        Assert.Equal(PrebillParityOutcome.Equal, result.Outcome);
        Assert.Equal(0, result.DifferingLines);
        var matter = Assert.Single(result.Amounts, a => a.Level == ParityLevel.Matter);
        Assert.Equal((450m, 450m, 0m, 45m), (matter.LegacyGross, matter.OurGross, matter.LegacyDiscounts, matter.OurDiscounts));
    }

    [Fact]
    public void Not_equal_when_the_prebill_total_is_not_the_sum_of_its_matters()
    {
        // VALOR_FAT_H 450.01 over Σ VALOR_H 450: every Matter, discount and Payor matches, the unit's total doesn't.
        var unit = Open(450m, 45m, [Line(E1, 225m), Line(E2, 225m)]) with { Total = 405.01m };
        Assert.Equal(PrebillParityOutcome.Differs, Classify(unit).Outcome);
    }

    [Fact]
    public void Payor_cent_on_an_open_prebill_is_predicted_from_sisjuri_formula()
    {
        // 236.25 at 50/50: SISJURI rounds each share (118.13 + 118.13); ours gives the cent back (118.12 + 118.13).
        var result = Classify(Open(236.25m, 23.63m, [Line(E1, 236.25m)], [new("1", 50m), new("2", 50m)]));
        Assert.Equal(PrebillParityOutcome.PayorCent, result.Outcome);
        Assert.All(result.Amounts.Where(a => a.Level == ParityLevel.Payor), a => Assert.True(a.Predicted));
        Assert.Equal(236.26m, result.Amounts.Where(a => a.Level == ParityLevel.Payor).Sum(a => a.LegacyGross));
        Assert.Equal(236.25m, result.Amounts.Where(a => a.Level == ParityLevel.Payor).Sum(a => a.OurGross));
    }

    [Fact]
    public void Payor_cent_on_invoices_uses_their_own_amounts()
    {
        var unit = Open(236.25m, 23.63m, [Line(E1, 236.25m)], [new("1/9003", 50m, 118.13m, 11.82m), new("1/9004", 50m, 118.13m, 11.81m)]) with
        {
            Kind = ParityUnitKind.Invoiced,
        };
        var result = Classify(unit);
        Assert.Equal(PrebillParityOutcome.PayorCent, result.Outcome);
        Assert.All(result.Amounts.Where(a => a.Level == ParityLevel.Payor), a => Assert.False(a.Predicted));
    }

    [Fact]
    public void Discount_remainder_when_only_the_spread_discount_is_a_cent_off()
    {
        // 100.00 spread over two Matters of 300 and 600 (33.33 + 66.67 here); SISJURI never gives the remainder back.
        var unit = new ParityUnit("rcr.pre_fatura:2", ParityUnitKind.Open,
            [new ParityMatter(M1, "103/0001", 300m, 0m, 33.33m), new ParityMatter(M2, "103/0002", 600m, 0m, 66.66m)],
            [Line(E1, 300m), new(E2.ToString(), E2, M2, 600m, 600m, null)], [new ParityPayor("103", 100m)], 0m, 799.01m);
        var replayed = PrebillMath.Compute(new(
            [new MathMatter(M1, "103/0001", [new MathTimeLine(Cfo, 300m, null, "BRL", 1m, 300m)], []),
             new MathMatter(M2, "103/0002", [new MathTimeLine(Cfo, 600m, null, "BRL", 1m, 600m)], [])],
            [], [new MathPayor(PrebillParity.PayorId(0), 100m)], new MathInvoiceDiscount(DiscountKind.FixedAmount, 100m)));
        // v1 doesn't replay the typed invoice discount (DESCONTOH, Spec §7.1 v1.1): the cent is not explained yet.
        Assert.Equal(PrebillParityOutcome.Differs, PrebillParity.Classify(unit, replayed, replayed).Outcome);
        var result = PrebillParity.Classify(unit with { InvoiceDiscountReplayed = true }, replayed, replayed);
        Assert.Equal(PrebillParityOutcome.DiscountRemainder, result.Outcome);
    }

    [Fact]
    public void Valuation_explained_when_lines_differ_only_by_explained_valuation_outcomes()
    {
        // SISJURI valued one entry 0 (legacy-zero) and stored the other at 210.006 (rounding); the pre-bill matches its own lines.
        var unit = Open(210.01m, 21m, [Line(E1, 0m, 210m, "valuation-legacy-zero"), Line(E2, 210.006m, 210m, "valuation-rounding")]);
        var result = Classify(unit);
        Assert.Equal(PrebillParityOutcome.ValuationExplained, result.Outcome);
        Assert.Equal(2, result.DifferingLines);
        Assert.Equal(["valuation-legacy-zero", "valuation-rounding"], result.Lines.Select(l => l.Outcome));
    }

    [Fact]
    public void Valuation_flagged_when_a_differing_line_is_unexplained()
    {
        var result = Classify(Open(450m, 45m, [Line(E1, 225m, 200m, "valuation-differs"), Line(E2, 225m)]));
        Assert.Equal(PrebillParityOutcome.ValuationFlagged, result.Outcome);
    }

    [Fact]
    public void Group_differs_when_the_lines_match_and_the_matter_does_not()
    {
        Assert.Equal(PrebillParityOutcome.GroupDiffers, Classify(Open(226m, 22.6m, [Line(E1, 225m)])).Outcome);
    }

    [Fact]
    public void Terms_changed_when_the_implied_discount_differs_from_the_caso_now()
    {
        var unit = Open(225m, 33.75m, [Line(E1, 225m)]) with { ImpliedStandardPercentDiffers = true };
        Assert.Equal(PrebillParityOutcome.TermsChanged, Classify(unit).Outcome);
        Assert.Equal(PrebillParityOutcome.Differs, Classify(unit with { ImpliedStandardPercentDiffers = false }).Outcome);
    }

    [Theory]
    [InlineData("1125", "168.75", "15")] // 15% of 1,125.00
    [InlineData("1000", "125", "12.5")] // one decimal
    [InlineData("2000.01", "300", "15")] // 15% of 2,000.01 rounds to 300.00
    public void Clean_percent_on_fees_of_a_thousand_or_more_with_one_decimal(string fees, string discount, string percent)
    {
        var inv = System.Globalization.CultureInfo.InvariantCulture;
        Assert.Equal(decimal.Parse(percent, inv), PrebillParity.CleanPercent(decimal.Parse(fees, inv), decimal.Parse(discount, inv)));
    }

    [Theory]
    [InlineData("225", "33.75")] // 15%, but on small fees almost any amount is some percentage
    [InlineData("225", "30.01")] // 13.34%: two decimals
    [InlineData("999.99", "150")] // under 1,000
    [InlineData("1125", "150.01")] // 13.33%: not one decimal
    [InlineData("1125", "150")] // 13.3% gives 149.63 back, not 150.00
    [InlineData("0", "0")]
    public void No_clean_percent_on_small_fees_or_more_than_one_decimal(string fees, string discount)
    {
        var inv = System.Globalization.CultureInfo.InvariantCulture;
        Assert.Null(PrebillParity.CleanPercent(decimal.Parse(fees, inv), decimal.Parse(discount, inv)));
    }

    [Fact]
    public void Legacy_value_typed_when_ours_equals_the_value_sisjuri_computed()
    {
        var unit = Open(200m, 20m, [Line(E1, 225m)]) with { Kind = ParityUnitKind.Invoiced, TypedTotal = 225m };
        Assert.Equal(PrebillParityOutcome.LegacyValueTyped, Classify(unit).Outcome);
    }

    [Fact]
    public void Missing_items_review_edits_and_out_of_scope_come_first()
    {
        var missing = Open(450m, 45m, [Line(E1, 225m), new("199999", null, M1, 225m, null, null)]);
        var result = Classify(missing);
        Assert.Equal(PrebillParityOutcome.ItemMissing, result.Outcome);
        Assert.Equal(PrebillParityOutcome.ItemMissing, Assert.Single(result.Lines).Outcome);
        Assert.Equal(PrebillParityOutcome.ReviewEditNotSynced, Classify(Open(225m, 22.5m, [Line(E1, 225m)]) with { ReviewEditNotSynced = true }).Outcome);
        var outOfScope = Classify(Open(225m, 22.5m, [Line(E1, 225m)]) with { OutOfScope = "flat-fee-services" });
        Assert.Equal((PrebillParityOutcome.OutOfScope, "flat-fee-services"), (outOfScope.Outcome, outOfScope.Reason));
    }

    [Fact]
    public void Keeps_at_most_200_differing_lines_and_counts_the_rest()
    {
        var lines = Enumerable.Range(1, 250).Select(i => new ParityLine(i.ToString(System.Globalization.CultureInfo.InvariantCulture),
            Guid.CreateVersion7(), M1, 10m, 9m, "valuation-differs")).ToList();
        var result = Classify(Open(2500m, 250m, lines));
        Assert.Equal(PrebillParity.LinesKept, result.Lines.Count);
        Assert.Equal(250, result.DifferingLines);
    }
}
