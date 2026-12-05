using LegalDesk.Modules.Billing.Domain;

namespace LegalDesk.Host.Api.Tests;

/// <summary>
/// The stored layers and the incremental recompute (docs/specs/prebill-review.md §3.8, §4 "How it is tested"): over 3,000 seeded random
/// Pre-bills (raw and two-decimal values, odd Payor shares with own discounts, percentage and fixed discounts, invoice discounts, caps,
/// Valor mínimo and Misto periods with late ones, split by month), each followed by random acts (an edit of minutes and value, a change of
/// billed-as, of day, a removal, an addition, a transfer), the layers kept by difference equal a full run of the money function over
/// the current lines to the cent after every act: sections, discount lines, Payor × Matter, Payor totals and the Pre-bill's totals.
/// The on-read split of every section adds up to the stored Payor totals, and the money function on the groups equals it on the lines.
/// </summary>
public sealed class PrebillLayersTests
{
    private static readonly DateOnly[] Months = [new(2026, 9, 1), new(2026, 10, 1)];

    [Fact]
    public void Incremental_layers_equal_a_full_run_after_every_act()
    {
        var random = new Random(20261202);
        var spanning = 0;
        for (var run = 0; run < 3000; run++)
        {
            var bill = RandomBill(random);
            spanning += bill.Terms.SpansMatters ? 1 : 0;
            // The terms go through their stored form (prebill.math_terms), as the recompute reads them.
            var terms = PrebillMathTerms.FromJson(bill.Terms.ToJson());
            var store = Store.Of(terms, bill.Lines);
            store.AssertEquals(terms, bill.Lines, $"run {run}, generated");

            var acts = random.Next(1, 7);
            for (var a = 0; a < acts; a++)
            {
                var (before, after) = RandomAct(random, bill);
                if (before is null && after is null)
                {
                    continue;
                }

                store.Apply(terms, PrebillGroups.Deltas([(before is null ? null : Grouped(terms, before), after is null ? null : Grouped(terms, after))]));
                store.AssertEquals(terms, bill.Lines, $"run {run}, act {a}");
            }
        }

        Assert.InRange(spanning, 500, 2900); // both paths are exercised: local (by difference) and the whole re-spread
    }

    /// <summary>The money function on the stored groups equals it on the lines themselves (each line a <see cref="MathTimeLine"/>).</summary>
    [Fact]
    public void Groups_compute_exactly_as_lines()
    {
        var random = new Random(55);
        for (var run = 0; run < 3000; run++)
        {
            var bill = RandomBill(random);
            var groups = PrebillGroups.Aggregate(bill.Lines.Select(l => Grouped(bill.Terms, l)));
            var fromGroups = PrebillLayers.Compute(bill.Terms, groups);

            // The same input, but each line on its own.
            var order = bill.Terms.Matters.Select(m => m.MatterId).ToList();
            var periods = bill.Terms.Periods is { } p ? PeriodAdjustments.Compute(p, order, groups) : [];
            var split = bill.Terms.DiscountsByMonth is not null;
            var matters = bill.Terms.Matters.Select(m =>
            {
                var adjusted = periods.SelectMany(o => o.Parts.Where(x => x.Matter == m.MatterId).Select(x => (x.Amount, o.Period.From))).ToList();
                var mine = (bill.Terms.Instalments ?? []).Where(i => i.MatterId == m.MatterId).ToList();
                return new MathMatter(m.MatterId, m.Code,
                    [.. bill.Lines.Where(l => l.Matter == m.MatterId).Select(l => new MathTimeLine(l.BilledAs, l.Rate, null, "BRL", l.Factor, l.Value, Start(l.Day))
                    {
                        RoundingPeriod = bill.Terms.Periods?.RoundingPeriodOf(l.Day),
                    })],
                    [.. mine.Select(i => i.Amount)], m.DiscountPercent,
                    split ? [.. mine.Select(i => i.Month!.Value)] : null,
                    split ? m.DiscountByMonth?.ToDictionary(x => x.Month, x => x.Percent) : null,
                    adjusted.Count > 0 ? [.. adjusted.Select(x => x.Amount)] : null,
                    split && adjusted.Count > 0 ? [.. adjusted.Select(x => x.From)] : null);
            }).ToList();
            var byId = bill.Terms.Discounts.ToDictionary(d => d.Id);
            var input = new PrebillMathInput(matters, bill.Terms.Discounts, bill.Terms.Payors, bill.Terms.InvoiceDiscount,
                bill.Terms.DiscountsByMonth?.ToDictionary(x => x.Month, x => (IReadOnlyList<MathDiscount>)[.. x.Ids.Select(id => byId[id])]), bill.Terms.Cap);
            var fromLines = PrebillMath.Compute(input);

            Assert.Equal(fromLines.Matters, fromGroups.Math.Matters);
            Assert.Equal(fromLines.Discounts, fromGroups.Math.Discounts);
            Assert.Equal(fromLines.Payors, fromGroups.Math.Payors);
            Assert.Equal(fromLines.Totals, fromGroups.Math.Totals);
            Assert.Equal(fromLines.Cap?.Lines, fromGroups.Math.Cap?.Lines);
            Assert.Equal(fromLines.Groups.Select(g => (g.MatterId, g.BilledAs, g.Amount, g.Lines)).Order(), fromGroups.Math.Groups.Select(g => (g.MatterId, g.BilledAs, g.Amount, g.Lines)).Order());

            // Each stored row's amount: its part of its group's rounded amount, adding up to the Matter's time.
            var amounts = PrebillGroups.Amounts(groups);
            foreach (var m in fromGroups.Math.Matters)
            {
                Assert.Equal(m.Time, groups.Where(g => g.Key.MatterId == m.MatterId).Sum(g => amounts[g.Key]));
            }
        }
    }

