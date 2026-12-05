using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using LegalDesk.Modules.Billing.Domain;

namespace LegalDesk.Host.Api.Tests;

/// <summary>
/// The Pre-bill money function (ADR-0055 §4): tests/conformance/prebill-math.json, and property tests over seeded random
/// Pre-bills checking that every split reconciles to the cent.
/// </summary>
public sealed class PrebillMathTests
{
    private static readonly JsonNode File = JsonNode.Parse(System.IO.File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "conformance", "prebill-math.json")))!;

    public static TheoryData<string> Cases() => [.. File["cases"]!.AsArray().Select(c => (string)c!["name"]!)];

    [Theory]
    [MemberData(nameof(Cases))]
    public void Conformance(string name)
    {
        var c = File["cases"]!.AsArray().Single(x => (string)x!["name"]! == name)!;
        var input = c["input"]!;
        var names = new Dictionary<Guid, string>();
        Guid Id(string n)
        {
            var id = new Guid(MD5.HashData(Encoding.UTF8.GetBytes(n)));
            names[id] = n;
            return id;
        }

        var matters = input["matters"]!.AsArray().Select(m => new MathMatter(
            Id((string)m!["id"]!), (string)m["id"]!,
            (m["time"]?.AsArray() ?? []).Select(t => new MathTimeLine(
                Id((string)t!["billedAs"]!), D(t["rate"]), (string?)t["invoiceCategory"], (string?)t["rateCurrency"] ?? "BRL", t["factor"] is null ? 1m : D(t["factor"]), D(t["value"]),
                t["month"] is null ? null : Month(t["month"]))).ToList(),
            (m["instalments"]?.AsArray() ?? []).Select(D).ToList(),
            m["matterDiscount"] is null ? null : D(m["matterDiscount"]),
            m["instalmentMonths"]?.AsArray().Select(Month).ToList(),
            m["matterDiscountByMonth"]?.AsObject().ToDictionary(x => Month(JsonValue.Create(x.Key)), x => x.Value is null ? (decimal?)null : D(x.Value)),
            m["adjustments"]?.AsArray().Select(D).ToList(),
            m["adjustmentMonths"]?.AsArray().Select(Month).ToList())).ToList();
        var discounts = input["discounts"]!.AsArray().Select(d => new MathDiscount(
            (string)d!["id"]!, Enum.Parse<DiscountKind>((string)d["kind"]!), D(d["value"]),
            d["base"] is null ? DiscountBase.Gross : Enum.Parse<DiscountBase>((string)d["base"]!),
            d["matters"]?.AsArray().Select(x => Id((string)x!)).ToList(), (bool?)d["standard"] ?? false)).ToList();
        var payors = input["payors"]!.AsArray().Select(p => new MathPayor(Id((string)p!["id"]!), D(p["share"]), p["discount"] is null ? null : D(p["discount"]))).ToList();
        var invoice = input["invoiceDiscount"] is { } i
            ? new MathInvoiceDiscount(Enum.Parse<DiscountKind>((string)i["kind"]!), D(i["value"]), (bool?)i["replace"] ?? true)
            : null;

        var byMonth = input["discountsByMonth"]?.AsObject().ToDictionary(
            x => Month(JsonValue.Create(x.Key)), x => (IReadOnlyList<MathDiscount>)x.Value!.AsArray().Select(id => discounts.Single(d => d.Id == (string)id!)).ToList());

        var cap = input["cap"] is { } k
            ? new MathCap(k["invoiceCap"] is null ? null : D(k["invoiceCap"]), k["carried"] is null ? 0m : D(k["carried"]),
                k["remaining"] is null ? null : D(k["remaining"]), (bool?)k["billWhenExhausted"] ?? false)
            : null;

        var result = PrebillMath.Compute(new PrebillMathInput(matters, discounts, payors, invoice, byMonth, cap));

        var expected = c["expected"]!;
        Assert.Equal(Strings(expected["groups"]), result.Groups.Select(g => $"{names[g.MatterId]}/{names[g.BilledAs]} {M(g.Amount)}"));
        Assert.Equal(Strings(expected["matters"]), result.Matters.Select(m => $"{names[m.MatterId]} {M(m.Gross)} {M(m.Discounts)} {M(m.Net)}"));
        Assert.Equal(Strings(expected["discounts"]), result.Discounts.Select(d =>
            $"{names[d.MatterId]} {(d.PayorId is { } p ? names[p] : "-")} {d.Source} {d.DiscountId ?? "-"} {M(d.Amount)}{(d.Month is { } month ? " " + month.ToString("yyyy-MM", CultureInfo.InvariantCulture) : "")}"));
        Assert.Equal(Strings(expected["payors"]), result.Payors.Select(p => $"{names[p.PayorId]} {names[p.MatterId]} {M(p.Gross)} {M(p.Discounts)} {M(p.Net)}"));
        Assert.Equal((string)expected["totals"]!, $"{M(result.Totals.Gross)} {M(result.Totals.Discounts)} {M(result.Totals.Net)}");
        Assert.Equal(Strings(expected["issues"]), result.Issues.Select(x => $"{x.Code}{(x.MatterId is { } m ? " " + names[m] : "")}"));
        if (expected["cap"] is { } capped)
        {
            // fees billed reserve carry draw, then the lines "Matter Kind amount".
            Assert.Equal((string)capped["outcome"]!, $"{M(result.Cap!.Fees)} {M(result.Cap.Billed)} {M(result.Cap.Reserve)} {M(result.Cap.Carry)} {M(result.Cap.Draw)}");
            Assert.Equal(Strings(capped["lines"]), result.Cap.Lines.Select(l => $"{names[l.MatterId]} {l.Kind} {M(l.Amount)}"));
        }
        else
        {
            Assert.Equal(cap is null, result.Cap is null);
        }
    }

    [Fact]
    public void Spread_gives_the_remainder_to_the_largest_base_and_ties_to_the_earliest()
    {
        Assert.Equal(new[] { 33.34m, 33.33m, 33.33m }, Allocation.Spread(100m, [1000m, 1000m, 1000m]));
        Assert.Equal(new[] { 50.00m, 50.01m }, Allocation.Spread(100.01m, [50m, 50m])); // 50,01 + 50,01 = 100,02: −0,01 to the first
        Assert.Equal(new[] { 666.67m, 333.33m }, Allocation.Spread(1000m, [10000m, 5000m]));
        Assert.Equal(new[] { 0.01m, 0m }, Allocation.Spread(0.01m, [0m, 0m]));
        Assert.Equal(new[] { -33.34m, -33.33m, -33.33m }, Allocation.Spread(-100m, [1m, 1m, 1m]));

        // 0,02 over four equal shares: 0,01 each rounds to 0,04; the two cents go back from the first two, never below zero.
        Assert.Equal(new[] { 0m, 0m, 0.01m, 0.01m }, Allocation.Spread(0.02m, [25m, 25m, 25m, 25m]));
        Assert.Equal(new[] { 0m, 0m, -0.01m, -0.01m }, Allocation.Spread(-0.02m, [25m, 25m, 25m, 25m]));

        // An amount with more than two decimals is rounded to the cent first, so the spread always ends.
        Assert.Equal(new[] { 33.34m, 33.33m, 33.33m }, Allocation.Spread(100.004m, [1m, 1m, 1m]));

        // Ties go to the earliest parts however many there are (a sort that kept no order would scatter the cents): 1,00 over 40 equal
        // parts rounds to 0,03 each, Σ 1,20; the −0,20 comes back from the first 20.
        Assert.Equal([.. Enumerable.Repeat(0.02m, 20), .. Enumerable.Repeat(0.03m, 20)], Allocation.Spread(1m, [.. Enumerable.Repeat(1m, 40)]));

        // Never past zero with bases of both signs too (credits): −0,01 over [−1, −1, 0] rounds to −0,01 + −0,01 + 0, Σ −0,02; the +0,01
        // goes first to the largest base, the 0, where it would make a positive part of a negative amount: it skips it for the next.
        Assert.Equal(new[] { 0m, -0.01m, 0m }, Allocation.Spread(-0.01m, [-1m, -1m, 0m]));
    }

    /// <summary>Spread never crosses zero and always adds up, over 20,000 seeded random cases with tiny amounts and many parts.</summary>
    [Fact]
    public void Spread_parts_keep_the_amount_sign_and_add_up()
    {
        var random = new Random(35);
        for (var run = 0; run < 20_000; run++)
        {
            var amount = random.Next(-500, 501) / 100m;
            var bases = Enumerable.Range(0, random.Next(1, 9)).Select(_ => (decimal)random.Next(0, 4) * 25m).ToList();
            var parts = Allocation.Spread(amount, bases);
            Assert.Equal(amount, parts.Sum());
            Assert.All(parts, p => Assert.True(Math.Sign(p) == 0 || Math.Sign(p) == Math.Sign(amount), $"{p} of {amount} over [{string.Join(",", bases)}]"));
        }
    }

    /// <summary>
    /// Properties over 3,000 seeded random Pre-bills (raw and two-decimal values, 1-6 Matters, 1-4 Payors with odd shares,
    /// percentage and fixed discounts, Payor discounts): every amount has two decimals, groups add up to the Matter's time,
    /// Payors add up to their Matter for gross and discounts, discount lines add up to the Matter's discounts, and the totals
    /// are the sums. A fixed seed keeps failures reproducible.
    /// </summary>
    [Fact]
    public void Every_split_reconciles_to_the_cent()
    {
        var random = new Random(20261201);
        for (var run = 0; run < 3000; run++)
        {
            var input = RandomInput(random);
            var r = PrebillMath.Compute(input);
            var all = r.Groups.Select(g => g.Amount).Concat(r.Discounts.Select(d => d.Amount)).Concat(r.Payors.SelectMany(p => new[] { p.Gross, p.Discounts, p.Net }));
            Assert.All(all, a => Assert.Equal(a, Math.Round(a, 2)));
            foreach (var m in r.Matters)
            {
                Assert.Equal(m.Time, r.Groups.Where(g => g.MatterId == m.MatterId).Sum(g => g.Amount));
                Assert.Equal(m.Gross, m.Time + m.Instalments);
                Assert.Equal(m.Gross, r.Payors.Where(p => p.MatterId == m.MatterId).Sum(p => p.Gross));
                Assert.Equal(m.Discounts, r.Payors.Where(p => p.MatterId == m.MatterId).Sum(p => p.Discounts));
                Assert.Equal(m.Discounts, r.Discounts.Where(d => d.MatterId == m.MatterId).Sum(d => d.Amount));
                Assert.Equal(m.Net, m.Gross - m.Discounts);
            }

            Assert.Equal(r.Totals.Gross, r.Matters.Sum(m => m.Gross));
            Assert.Equal(r.Totals.Discounts, r.Discounts.Sum(d => d.Amount));
            Assert.Equal(r.Totals.Net, r.Payors.Sum(p => p.Net));
            Assert.Equal(r.Issues.Count == 0, r.Matters.All(m => m.Discounts <= m.Gross) && r.Payors.All(p => p.Discounts <= p.Gross));
            Assert.All(r.Payors, p => Assert.True(p.Gross >= 0m, "A Payor's share of a positive gross is never negative."));
        }
    }

    /// <summary>
    /// Dated discounts (owner decision 7C, spec §3.6 step 3), over 3,000 seeded random Pre-bills split by month: the rounding groups
    /// are those of the same Pre-bill not split; every split still reconciles to the cent; a split line names a month of its Matter;
    /// a month only takes the discounts in force in it. And a Pre-bill of a single month split by month computes exactly as one not split.
    /// </summary>
    [Fact]
    public void Discounts_split_by_month_reconcile_and_one_month_is_the_same_as_none()
    {
        var random = new Random(7);
        var monthsAll = new[] { new DateOnly(2026, 8, 1), new DateOnly(2026, 9, 1), new DateOnly(2026, 10, 1) };
        for (var run = 0; run < 3000; run++)
        {
            var undated = RandomInput(random);
            var count = random.Next(1, 4);
            var months = monthsAll.Take(count).ToArray();
            var matters = undated.Matters.Select(m => m with
            {
                Time = [.. m.Time.Select(t => t with { Month = months[random.Next(count)] })],
                InstalmentMonths = [.. m.Instalments.Select(_ => months[random.Next(count)])],
                MatterDiscountByMonth = months.ToDictionary(x => x, _ => random.Next(3) == 0 ? random.Next(0, 3000) / 100m : (decimal?)null),
            }).ToList();
            var byMonth = months.ToDictionary(x => x, x => (IReadOnlyList<MathDiscount>)undated.Discounts.Where(d => random.Next(3) > 0).ToList());
            var r = PrebillMath.Compute(undated with { Matters = matters, DiscountsByMonth = byMonth });

            Assert.Equal(PrebillMath.Compute(undated).Groups, r.Groups);
            Assert.All(r.Discounts.Where(d => d.Source == DiscountSource.Arrangement), d => Assert.Contains(byMonth[d.Month!.Value], x => x.Id == d.DiscountId));
            Assert.All(r.Discounts.Where(d => d.Source != DiscountSource.Invoice), d => Assert.NotNull(d.Month));
            foreach (var m in r.Matters)
            {
                var matter = matters.Single(x => x.MatterId == m.MatterId);
                var own = matter.Time.Select(t => t.Month!.Value).Concat(matter.InstalmentMonths!).ToHashSet();
                Assert.All(r.Discounts.Where(d => d.MatterId == m.MatterId && d.Month is not null && own.Count > 0), d => Assert.Contains(d.Month!.Value, own));
                Assert.Equal(m.Gross, r.Payors.Where(p => p.MatterId == m.MatterId).Sum(p => p.Gross));
                Assert.Equal(m.Discounts, r.Payors.Where(p => p.MatterId == m.MatterId).Sum(p => p.Discounts));
                Assert.Equal(m.Discounts, r.Discounts.Where(d => d.MatterId == m.MatterId).Sum(d => d.Amount));
            }

            Assert.All(r.Discounts, d => Assert.Equal(d.Amount, Math.Round(d.Amount, 2)));
            Assert.Equal(r.Totals.Discounts, r.Discounts.Sum(d => d.Amount));

            // One month: the same as not split (same discounts, the Matter's own discount as its single value).
            var one = monthsAll[1];
            var single = undated with
            {
                Matters = [.. undated.Matters.Select(m => m with
                {
                    Time = [.. m.Time.Select(t => t with { Month = one })],
                    InstalmentMonths = [.. m.Instalments.Select(_ => one)],
                    MatterDiscountByMonth = new Dictionary<DateOnly, decimal?> { [one] = m.MatterDiscountPercent },
                })],
                DiscountsByMonth = new Dictionary<DateOnly, IReadOnlyList<MathDiscount>> { [one] = undated.Discounts },
            };
            var a = PrebillMath.Compute(undated);
            var b = PrebillMath.Compute(single);
            Assert.Equal(a.Matters, b.Matters);
            Assert.Equal(a.Payors, b.Payors);
            Assert.Equal(a.Totals, b.Totals);
            Assert.Equal(a.Discounts, b.Discounts.Select(d => d with { Month = null }));
        }
    }

    /// <summary>
    /// The caps (billing-methods-m3.md §3.4-3.5) over 5,000 seeded random Pre-bills, a third of them split by month: the outcome is the
    /// scalar rule written out on its own (per-invoice cap first, then the overall cap on the result); the lines add up to the cut, draw
    /// and overall cut per kind and to each Matter's cap amount; no Matter's fees go below zero; the billed amount never exceeds either
    /// cap; and every split still reconciles to the cent.
    /// </summary>
    [Fact]
    public void Caps_follow_the_rule_and_reconcile_to_the_cent()
    {
        var random = new Random(20261202);
        var months = new[] { new DateOnly(2026, 9, 1), new DateOnly(2026, 10, 1) };
        for (var run = 0; run < 5000; run++)
        {
            var input = RandomInput(random) with { InvoiceDiscount = null };
            input = input with { Matters = [.. input.Matters.Select(m => m with { Instalments = [] })] }; // caps are on hourly methods
            if (random.Next(3) == 0)
            {
                input = input with
                {
                    Matters = [.. input.Matters.Select(m => m with { Time = [.. m.Time.Select(t => t with { Month = months[random.Next(2)] })] })],
                    DiscountsByMonth = months.ToDictionary(x => x, x => (IReadOnlyList<MathDiscount>)input.Discounts.Where(_ => random.Next(3) > 0).ToList()),
                };
            }

            var fees = PrebillMath.Compute(input).Matters.Sum(m => m.Gross);
            decimal? Amount(int cents) => random.Next(3) == 0 ? null : random.Next(-1, cents) / 100m;
            var cap = new MathCap(Amount(2_000_000), random.Next(2) == 0 ? 0m : random.Next(0, 1_000_000) / 100m, Amount(3_000_000), random.Next(2) == 0);
            var r = PrebillMath.Compute(input with { Cap = cap });

            // The rule, written out.
            var (carry, draw) = (0m, 0m);
            if (cap.InvoiceCap is { } invoiceCap)
            {
                var limit = Math.Max(invoiceCap, 0m);
                (carry, draw) = fees >= limit ? (fees - limit, 0m) : (0m, Math.Min(limit - fees, cap.Carried));
            }

            var billed = fees - carry + draw;
            var reserve = 0m;
            var exhausted = false;
            if (cap.Remaining is { } remaining)
            {
                var left = Math.Max(remaining, 0m);
                exhausted = left == 0m && billed > 0m && !cap.BillWhenExhausted;
                billed = Math.Min(billed, left);
                reserve = billed;
            }

            var outcome = r.Cap!;
            Assert.Equal((fees, billed, reserve, carry, draw), (outcome.Fees, outcome.Billed, outcome.Reserve, outcome.Carry, outcome.Draw));
            Assert.Equal(-carry, outcome.Lines.Where(l => l.Kind == CapLineKind.InvoiceCapExcess).Sum(l => l.Amount));
            Assert.Equal(draw, outcome.Lines.Where(l => l.Kind == CapLineKind.CarriedBalanceDraw).Sum(l => l.Amount));
            Assert.Equal(billed - (fees - carry + draw), outcome.Lines.Where(l => l.Kind == CapLineKind.OverallCapExcess).Sum(l => l.Amount));
            Assert.Equal(billed, r.Matters.Sum(m => m.Gross));
            Assert.Equal(exhausted, r.Issues.Any(i => i.Code == PrebillMath.CapExhausted));
            Assert.All(outcome.Lines, l => Assert.Equal(l.Amount, Math.Round(l.Amount, 2)));
            foreach (var m in r.Matters)
            {
                Assert.Equal(m.Caps, outcome.Lines.Where(l => l.MatterId == m.MatterId).Sum(l => l.Amount));
                Assert.Equal(m.Gross, m.Time + m.Instalments + m.Adjustments + m.Caps);
                Assert.True(m.Gross >= 0m, $"Matter fees {m.Gross} below zero after the caps.");
                Assert.Equal(m.Gross, r.Payors.Where(p => p.MatterId == m.MatterId).Sum(p => p.Gross));
                Assert.Equal(m.Discounts, r.Payors.Where(p => p.MatterId == m.MatterId).Sum(p => p.Discounts));
                Assert.Equal(m.Discounts, r.Discounts.Where(d => d.MatterId == m.MatterId).Sum(d => d.Amount));
            }

            Assert.Equal(r.Totals.Gross, r.Matters.Sum(m => m.Gross));
            Assert.Equal(r.Totals.Net, r.Payors.Sum(p => p.Net));
        }
    }

    /// <summary>A cut never takes a part past zero, even where the leftover-cent rule alone would (tiny bases, many parts).</summary>
    [Fact]
    public void A_cap_cut_never_takes_a_part_below_zero()
    {
        var random = new Random(12);
        for (var run = 0; run < 20_000; run++)
        {
            var bases = Enumerable.Range(0, random.Next(1, 9)).Select(_ => random.Next(0, 6) / 100m).ToArray();
            var total = bases.Sum();
            var cut = -random.Next(0, (int)(total * 100) + 1) / 100m;
            var parts = PrebillMath.Bounded(cut, bases);
            Assert.Equal(cut, parts.Sum());
            for (var i = 0; i < parts.Length; i++)
            {
                Assert.InRange(parts[i], -bases[i], 0m);
            }
        }
    }

    /// <summary>
    /// The memory budget of prebill-emission.md §4 for the function, measured without a clock: 10,000 lines allocate a bounded
    /// amount (accumulators per rounding group, not per line). The wall-clock budget (≤ 10 ms) is the performance suite's.
    /// </summary>
    [Fact]
    public void Ten_thousand_lines_allocate_per_group_not_per_line()
    {
        var professionals = Enumerable.Range(0, 40).Select(_ => Guid.NewGuid()).ToList();
        var matters = Enumerable.Range(0, 20).Select(m => new MathMatter(Guid.NewGuid(), m.ToString("D4", CultureInfo.InvariantCulture),
            Enumerable.Range(0, 500).Select(i => new MathTimeLine(professionals[i % 40], 400m + (i % 3), null, "BRL", 1m, 123.4567891234m)).ToList(), [])).ToList();
        var input = new PrebillMathInput(matters, [new MathDiscount("s", DiscountKind.Percentage, 10m, Standard: true), new MathDiscount("f", DiscountKind.FixedAmount, 1000m)],
            [new MathPayor(Guid.NewGuid(), 33.33m), new MathPayor(Guid.NewGuid(), 33.33m), new MathPayor(Guid.NewGuid(), 33.34m, 5m)]);
        PrebillMath.Compute(input); // warm up
        var before = GC.GetAllocatedBytesForCurrentThread();
        var result = PrebillMath.Compute(input);
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.Equal(20 * 120, result.Groups.Count); // 40 Professionals × 3 rates per Matter, one accumulator each
        Assert.True(allocated < 2_000_000, $"{allocated:N0} bytes for 10,000 lines");

        // Split by month (spec §3.6 step 3): an accumulator per group and month, still not per line.
        var sep = new DateOnly(2026, 9, 1);
        var oct = new DateOnly(2026, 10, 1);
        var split = input with
        {
            Matters = [.. matters.Select(m => m with { Time = [.. m.Time.Select((t, i) => t with { Month = i % 2 == 0 ? sep : oct })] })],
            DiscountsByMonth = new Dictionary<DateOnly, IReadOnlyList<MathDiscount>> { [sep] = [input.Discounts[0]], [oct] = input.Discounts },
        };
        PrebillMath.Compute(split); // warm up
        before = GC.GetAllocatedBytesForCurrentThread();
        result = PrebillMath.Compute(split);
        allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.Equal(20 * 120, result.Groups.Count);
        Assert.True(allocated < 4_000_000, $"{allocated:N0} bytes for 10,000 lines split over two months");
    }

    /// <summary>
    /// The split on read (prebill-review §3.8.9) equals the full run, to the cent, over 5,000 seeded random Pre-bills: 1-6 Matters,
    /// 1-4 Payors with odd shares and own discounts, percentage (gross and after-above), fixed and Matter discounts, invoice discounts
    /// that replace the percentages or add to them, caps, and Pre-bills split by month. Each Matter's stored rows (its section's gross,
    /// its discount lines as emission stores them, the Payor totals) give back the run's Payor rows of that Matter.
    /// </summary>
    [Fact]
    public void The_split_on_read_equals_the_full_run_for_every_Matter()
    {
        var random = new Random(20261203);
        var months = new[] { new DateOnly(2026, 9, 1), new DateOnly(2026, 10, 1) };
        var now = DateTimeOffset.UnixEpoch;
        for (var run = 0; run < 5000; run++)
        {
            var input = RandomInput(random);
            if (random.Next(3) == 0)
            {
                input = input with
                {
                    Matters = [.. input.Matters.Select(m => m with { Time = [.. m.Time.Select(t => t with { Month = months[random.Next(2)] })], Instalments = [] })],
                    DiscountsByMonth = months.ToDictionary(x => x, x => (IReadOnlyList<MathDiscount>)input.Discounts.Where(_ => random.Next(3) > 0).ToList()),
                };
            }

            if (random.Next(3) == 0 && input.InvoiceDiscount is null)
            {
                decimal? Amount(int cents) => random.Next(3) == 0 ? null : random.Next(-1, cents) / 100m;
                input = input with
                {
                    Matters = [.. input.Matters.Select(m => m with { Instalments = [] })],
                    Cap = new MathCap(Amount(2_000_000), random.Next(2) == 0 ? 0m : random.Next(0, 1_000_000) / 100m, Amount(3_000_000), true),
                };
            }

            var r = PrebillMath.Compute(input);
            var prebillId = Guid.NewGuid();
            var positions = input.Payors.Select((p, i) => (p.PayorId, Position: i + 1)).ToDictionary(x => x.PayorId, x => x.Position);
            var totals = PrebillPayorTotal.Of(prebillId,
                r.Payors.Select(p => new PrebillDraftPayorAmount(p.PayorId, positions[p.PayorId], p.MatterId, "Fees", p.Gross, p.Discounts)),
                input.Payors.ToDictionary(p => p.PayorId, p => new SnapshotPayor(Guid.NewGuid(), p.Share, p.DiscountPercent)), now).ToList();
            var stored = r.Discounts.Select(d => PrebillDiscount.Create(prebillId, new PrebillDraftDiscount(
                d.MatterId, d.PayorId, d.Source.ToString().ToLowerInvariant(), null, d.Source.ToString(), d.Percent, d.Base, d.Amount, true, d.Order, d.Month), now)).ToList();
            foreach (var m in r.Matters)
            {
                var split = PrebillPayorSplit.Of(m.Gross, [.. stored.Where(d => d.MatterId == m.MatterId)], totals);
                Assert.Equal(
                    r.Payors.Where(p => p.MatterId == m.MatterId).Select(p => (p.Gross, p.Discounts)),
                    split.Select(x => (x.Gross, x.Discounts)));
                // The Issuance's itemised split (invoices.md §3.2): each line's parts add up to the same Payor amounts, to the cent.
                var itemised = PrebillPayorSplit.Itemised(m.Gross, [.. stored.Where(d => d.MatterId == m.MatterId)], totals);
                Assert.Equal(split.Select(x => (x.Gross, x.Discounts)), itemised.Select(x => (x.Gross, x.Discounts.Sum(d => d.Amount))));
            }

            Assert.Equal(totals.Select(t => (t.Gross, t.Discounts)), totals.Select((t, i) => (
                r.Matters.Sum(m => PrebillPayorSplit.Of(m.Gross, [.. stored.Where(d => d.MatterId == m.MatterId)], totals)[i].Gross),
                r.Matters.Sum(m => PrebillPayorSplit.Of(m.Gross, [.. stored.Where(d => d.MatterId == m.MatterId)], totals)[i].Discounts))));
        }
    }

    /// <summary>
    /// invoices.md Example 3: a net of 1.000,01 split 50/50 gives each Payor <c>Money.Round(500,005)</c> = 500,01, Σ 1.000,02; the −0,01
    /// goes to the largest share, tied, so to the first Payor: 500,00 and 500,01, Σ 1.000,01. The Issuance's itemised split agrees.
    /// </summary>
    [Fact]
    public void Example_3_the_cent_of_a_50_50_split_goes_to_the_first_Payor()
    {
        var now = DateTimeOffset.UnixEpoch;
        var prebillId = Guid.NewGuid();
        var matter = Guid.NewGuid();
        Guid a = Guid.NewGuid(), b = Guid.NewGuid();
        var input = new PrebillMathInput([new MathMatter(matter, "0001", [], [1000.01m])], [], [new MathPayor(a, 50m, null), new MathPayor(b, 50m, null)]);
        var r = PrebillMath.Compute(input);
        Assert.Equal([500.00m, 500.01m], r.Payors.Select(p => p.Gross));
        var totals = PrebillPayorTotal.Of(prebillId,
            r.Payors.Select((p, i) => new PrebillDraftPayorAmount(p.PayorId, i + 1, p.MatterId, "Fees", p.Gross, p.Discounts)),
            new Dictionary<Guid, SnapshotPayor> { [a] = new(Guid.NewGuid(), 50m, null), [b] = new(Guid.NewGuid(), 50m, null) }, now).ToList();
        var itemised = PrebillPayorSplit.Itemised(1000.01m, [], totals);
        Assert.Equal([500.00m, 500.01m], itemised.Select(x => x.Gross));
        Assert.All(itemised, x => Assert.Empty(x.Discounts));
    }

    /// <summary>
    /// The Issuance's itemised discounts (invoices.md §3.2) come in print order (position), whatever order they were read in; a Payor's
    /// own line of 0,00 is left out, and the own line of a Payor not asked about goes to nobody.
    /// </summary>
    [Fact]
    public void Itemised_discounts_follow_the_print_order_and_skip_zero_and_unknown_own_lines()
    {
        var now = DateTimeOffset.UnixEpoch;
        var prebillId = Guid.NewGuid();
        var matter = Guid.NewGuid();
        Guid a = Guid.NewGuid(), b = Guid.NewGuid(), unknown = Guid.NewGuid();
        var totals = PrebillPayorTotal.Of(prebillId,
            [new PrebillDraftPayorAmount(a, 1, matter, "Fees", 60m, 0m), new PrebillDraftPayorAmount(b, 2, matter, "Fees", 40m, 0m)],
            new Dictionary<Guid, SnapshotPayor> { [a] = new(Guid.NewGuid(), 60m, null), [b] = new(Guid.NewGuid(), 40m, null) }, now).ToList();
        PrebillDiscount Line(Guid? payor, decimal amount, int position) => PrebillDiscount.Create(prebillId, new PrebillDraftDiscount(
            matter, payor, payor is null ? "arrangement" : "payor", null, "Desconto", null, 100m, amount, true, position), now);
        var first = Line(null, 5m, 1);
        var second = Line(null, 10m, 2);

        var itemised = PrebillPayorSplit.Itemised(100m, [second, Line(b, 0m, 3), first, Line(unknown, 7m, 4)], totals);
        Assert.Equal([(first, 3.00m), (second, 6.00m)], itemised[0].Discounts);
        Assert.Equal([(first, 2.00m), (second, 4.00m)], itemised[1].Discounts);
    }

    private static PrebillMathInput RandomInput(Random random)
    {
        var raw = random.Next(2) == 0;
        var professionals = Enumerable.Range(0, 4).Select(_ => Guid.NewGuid()).ToList();
        var matters = Enumerable.Range(0, random.Next(1, 7)).Select(m => new MathMatter(
            Guid.NewGuid(), m.ToString("D4", CultureInfo.InvariantCulture),
            Enumerable.Range(0, random.Next(0, 12)).Select(_ =>
            {
                var rate = random.Next(10_000, 120_000) / 100m;
                var value = rate * random.Next(1, 49) * 15 / 60m;
                return new MathTimeLine(professionals[random.Next(4)], rate, null, "BRL", 1m, raw ? Math.Round(value, 10) : Money.Round(value));
            }).ToList(),
            Enumerable.Range(0, random.Next(0, 2)).Select(_ => random.Next(1, 1_000_000) / 100m).ToList(),
            random.Next(4) == 0 ? random.Next(0, 3000) / 100m : null)).ToList();
        var discounts = new List<MathDiscount>();
        if (random.Next(2) == 0)
        {
            discounts.Add(new MathDiscount("standard", DiscountKind.Percentage, random.Next(0, 5000) / 100m, Standard: true));
        }

        if (random.Next(2) == 0)
        {
            discounts.Add(new MathDiscount("after", DiscountKind.Percentage, random.Next(-1000, 3000) / 100m, DiscountBase.AfterAbove));
        }

        if (random.Next(2) == 0)
        {
            discounts.Add(new MathDiscount("fixed", DiscountKind.FixedAmount, random.Next(1, 500_000) / 100m,
                Matters: random.Next(2) == 0 ? null : matters.Take(Math.Max(1, matters.Count / 2)).Select(m => m.MatterId).ToList()));
        }

        var count = random.Next(1, 5);
        var shares = new decimal[count];
        var left = 10000;
        for (var p = 0; p < count - 1; p++)
        {
            var s = random.Next(1, left - (count - 1 - p) + 1);
            s = Math.Min(s, left - (count - 1 - p));
            shares[p] = s / 100m;
            left -= s;
        }

        shares[count - 1] = left / 100m;
        var payors = shares.Select(s => new MathPayor(Guid.NewGuid(), s, random.Next(4) == 0 ? random.Next(0, 4000) / 100m : null)).ToList();
        var invoice = random.Next(5) == 0
            ? new MathInvoiceDiscount(random.Next(2) == 0 ? DiscountKind.FixedAmount : DiscountKind.Percentage, random.Next(1, 100_000) / 100m, random.Next(2) == 0)
            : null;
        return new PrebillMathInput(matters, discounts, payors, invoice);
    }

    private static DateOnly Month(JsonNode? node) => DateOnly.ParseExact((string)node! + "-01", "yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static decimal D(JsonNode? node) => decimal.Parse((string)node!, CultureInfo.InvariantCulture);

    /// <summary>
    /// Currency conversion (billing-methods-m3b.md §3.4, §5 examples 8 and 10): the caps converted to the Pre-bill's currency, and what a
    /// Pre-bill reserves, carries and draws converted back to the cap's: the whole remaining or Carried Balance exactly, never a
    /// round-trip cent; otherwise Round(amount / rate), never more than there was.
    /// </summary>
    [Fact]
    public void Caps_in_another_currency_are_converted_and_reserved_back_without_a_round_trip_cent()
    {
        var cap = new MathCap(InvoiceCap: 300m, Carried: 60m, Remaining: 1000m, BillWhenExhausted: false);
        var converted = PrebillConversion.Cap(cap, 5.1234m);
        Assert.Equal((1537.02m, 307.40m, 5123.40m), (converted.InvoiceCap!.Value, converted.Carried, converted.Remaining!.Value));

        // Fees cut to the whole remaining: USD 1.000,00 exactly.
        Assert.Equal((1000m, 0m, 0m), PrebillConversion.CapMoves(new CapOutcome(8000m, 5123.40m, 5123.40m, 0m, 0m, []), cap with { InvoiceCap = null, Carried = 0m }, 5.1234m));

        // Below the remaining: Round(4.000,00 / 5,0000) = USD 800,00 (example 8).
        Assert.Equal((800m, 0m, 0m), PrebillConversion.CapMoves(new CapOutcome(4000m, 4000m, 4000m, 0m, 0m, []), cap with { InvoiceCap = null, Carried = 0m }, 5m));

        // The whole Carried Balance drawn: USD 60,00 exactly; a carry: Round(carry / rate).
        Assert.Equal((0m, 0m, 60m), PrebillConversion.CapMoves(new CapOutcome(1000m, 1307.40m, 0m, 0m, 307.40m, []), cap with { Remaining = null }, 5.1234m));
        Assert.Equal((0m, Money.Round(462.98m / 5.1234m), 0m), PrebillConversion.CapMoves(new CapOutcome(2000m, 1537.02m, 0m, 462.98m, 0m, []), cap with { Remaining = null }, 5.1234m));

        // One currency: as computed.
        Assert.Equal((10m, 2m, 3m), PrebillConversion.CapMoves(new CapOutcome(0m, 0m, 10m, 2m, 3m, []), cap, 1m));

        // Correction then conversion (example 10): USD 1.020,00 × 5,1234 = 5.225,868 → R$ 5.225,87.
        Assert.Equal(5225.87m, PrebillConversion.Convert(1020.00m, 5.1234m));
        // A Payor invoiced in USD (example 9): R$ 5.000,00 at 1 / 5,1234 kept to 10 decimals → USD 975,91.
        Assert.Equal(975.91m, PrebillConversion.PayorNet(5000m, PrebillConversion.Factor(1m / 5.1234m)));
    }

    /// <summary>A Valor mínimo and a Misto allowance given as a value in another currency: Round(rate × value), as SISJURI (example 7).</summary>
    [Fact]
    public void A_minimum_and_a_value_allowance_in_another_currency_are_converted_once()
    {
        var minimum = MinimumFee.Compute(new MinimumTerms { Variant = MinimumVariant.Plain }, 2000m, 9000m, 1350, 5.1234m);
        Assert.Equal((10246.80m, 1246.80m), (minimum.Minimum, minimum.Adjustment));
        var excess = ExcessFee.Compute(new ExcessTerms { AllowanceKind = AllowanceKind.Value, AllowanceValue = 600m }, 4000m, 600, 5.1234m);
        Assert.Equal((3074.04m, 925.96m), (excess.Minimum, excess.Billed));
    }

    private static readonly JsonNode CorrectionFile = JsonNode.Parse(System.IO.File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "conformance", "correction.json")))!;

    public static TheoryData<string> CorrectionCases() => [.. CorrectionFile["cases"]!.AsArray().Select(c => (string)c!["name"]!)];

    /// <summary>Monetary Correction (billing-methods-m3b.md §3.3): tests/conformance/correction.json.</summary>
    [Theory]
    [MemberData(nameof(CorrectionCases))]
    public void Correction_conformance(string name)
    {
        var c = CorrectionFile["cases"]!.AsArray().Single(x => (string)x!["name"]! == name)!;
        static DateOnly Month(string s) => DateOnly.ParseExact(s + "-01", "yyyy-MM-dd", CultureInfo.InvariantCulture);
        var values = c["values"]!.AsObject().ToDictionary(v => Month(v.Key), v => (decimal)v.Value!);
        var series = new LegalDesk.Platform.Indicators.Contracts.IndexSeries(Guid.Empty, "TEST", "Test",
            Enum.Parse<LegalDesk.Platform.Indicators.Contracts.CorrectionIndexKind>((string)c["kind"]!), values);
        var result = Correction.Apply((decimal)c["base"]!, Month((string)c["baseMonth"]!), Month((string)c["target"]!), (int)c["periodicity"]!, series);
        if (c["missing"] is JsonArray missing)
        {
            Assert.True(result.Missing);
            Assert.Equal(missing.Select(m => Month((string)m!)), result.MissingMonths);
            return;
        }

        var trace = Assert.IsType<CorrectionTrace>(result.Trace);
        Assert.Equal((decimal)c["corrected"]!, trace.Corrected);
        Assert.Equal((decimal)c["factor"]!, trace.Factor);
        Assert.Equal(c["months"]!.AsArray().Select(m => Month((string)m!)), trace.Months.Select(m => m.Month));
    }

    [Fact]
    public void Correction_by_an_exchange_rate_pair_conformance()
    {
        foreach (var c in CorrectionFile["rateCases"]!.AsArray())
        {
            var trace = Correction.ApplyRate((decimal)c!["base"]!, new DateOnly(2026, 3, 1), new DateOnly(2026, 6, 1), "USD/BRL", (decimal)c["rateAtBase"]!, (decimal)c["rateAtTarget"]!);
            Assert.Equal(((decimal)c["corrected"]!, (decimal)c["factor"]!), (trace.Corrected, trace.Factor));
        }
    }

    private static string M(decimal value) => value.ToString("0.00", CultureInfo.InvariantCulture);

    private static string[] Strings(JsonNode? node) => node!.AsArray().Select(x => (string)x!).ToArray();
}
