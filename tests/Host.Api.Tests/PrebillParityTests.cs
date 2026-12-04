using LegalDesk.Modules.Billing.Domain;
using LegalDesk.Modules.Billing.Preload;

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
    private static PrebillMathResult Compute(ParityUnit unit, bool legacyValues, decimal standardPercent = 10m, MathCap? cap = null) =>
        PrebillMath.Compute(new(
            [.. unit.Matters.Select(m => new MathMatter(m.MatterId, m.Code,
                [.. unit.Lines.Where(l => l.MatterId == m.MatterId && l.EntryId is not null)
                    .Select(l => new MathTimeLine(Cfo, 450m, null, "BRL", 1m, legacyValues ? l.LegacyValue : l.OurValue ?? 0m))],
                [], standardPercent == 0m ? null : standardPercent))],
            [],
            [.. unit.Payors.Select((p, i) => new MathPayor(PrebillParity.PayorId(i), p.Share))],
            unit.Matters.Sum(m => m.SpreadDiscount) is var spread && spread != 0m ? new MathInvoiceDiscount(DiscountKind.FixedAmount, spread) : null, Cap: cap));

    private static ParityResult Classify(ParityUnit unit, decimal standardPercent = 10m, MathCap? cap = null) =>
        PrebillParity.Classify(unit, Compute(unit, legacyValues: true, standardPercent, cap), Compute(unit, legacyValues: false, standardPercent, cap));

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
    public void A_capped_unit_replays_the_cap_its_amounts_imply_and_is_equal_on_one_matter()
    {
        // billing-methods-m3.md §6: SISJURI's per-invoice cap of 1.000,00 cut 400,00 off 1.400,00 (SALDOFATPROXFAT), then 10% on the
        // 1.000,00 billed. Replayed with the cap the amounts imply (B = 1.400,00 − 400,00 as the cap, nothing carried): the same.
        var unit = new ParityUnit("rcr.pre_fatura:2", ParityUnitKind.Open, [new ParityMatter(M1, "103/0001", 1400m, 0m, 0m, Caps: -400m)],
            [Line(E1, 700m), Line(E2, 700m)], [new ParityPayor("103", 100m)], 100m, 900m);
        var result = Classify(unit, cap: new MathCap(1000m, 0m, null, true));
        Assert.Equal(PrebillParityOutcome.Equal, result.Outcome);
        var matter = Assert.Single(result.Amounts, a => a.Level == ParityLevel.Matter);
        Assert.Equal((1000m, 1000m), (matter.LegacyGross, matter.OurGross));
    }

    [Fact]
    public void A_capped_unit_whose_cut_sisjuri_took_from_one_caso_is_cap_per_caso()
    {
        // Two Casos: SISJURI caps 103/1's own 1.400,00 at 1.000,00 (cut 400,00) and leaves 103/2's 600,00; the platform cuts the same
        // 400,00 from the arrangement's 2.000,00, spread by fees (280,00 / 120,00). Same total, other split: explained, not differs.
        var lines = new[] { Line(E1, 1400m), new ParityLine(E2.ToString(), E2, M2, 600m, 600m, null) };
        var unit = new ParityUnit("rcr.pre_fatura:3", ParityUnitKind.Open,
            [new ParityMatter(M1, "103/0001", 1400m, 0m, 0m, Caps: -400m), new ParityMatter(M2, "103/0002", 600m, 0m, 0m)],
            lines, [new ParityPayor("103", 100m)], 160m, 1440m);
        var result = Classify(unit, cap: new MathCap(1600m, 0m, null, true));
        Assert.Equal(PrebillParityOutcome.CapPerCaso, result.Outcome);
        Assert.Equal([(1000m, 1120m), (600m, 480m)],
            result.Amounts.Where(a => a.Level == ParityLevel.Matter).Select(a => (a.LegacyGross, a.OurGross)));
    }

    [Fact]
    public void A_capped_unit_whose_cap_total_differs_is_flagged()
    {
        // One Matter, SISJURI's cut 400,00 but the replayed cap cuts 300,00: nothing explains it.
        var unit = new ParityUnit("rcr.pre_fatura:4", ParityUnitKind.Open, [new ParityMatter(M1, "103/0001", 1400m, 0m, 0m, Caps: -400m)],
            [Line(E1, 1400m)], [new ParityPayor("103", 100m)], 100m, 900m);
        Assert.Equal(PrebillParityOutcome.Differs, Classify(unit, cap: new MathCap(1100m, 0m, null, true)).Outcome);
    }

    /// <summary>The independent cap check (billing-methods-m3.md §6): SISJURI's state rebuilt as of the pre-bill, both rules compared.</summary>
    private static string CapCheck(
        (string Caso, decimal Time, decimal InvoiceCut, decimal Draw, decimal Excess)[] pastas, decimal? overall = null, decimal opening = 0m,
        decimal? invoice = null, decimal consumed = 0m, decimal carried = 0m, bool multipayerGroup = false, string? capCurrency = null,
        (string Caso, decimal? Overall, decimal? Invoice)? second = null) =>
        LegalDesk.Modules.Billing.Preload.PrebillParityPreload.CapCheck(
            new DateTime(2025, 9, 1), "BRL", multipayerGroup, pastas,
            new Dictionary<string, (string?, decimal?, decimal, decimal?)>
            {
                ["103/1"] = (capCurrency, overall, opening, invoice),
                [second?.Caso ?? "-"] = (null, second?.Overall, 0m, second?.Invoice),
            },
            billWhenExhausted: true, (_, _) => consumed, (_, _) => carried);

    [Fact]
    public void The_cap_check_finds_the_same_cut_when_both_rules_agree()
    {
        // Invoice cap 1.000,00, overall 5.000,00 with 4.700,00 consumed: 1.400,00 → cut 400,00, then 1.000,00 over 300,00 left → 700,00.
        Assert.Equal("same", CapCheck([("103/1", 1400m, 400m, 0m, 700m)], overall: 5000m, opening: 4000m, consumed: 700m, invoice: 1000m));
    }

    [Fact]
    public void The_cap_check_names_sisjuris_skipped_multipayer_draw()
    {
        // 600,00 under a 1.000,00 cap with 300,00 carried: a cap group's multi-payer pre-bill drew nothing in SISJURI (OBJ:12888); ours draws.
        Assert.Equal("invoice-cap-multipayer-draw", CapCheck([("103/1", 600m, 0m, 0m, 0m)], invoice: 1000m, carried: 300m, multipayerGroup: true));
        Assert.Equal("same", CapCheck([("103/1", 600m, 0m, 300m, 0m)], invoice: 1000m, carried: 300m));
    }

    [Fact]
    public void The_cap_check_names_sisjuris_per_caso_cap()
    {
        // Two capped Casos: SISJURI cut 103/1's 1.400,00 to its own 1.000,00 and left 103/2's 600,00 under its cap; the platform caps the
        // Pre-bill's 2.000,00 at the mother's 1.000,00: another total, explained by SISJURI's per-Caso cap.
        Assert.Equal("invoice-cap-per-caso", CapCheck([("103/1", 1400m, 400m, 0m, 0m), ("103/2", 600m, 0m, 0m, 0m)], invoice: 1000m, second: ("103/2", null, 1000m)));
    }

    [Fact]
    public void A_cap_explanation_holds_only_when_it_accounts_for_the_whole_difference()
    {
        // The multi-payer skip with an overall cap too: 600,00 under a 1.000,00 cap, 300,00 carried, 100,00 left of the overall cap. SISJURI
        // drew nothing and cut 500,00; the platform, drawing nothing as well, cuts 500,00 too: the skip is the whole difference.
        Assert.Equal("invoice-cap-multipayer-draw",
            CapCheck([("103/1", 600m, 0m, 0m, 500m)], overall: 1000m, consumed: 900m, invoice: 1000m, carried: 300m, multipayerGroup: true));

        // The same with SISJURI's overall cut a cent off (within what the rebuild tolerates): the skip doesn't explain that cent.
        Assert.Equal("differs",
            CapCheck([("103/1", 600m, 0m, 0m, 500.01m)], overall: 1000m, consumed: 900m, invoice: 1000m, carried: 300m, multipayerGroup: true));

        // Two Casos with SISJURI's cut a cent off: the per-Caso cap alone gives 400,00, not 400,01.
        Assert.Equal("differs",
            CapCheck([("103/1", 1400m, 400.01m, 0m, 0m), ("103/2", 600m, 0m, 0m, 0m)], invoice: 1000m, second: ("103/2", null, 1000m)));
    }

    [Fact]
    public void The_cap_check_flags_what_neither_rule_explains_and_says_when_it_cannot_rebuild_the_state()
    {
        // SISJURI's own rule on the rebuilt state gives its amounts (cut 400,00), yet the platform's differs on one Caso: impossible with one
        // rule, so a recorded cut of 300,00 that SISJURI's rule doesn't give either is history-unknown (terms changed since, say).
        Assert.Equal("history-unknown", CapCheck([("103/1", 1400m, 300m, 0m, 0m)], invoice: 1000m));
        Assert.Equal("not-checked:conversion", CapCheck([("103/1", 1400m, 400m, 0m, 0m)], invoice: 1000m, capCurrency: "USD"));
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

    [Fact]
    public void A_corrected_instalment_is_explained_only_when_SISJURI_billed_its_base_or_its_stored_value()
    {
        // Base 1.000,00, stored corrected 1.050,00, ours 1.080,00 (billing-methods-m3b.md §6.3).
        var corrected = new PrebillParityPreload.OurInstalment(Guid.Empty, M1, 1080m, 1000m, 1050m, Corrected: true);
        Assert.Null(PrebillParityPreload.InstalmentOutcome(1080m, corrected));
        Assert.Equal(PrebillParityOutcome.CorrectionNotApplied, PrebillParityPreload.InstalmentOutcome(1000m, corrected));
        Assert.Equal(PrebillParityOutcome.CorrectionNotApplied, PrebillParityPreload.InstalmentOutcome(1050m, corrected));
        Assert.Null(PrebillParityPreload.InstalmentOutcome(1234.56m, corrected)); // any other amount: prebill-differs

        var missing = corrected with { Amount = 1050m, Corrected = false, MissingMonth = true };
        Assert.Equal(PrebillParityOutcome.CorrectionMissingMonth, PrebillParityPreload.InstalmentOutcome(1000m, missing));
        Assert.Equal(PrebillParityOutcome.CorrectionMissingMonth, PrebillParityPreload.InstalmentOutcome(1050m, missing)); // equal amounts still name the missing month
        Assert.Null(PrebillParityPreload.InstalmentOutcome(1066.66m, missing));

        var uncorrected = new PrebillParityPreload.OurInstalment(Guid.Empty, M1, 1000m, 1000m, 1000m);
        Assert.Null(PrebillParityPreload.InstalmentOutcome(1050m, uncorrected));
    }
}