    [Fact]
    public void Group_key_hash_is_stable_and_ignores_trailing_zeros()
    {
        var matter = Guid.Parse("0196f1a0-0000-7000-8000-000000000001");
        var billedAs = Guid.Parse("0196f1a0-0000-7000-8000-000000000002");
        var a = new PrebillGroupKey(matter, billedAs, 150m, null, "BRL", 1m, Months[0], null);
        var b = a with { Rate = 150.000000m, Factor = 1.0000000000m };
        Assert.Equal(a, b);
        Assert.Equal(a.Hash(), b.Hash());
        Assert.Equal(64, a.Hash().Length);
        Assert.NotEqual(a.Hash(), (a with { Month = Months[1] }).Hash());
        Assert.NotEqual(a.Hash(), (a with { RoundingPeriod = Months[0] }).Hash());
    }

    /// <summary>
    /// A rounding group is one Matter, billed-as Professional, rate, Invoice Category, currency and factor (PE §3.6 step 1): two groups
    /// that differ only in their Invoice Category are two rows of the unique index, so their keys' texts differ.
    /// </summary>
    [Fact]
    public void Group_key_hash_tells_Invoice_Categories_apart()
    {
        var a = new PrebillGroupKey(Guid.NewGuid(), Guid.NewGuid(), 150m, null, "BRL", 1m, Months[0], null);
        var b = a with { InvoiceCategoryId = Guid.NewGuid() };
        Assert.NotEqual(a.Hash(), b.Hash());
        Assert.NotEqual(b.Hash(), (b with { InvoiceCategoryId = Guid.NewGuid() }).Hash());
    }

    /// <summary>
    /// The stored groups kept by difference (prebill-review.md §3.8.2 step 4): a group left with no line is gone, and an act whose
    /// "before" isn't in the stored groups is refused rather than leaving a group with fewer than no lines.
    /// </summary>
    [Fact]
    public void Group_deltas_remove_empty_groups_and_refuse_a_before_that_was_never_stored()
    {
        var key = new PrebillGroupKey(Guid.NewGuid(), Guid.NewGuid(), 400m, null, "BRL", 1m, Months[0], null);
        var groups = new Dictionary<PrebillGroupKey, StoredGroup> { [key] = new(key, 2, 120, 800m) };
        PrebillGroups.Apply(groups, [new GroupDelta(key, -1, -60, -400m)]);
        Assert.Equal(new StoredGroup(key, 1, 60, 400m), groups[key]);
        PrebillGroups.Apply(groups, [new GroupDelta(key, -1, -60, -400m)]);
        Assert.Empty(groups);
        Assert.Throws<InvalidOperationException>(() => PrebillGroups.Apply(groups, [new GroupDelta(key, -1, -60, -400m)]));
    }

    /// <summary>
    /// A group's amount over its months (prebill-review.md §3.1 <c>prebill_group.amount</c>): Round(Σ × factor) of the whole group, spread
    /// by the months' exact sums with the leftover-cent rule (BA §3 step 7): 0,003 in each of three months is 0,009, which rounds to 0,01;
    /// each month's part rounds to 0,00, and the leftover cent goes to the largest month, ties to the earliest: January.
    /// </summary>
    [Fact]
    public void A_group_amount_spreads_over_its_months_with_ties_to_the_earliest()
    {
        var january = new PrebillGroupKey(Guid.NewGuid(), Guid.NewGuid(), 0.3m, null, "BRL", 1m, new(2027, 1, 1), null);
        var (february, march) = (january with { Month = new(2027, 2, 1) }, january with { Month = new(2027, 3, 1) });
        var amounts = PrebillGroups.Amounts([new StoredGroup(march, 1, 1, 0.003m), new StoredGroup(january, 1, 1, 0.003m), new StoredGroup(february, 1, 1, 0.003m)]);
        Assert.Equal((0.01m, 0m, 0m), (amounts[january], amounts[february], amounts[march]));
    }

    /// <summary>The period a day's time is rounded in (billing-methods-m3.md §3.3): the period holding the day, first and last day included.</summary>
    [Fact]
    public void A_day_belongs_to_the_period_that_holds_it()
    {
        var terms = PeriodTermsOf(false, [
            new PeriodTerm(Guid.NewGuid(), new(2027, 1, 1), new(2027, 3, 31), false),
            new PeriodTerm(Guid.NewGuid(), new(2027, 4, 1), new(2027, 6, 30), false)]);
        Assert.Equal(new DateOnly(2027, 1, 1), terms.RoundingPeriodOf(new(2027, 1, 1)));
        Assert.Equal(new DateOnly(2027, 1, 1), terms.RoundingPeriodOf(new(2027, 3, 31)));
        Assert.Equal(new DateOnly(2027, 4, 1), terms.RoundingPeriodOf(new(2027, 4, 1)));
        Assert.Equal(new DateOnly(2027, 4, 1), terms.RoundingPeriodOf(new(2027, 6, 30)));
        Assert.Null(terms.RoundingPeriodOf(new(2026, 12, 31)));
        Assert.Null(terms.RoundingPeriodOf(new(2027, 7, 1)));
    }

    /// <summary>
    /// Each period's adjustment (billing-methods-m3.md §3.3 as built; m3b §3.3 and §5 example 1). A corrected minimum is the period's own
    /// base, not the terms': 10.120,47 against 8.000,00 of hours is a complement of 2.120,47. A period with no hours bills its minimum on
    /// the lead Matter. A late period bills only the difference its late entries make, never below zero, and is left out without any.
    /// </summary>
    [Fact]
    public void Period_adjustments_follow_the_period_base_the_lead_Matter_and_late_differences()
    {
        var (m1, m2, cf) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        var (q1, q2, q3) = (new DateOnly(2027, 1, 1), new DateOnly(2027, 4, 1), new DateOnly(2027, 7, 1));
        StoredGroup Hours(Guid matter, DateOnly period, decimal value, int minutes) =>
            new(new PrebillGroupKey(matter, cf, 400m, null, "BRL", 1m, period, period), 1, minutes, value);

        var corrected = new PeriodTerm(Guid.NewGuid(), q1, new(2027, 3, 31), false, Base: 10120.47m);
        var empty = new PeriodTerm(Guid.NewGuid(), q2, new(2027, 6, 30), false);
        var lateWithEntries = new PeriodTerm(Guid.NewGuid(), q3, new(2027, 9, 30), true, BeforeHours: 8000m, BeforeMinutes: 1200, BeforeBilled: 10000m);
        var lateWithout = new PeriodTerm(Guid.NewGuid(), new(2026, 10, 1), new(2026, 12, 31), true, BeforeHours: 9000m, BeforeMinutes: 1350, BeforeBilled: 10000m);
        var terms = PeriodTermsOf(false, [corrected, empty, lateWithEntries, lateWithout], m2);
        var outcomes = PeriodAdjustments.Compute(terms, [m1, m2], [Hours(m1, q1, 8000m, 1200), Hours(m1, q3, 3000m, 450)]);

        Assert.Equal([corrected.Id, empty.Id, lateWithEntries.Id], outcomes.Select(o => o.Period.Id));
        Assert.Equal((10120.47m, 2120.47m), (outcomes[0].Computed.Billed, outcomes[0].Adjustment));
        Assert.Equal([(m1, 2120.47m)], outcomes[0].Parts);
        Assert.Equal([(m2, 10000m)], outcomes[1].Parts);

        // 8.000,00 billed at 10.000,00 before; 3.000,00 late → 11.000,00 now: the late entries bill 1.000,00, so the adjustment is −2.000,00.
        Assert.Equal((11000m, -2000m), (outcomes[2].Computed.Billed, outcomes[2].Adjustment));

        // 1.000,00 late on a period that billed its minimum with 8.000,00 of hours: still 10.000,00, so the late entries bill 0,00.
        var under = PeriodAdjustments.Compute(terms with { Periods = [lateWithEntries] }, [m1, m2], [Hours(m1, q3, 1000m, 150)]);
        Assert.Equal(-1000m, under.Single().Adjustment);
    }

    /// <summary>
    /// The adjustment line's text (billing-methods-m3.md §3.2-3.3; m3b §3.3 "Memória da correção"): the period, what it bills and its
    /// terms, with the hours in cents; the correction trace only on the period's first line, never repeated on each Matter's share.
    /// </summary>
    [Fact]
    public void Adjustment_lines_describe_the_period_and_carry_the_correction_once()
    {
        var (m1, m2) = (Guid.NewGuid(), Guid.NewGuid());
        var trace = new CorrectionTrace(Correction.IndexKind, "IPCA-F", 10000m, new(2026, 1, 1), new(2027, 1, 1), 12, [], 1.0490702075m, 10490.70m);
        var period = new PeriodTerm(Guid.NewGuid(), new(2027, 1, 1), new(2027, 3, 31), false, Base: 10490.70m, Correction: trace);
        var terms = PeriodTermsOf(false, [period]);
        var computed = MinimumFee.Compute(terms.Minimum!, 10490.70m, 8000m, 1200);
        var outcome = new PeriodOutcome(period, computed, computed.Adjustment, [(m1, 1245.35m), (m2, 1245.35m)]);

        var details = PeriodAdjustments.Details(terms, outcome);
        Assert.Equal(2, details.Count);
        var first = System.Text.Json.Nodes.JsonNode.Parse(details[0])!;
        Assert.Equal(("2027-01-01/2027-03-31", "Plain", 10490.70m, "8000.00"),
            ((string)first["period"]!, (string)first["variant"]!, (decimal)first["minimum"]!, first["hours"]!.ToJsonString()));
        Assert.Equal(("index", "IPCA-F", 10490.70m), ((string)first["correction"]!["kind"]!, (string)first["correction"]!["index"]!, (decimal)first["correction"]!["corrected"]!));
        Assert.Null(System.Text.Json.Nodes.JsonNode.Parse(details[1])!["correction"]);
        Assert.Equal((string)first["period"]!, (string)System.Text.Json.Nodes.JsonNode.Parse(details[1])!["period"]!);

        // Without a correction every line reads the same; without parts there is no line.
        var plain = outcome with { Period = period with { Correction = null } };
        Assert.Equal(PeriodAdjustments.Details(terms, plain)[0], PeriodAdjustments.Details(terms, plain)[1]);
        Assert.Empty(PeriodAdjustments.Details(terms, outcome with { Parts = [] }));

        // Misto: the allowance and the excess (example 2: 60 h included, 66 h worth 33.000,00 → 3.000,00).
        var uncorrected = period with { Base = null, Correction = null };
        var mixed = PeriodTermsOf(true, [uncorrected]);
        var excess = ExcessFee.Compute(mixed.Excess!, 33000m, 3960);
        var text = System.Text.Json.Nodes.JsonNode.Parse(PeriodAdjustments.Detail(mixed, new PeriodOutcome(uncorrected, excess, excess.Adjustment, [(m1, excess.Adjustment)])))!;
        Assert.Equal(("Hours", 3000m, 60m), ((string)text["allowanceKind"]!, (decimal)text["excess"]!, (decimal)text["allowanceHours"]!));
        Assert.Null(text["variant"]);
        Assert.Null(text["correction"]);
    }

    /// <summary>
    /// The stored terms are the money function's input less the lines (prebill-review.md §3.8): the recompute from them and the stored
    /// groups gives what emission computed. Instalments keep their reference month, null where the input had none.
    /// </summary>
    [Fact]
    public void Stored_terms_recompute_what_emission_computed()
    {
        var (a, b, cf, payor) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        // Matter A: 1.000,00 of time, instalments 500,00 and 300,00, its own 10 % → gross 1.800,00, net 1.620,00. Matter B: 400,00.
        var input = new PrebillMathInput(
            [
                new MathMatter(a, "1", [new MathTimeLine(cf, 200m, null, "BRL", 1m, 1000m, Months[0])], [500m, 300m], 10m, InstalmentMonths: [Months[0]]),
                new MathMatter(b, "2", [new MathTimeLine(cf, 200m, null, "BRL", 1m, 400m, Months[0])], []),
            ],
            [], [new MathPayor(payor, 100m)]);
        var terms = PrebillMathTerms.Of(input, null);
        Assert.Equal([new InstalmentAmount(a, 500m, Months[0]), new InstalmentAmount(a, 300m, null)], terms.Instalments);
        Assert.Equal([(a, "1", (decimal?)10m), (b, "2", null)], terms.Matters.Select(m => (m.MatterId, m.Code, m.DiscountPercent)));

        var groups = PrebillGroups.Aggregate([
            new GroupedLine(new PrebillGroupKey(a, cf, 200m, null, "BRL", 1m, Months[0], null), 300, 1000m),
            new GroupedLine(new PrebillGroupKey(b, cf, 200m, null, "BRL", 1m, Months[0], null), 120, 400m)]);
        var recomputed = PrebillLayers.Compute(PrebillMathTerms.FromJson(terms.ToJson()), groups).Math;
        Assert.Equal(new PrebillTotals(2200m, 180m, 2020m), recomputed.Totals);
        Assert.Equal(PrebillMath.Compute(input).Matters, recomputed.Matters);

        // A section alone (terms that don't span Matters, §3.8.4), from terms with no instalments at all.
        var alone = PrebillLayers.Compute(terms with { Instalments = null }, groups, new HashSet<Guid> { b }).Math;
        Assert.Equal([new MatterAmounts(b, 400m, 0m, 400m, 0m, 400m)], alone.Matters);
        Assert.Throws<ArgumentNullException>(() => PrebillMathTerms.Of(null!, null));
    }

    /// <summary>
    /// The recompute refuses what would bill the wrong amount (prebill-review.md §3.8.4): one section alone when the terms spread over
    /// every Matter, a group of a Matter that isn't a section, and a period adjustment on a lead Matter with no section.
    /// </summary>
    [Fact]
    public void The_recompute_refuses_inconsistent_layers()
    {
        var (a, outsider, cf) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        var terms = new PrebillMathTerms([new TermsMatter(a, "1")], [], [new MathPayor(Guid.NewGuid(), 100m)]);
        var group = new StoredGroup(new PrebillGroupKey(a, cf, 200m, null, "BRL", 1m, Months[0], null), 1, 60, 200m);

        Assert.Throws<InvalidOperationException>(() => PrebillLayers.Compute(terms with { Cap = new MathCap(null, 0m, 100m, false) }, [group], new HashSet<Guid> { a }));
        Assert.Throws<InvalidOperationException>(() => PrebillLayers.Compute(terms, [group with { Key = group.Key with { MatterId = outsider } }]));
        var minimum = terms with { Periods = PeriodTermsOf(false, [new PeriodTerm(Guid.NewGuid(), new(2026, 9, 1), new(2026, 9, 30), false)], outsider) };
        Assert.Throws<InvalidOperationException>(() => PrebillLayers.Compute(minimum, []));
        Assert.Throws<ArgumentNullException>(() => PrebillLayers.Compute(null!, []));
    }

    /// <summary>
    /// A discount line as stored (prebill-emission.md §3.1 "Discount line"): an arrangement discount prints its label in the invoice
    /// language and is itemised or not as the arrangement says.
    /// </summary>
    [Fact]
    public void Discount_rows_print_the_arrangement_label_and_itemisation()
    {
        var (matter, discountId) = (Guid.NewGuid(), Guid.NewGuid());
        var terms = new PrebillMathTerms([new TermsMatter(matter, "1")], [], [], Labels: [new DiscountLabel(discountId.ToString(), "Desconto de parceria", false)]);
        var labels = PrebillDiscountRows.Labels(terms);
        var line = new DiscountLine(matter, null, DiscountSource.Arrangement, discountId.ToString(), DiscountKind.Percentage, 10m, 1000m, 100m, 2, Months[0]);
        Assert.Equal(new PrebillDraftDiscount(matter, null, "arrangement", discountId, "Desconto de parceria", 10m, 1000m, 100m, false, 2, Months[0]),
            PrebillDiscountRows.Draft(line, labels));
        Assert.Empty(PrebillDiscountRows.Labels(terms with { Labels = null }));
    }

    private static PeriodTerms PeriodTermsOf(bool mixed, IReadOnlyList<PeriodTerm> periods, Guid lead = default) =>
        new(mixed, mixed ? null : new MinimumTerms { Variant = MinimumVariant.Plain }, 10000m,
            mixed ? new ExcessTerms { FrequencyMonths = 3, AllowanceKind = AllowanceKind.Hours, AllowanceHours = 60m } : null, lead, periods);

    /// <summary>A Pre-bill's state as the layers keep it: groups, sections with their lines, Payor rows and totals, Pre-bill totals.</summary>
    private sealed class Store
    {
        public Dictionary<PrebillGroupKey, StoredGroup> Groups { get; } = [];
        public Dictionary<Guid, MatterAmounts> Sections { get; } = [];
        public Dictionary<Guid, List<DiscountLine>> Lines { get; } = [];
        public Dictionary<(Guid Payor, Guid Matter), PayorAmount> PayorRows { get; } = [];
        public Dictionary<Guid, (decimal Gross, decimal Discounts)> PayorTotals { get; } = [];
        public (decimal Gross, decimal Discounts, decimal Net) Totals { get; set; }

        public static Store Of(PrebillMathTerms terms, IEnumerable<Line> lines)
        {
            var store = new Store();
            foreach (var g in PrebillGroups.Aggregate(lines.Select(l => Grouped(terms, l))))
            {
                store.Groups[g.Key] = g;
            }

            store.Respread(terms);
            return store;
        }

        /// <summary>An act's difference to the groups, then the recompute the spec prescribes for these terms (§3.8.2, §3.8.4).</summary>
        public void Apply(PrebillMathTerms terms, IReadOnlyList<GroupDelta> deltas)
        {
            PrebillGroups.Apply(Groups, deltas);
            if (terms.SpansMatters)
            {
                Respread(terms);
                return;
            }

            // Local: only the touched sections, from their groups; Payor and Pre-bill totals by difference.
            var touched = deltas.Select(d => d.Key.MatterId).ToHashSet();
            var result = PrebillLayers.Compute(terms, [.. Groups.Values.Where(g => touched.Contains(g.Key.MatterId))], touched).Math;
            var (gross, discounts, net) = Totals;
            foreach (var m in result.Matters)
            {
                var old = Sections[m.MatterId];
                gross += m.Gross - old.Gross;
                discounts += m.Discounts - old.Discounts;
                net += m.Net - old.Net;
                Sections[m.MatterId] = m;
                Lines[m.MatterId] = [.. result.Discounts.Where(d => d.MatterId == m.MatterId)];
            }

            foreach (var p in result.Payors)
            {
                var old = PayorRows[(p.PayorId, p.MatterId)];
                var total = PayorTotals[p.PayorId];
                PayorTotals[p.PayorId] = (total.Gross + p.Gross - old.Gross, total.Discounts + p.Discounts - old.Discounts);
                PayorRows[(p.PayorId, p.MatterId)] = p;
            }

            Totals = (gross, discounts, net);
        }

        /// <summary>The whole Pre-bill from its groups (the background re-spread, §3.8.4).</summary>
        private void Respread(PrebillMathTerms terms)
        {
            var result = PrebillLayers.Compute(terms, [.. Groups.Values]).Math;
            Sections.Clear();
            Lines.Clear();
            PayorRows.Clear();
            PayorTotals.Clear();
            foreach (var m in result.Matters)
            {
                Sections[m.MatterId] = m;
                Lines[m.MatterId] = [.. result.Discounts.Where(d => d.MatterId == m.MatterId)];
            }

            foreach (var p in result.Payors)
            {
                PayorRows[(p.PayorId, p.MatterId)] = p;
                var total = PayorTotals.GetValueOrDefault(p.PayorId);
                PayorTotals[p.PayorId] = (total.Gross + p.Gross, total.Discounts + p.Discounts);
            }

            Totals = (result.Totals.Gross, result.Totals.Discounts, result.Totals.Net);
        }

        public void AssertEquals(PrebillMathTerms terms, IEnumerable<Line> lines, string where)
        {
            var full = PrebillLayers.Compute(terms, PrebillGroups.Aggregate(lines.Select(l => Grouped(terms, l)))).Math;
            Assert.True(full.Matters.Count == Sections.Count, where);
            foreach (var m in full.Matters)
            {
                Assert.True(m == Sections[m.MatterId], $"{where}: section {m} != {Sections[m.MatterId]}");
                Assert.Equal(full.Discounts.Where(d => d.MatterId == m.MatterId), Lines[m.MatterId]);
            }

            foreach (var p in full.Payors)
            {
                Assert.True(p == PayorRows[(p.PayorId, p.MatterId)], $"{where}: {p} != {PayorRows[(p.PayorId, p.MatterId)]}");
            }

            foreach (var payor in terms.Payors)
            {
                var rows = full.Payors.Where(p => p.PayorId == payor.PayorId).ToList();
                Assert.True((rows.Sum(r => r.Gross), rows.Sum(r => r.Discounts)) == PayorTotals[payor.PayorId], $"{where}: Payor total");
            }

            Assert.True((full.Totals.Gross, full.Totals.Discounts, full.Totals.Net) == Totals, $"{where}: totals {full.Totals} != {Totals}");

            // The on-read split (§3.8.9): each stored section split alone gives its Payor rows; per Payor they add up to the totals.
            var own = terms.InvoiceDiscount is not { Replace: true } && terms.Payors.Any(p => p.DiscountPercent is not null);
            var sums = new Dictionary<Guid, (decimal Gross, decimal Discounts)>();
            foreach (var (matterId, section) in Sections)
            {
                var stored = Lines[matterId];
                var split = PrebillMath.SplitSection(section.Gross, stored.Where(l => l.PayorId is null).Select(l => PrebillMath.AsSplit(l, own)), terms.Payors, own);
                for (var p = 0; p < terms.Payors.Count; p++)
                {
                    var id = terms.Payors[p].PayorId;
                    var discounts = split.Discounts[p] + stored.Where(l => l.PayorId == id).Sum(l => l.Amount);
                    Assert.True(PayorRows[(id, matterId)].Gross == split.Gross[p] && PayorRows[(id, matterId)].Discounts == discounts, $"{where}: on-read split");
                    var acc = sums.GetValueOrDefault(id);
                    sums[id] = (acc.Gross + split.Gross[p], acc.Discounts + discounts);
                }
            }

            foreach (var payor in terms.Payors)
            {
                Assert.True(sums[payor.PayorId] == PayorTotals[payor.PayorId], $"{where}: on-read split per Payor");
            }
        }
    }

    private sealed record Line(Guid Id, Guid Matter, Guid BilledAs, decimal Rate, decimal Factor, DateOnly Day, int Minutes, decimal Value);

    private sealed record Bill(PrebillMathTerms Terms, List<Line> Lines, List<Guid> Matters, List<Guid> Professionals);

    private static GroupedLine Grouped(PrebillMathTerms terms, Line l) =>
        new(new PrebillGroupKey(l.Matter, l.BilledAs, l.Rate, null, "BRL", l.Factor, Start(l.Day), terms.Periods?.RoundingPeriodOf(l.Day)), l.Minutes, l.Value);

    private static Guid Id(Random random)
    {
        var bytes = new byte[16];
        random.NextBytes(bytes);
        return new Guid(bytes);
    }

    private static DateOnly Start(DateOnly day) => new(day.Year, day.Month, 1);

    private static decimal Value(Random random, bool raw) =>
        raw ? random.Next(0, 2_000_000_000) / 1_000_000m : random.Next(0, 500_000) / 100m;

    private static Line RandomLine(Random random, Bill bill, Guid matter, bool raw) => new(
        Id(random), matter, bill.Professionals[random.Next(bill.Professionals.Count)], new[] { 150m, 233.33m, 410.5m }[random.Next(3)],
        random.Next(4) == 0 ? 0.1834567891m : 1m, Months[random.Next(Months.Length)].AddDays(random.Next(28)), random.Next(1, 40) * 6, Value(random, raw));

    private static Bill RandomBill(Random random)
    {
        var raw = random.Next(2) == 0;
        var matters = Enumerable.Range(0, random.Next(1, 6)).Select(_ => Id(random)).ToList();
        var professionals = Enumerable.Range(0, 3).Select(_ => Id(random)).ToList();
        var bill = new Bill(null!, [], matters, professionals);
        foreach (var m in matters)
        {
            var count = random.Next(0, 12);
            for (var i = 0; i < count; i++)
            {
                bill.Lines.Add(RandomLine(random, bill, m, raw));
            }
        }

        // Payors with odd shares adding up to 100, some with their own discount.
        var payorCount = random.Next(0, 5);
        var shares = new List<decimal>();
        var left = 100m;
        for (var p = 0; p < payorCount; p++)
        {
            var share = p == payorCount - 1 ? left : Math.Min(left, random.Next(1, 6000) / 100m);
            shares.Add(share);
            left -= share;
        }

        var payors = shares.Select(s => new MathPayor(Id(random), s, random.Next(4) == 0 ? random.Next(0, 2500) / 100m : null)).ToList();

        var discounts = new List<MathDiscount>();
        if (random.Next(2) == 0)
        {
            discounts.Add(new MathDiscount("std", DiscountKind.Percentage, random.Next(0, 3000) / 100m, Standard: true));
        }

        if (random.Next(3) == 0)
        {
            discounts.Add(new MathDiscount("after", DiscountKind.Percentage, random.Next(-500, 1500) / 100m, DiscountBase.AfterAbove,
                Matters: random.Next(2) == 0 ? [matters[0]] : null));
        }

        if (random.Next(3) == 0)
        {
            discounts.Add(new MathDiscount("fixed", DiscountKind.FixedAmount, random.Next(0, 50_000) / 100m, random.Next(2) == 0 ? DiscountBase.Gross : DiscountBase.AfterAbove));
        }

        var split = random.Next(3) == 0;
        var termsMatters = matters.Select((m, n) =>
        {
            decimal? own = random.Next(4) == 0 ? random.Next(0, 2000) / 100m : null;
            return new TermsMatter(m, $"M{n:000}", own, split ? [.. Months.Select(x => new MonthPercent(x, random.Next(3) == 0 ? random.Next(0, 2000) / 100m : null))] : null);
        }).ToList();
        var byMonth = split ? Months.Select(x => new MonthDiscounts(x, [.. discounts.Where(_ => random.Next(3) > 0).Select(d => d.Id)])).ToList() : null;

        var instalments = new List<InstalmentAmount>();
        if (random.Next(4) == 0)
        {
            instalments.Add(new InstalmentAmount(matters[random.Next(matters.Count)], random.Next(1, 300_000) / 100m, split ? Months[random.Next(Months.Length)] : null));
        }

        MathInvoiceDiscount? invoice = random.Next(6) == 0
            ? new MathInvoiceDiscount(random.Next(2) == 0 ? DiscountKind.Percentage : DiscountKind.FixedAmount, random.Next(0, 2000) / 100m, random.Next(2) == 0)
            : null;
        MathCap? cap = random.Next(5) == 0
            ? new MathCap(random.Next(2) == 0 ? random.Next(0, 2_000_000) / 100m : null, random.Next(0, 300_000) / 100m,
                random.Next(2) == 0 ? random.Next(-1000, 3_000_000) / 100m : null, true)
            : null;

        PeriodTerms? periods = null;
        if (cap is null && random.Next(4) == 0)
        {
            var mixed = random.Next(2) == 0;
            var periodList = Months.Select((x, n) => n == 0 && random.Next(3) == 0
                ? new PeriodTerm(Id(random), x, x.AddMonths(1).AddDays(-1), true, random.Next(0, 300_000) / 100m, random.Next(0, 3000), random.Next(0, 400_000) / 100m)
                : new PeriodTerm(Id(random), x, x.AddMonths(1).AddDays(-1), false)).ToList();
            periods = mixed
                ? new PeriodTerms(true, null, 0m, random.Next(2) == 0
                    ? new ExcessTerms { FrequencyMonths = 1, AllowanceKind = AllowanceKind.Value, AllowanceValue = random.Next(0, 500_000) / 100m }
                    : new ExcessTerms { FrequencyMonths = 1, AllowanceKind = AllowanceKind.Hours, AllowanceHours = random.Next(0, 20) },
                    matters[0], periodList)
                : new PeriodTerms(false, random.Next(3) switch
                {
                    0 => new MinimumTerms { Variant = MinimumVariant.Plain },
                    1 => new MinimumTerms { Variant = MinimumVariant.MinimumDiscount, DiscountPercent = random.Next(0, 5000) / 100m },
                    _ => new MinimumTerms { Variant = MinimumVariant.HourAllowance, AllowanceHours = random.Next(0, 20) },
                }, random.Next(0, 800_000) / 100m, null, matters[0], periodList);
        }

        var terms = new PrebillMathTerms(termsMatters, discounts, payors, byMonth, invoice, cap, instalments, periods);
        return bill with { Terms = terms };
    }

    /// <summary>One random act on a line: (its facts before, after); null before for an addition, null after for a removal.</summary>
    private static (Line? Before, Line? After) RandomAct(Random random, Bill bill)
    {
        var raw = random.Next(2) == 0;
        if (bill.Lines.Count == 0 || random.Next(6) == 0)
        {
            var added = RandomLine(random, bill, bill.Matters[random.Next(bill.Matters.Count)], raw);
            bill.Lines.Add(added);
            return (null, added);
        }

        var index = random.Next(bill.Lines.Count);
        var before = bill.Lines[index];
        Line? after = random.Next(6) switch
        {
            0 => before with { Minutes = random.Next(0, 40) * 6, Value = Value(random, raw) }, // Billable Time and its new value
            1 => before with { BilledAs = bill.Professionals[random.Next(bill.Professionals.Count)], Rate = 233.33m, Value = Value(random, raw) },
            2 => before with { Day = Months[random.Next(Months.Length)].AddDays(random.Next(28)) },
            3 => null, // write-off, defer or remove: off the Pre-bill
            4 => before with { Matter = bill.Matters[random.Next(bill.Matters.Count)] }, // transfer within the Pre-bill
            _ => before with { Value = 0m, Minutes = 0 }, // Zerar
        };

        if (after is null)
        {
            bill.Lines.RemoveAt(index);
        }
        else
        {
            bill.Lines[index] = after;
        }

        return (before, after);
    }
}
