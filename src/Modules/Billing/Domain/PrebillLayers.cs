using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace LegalDesk.Modules.Billing.Domain;

/// <summary>
/// What decides a rounding group (PE §3.6 step 1) and the month its time is in: the stored group's key (docs/specs/prebill-review.md
/// §3.1 <c>prebill_group</c>). A Pre-bill not split by month still keeps one row per month, so an edit that moves an entry to another
/// month changes rows, never the rule: <see cref="PrebillMath"/> sums a group over its months before it rounds.
/// </summary>
/// <param name="RoundingPeriod">A Minimum or Excess Period's first day: its time is rounded apart (billing-methods-m3.md §3.3); null otherwise.</param>
public readonly record struct PrebillGroupKey(
    Guid MatterId, Guid BilledAs, decimal Rate, Guid? InvoiceCategoryId, string RateCurrency, decimal Factor, DateOnly Month, DateOnly? RoundingPeriod)
{
    /// <summary>The key without the month: the rounding group itself.</summary>
    public PrebillGroupKey Group => this with { Month = DateOnly.MinValue };

    /// <summary>
    /// A stable text of the key (64 hex characters) for the unique index <c>(prebill_id, matter_position, group_key)</c>: decimals in
    /// their shortest form, so 150 and 150.00 are the same rate, as they are to <see cref="PrebillMath"/>.
    /// </summary>
    public string Hash()
    {
        var text = string.Join('|',
            MatterId.ToString("N"), BilledAs.ToString("N"), Canonical(Rate), InvoiceCategoryId?.ToString("N") ?? "-", RateCurrency, Canonical(Factor),
            Month.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), RoundingPeriod?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? "-");
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
    }

    private static string Canonical(decimal value) => (value / 1.0000000000000000000000000000m).ToString(CultureInfo.InvariantCulture);
}

/// <summary>A line's facts that decide its group and its share of it: what a recompute needs of a line before and after an act.</summary>
public sealed record GroupedLine(PrebillGroupKey Key, int Minutes, decimal Value);

/// <summary>
/// One stored rounding group and month (<c>prebill_group</c>): its line count, minutes and the exact sum of its lines' values, never
/// rounded (<c>numeric(38,10)</c>). The money function takes it as one line worth that sum, which rounds exactly as the lines do.
/// </summary>
public sealed record StoredGroup(PrebillGroupKey Key, int Lines, int Minutes, decimal ValueSum)
{
    /// <summary>The group as one line of the money function (<see cref="MathTimeLine.Count"/> = its lines).</summary>
    public MathTimeLine AsMathLine() =>
        new(Key.BilledAs, Key.Rate, Key.InvoiceCategoryId?.ToString(), Key.RateCurrency, Key.Factor, ValueSum, Key.Month)
        {
            RoundingPeriod = Key.RoundingPeriod,
            Count = Lines,
        };
}

/// <summary>A change to one stored group: added (or, negative, taken off) lines, minutes and exact value.</summary>
public sealed record GroupDelta(PrebillGroupKey Key, int Lines, int Minutes, decimal Value);

/// <summary>The stored groups' arithmetic: built from lines at generation, kept by difference after (spec §3.8.2 step 4). Pure.</summary>
public static class PrebillGroups
{
    /// <summary>The groups of <paramref name="lines"/>, in the order their keys first appear.</summary>
    public static List<StoredGroup> Aggregate(IEnumerable<GroupedLine> lines)
    {
        var sums = new Dictionary<PrebillGroupKey, (int Lines, int Minutes, decimal Value)>();
        var order = new List<PrebillGroupKey>();
        foreach (var line in lines)
        {
            if (!sums.TryGetValue(line.Key, out var acc))
            {
                order.Add(line.Key);
            }

            sums[line.Key] = (acc.Lines + 1, acc.Minutes + line.Minutes, acc.Value + line.Value);
        }

        return [.. order.Select(k => new StoredGroup(k, sums[k].Lines, sums[k].Minutes, sums[k].Value))];
    }

    /// <summary>
    /// The difference an act makes to the groups: each line's old facts taken off its old group, its new facts added to its new one
    /// (null: the line wasn't there before, or isn't after). O(changed lines); groups whose difference is nothing are left out.
    /// </summary>
    public static List<GroupDelta> Deltas(IEnumerable<(GroupedLine? Before, GroupedLine? After)> changes)
    {
        var sums = new Dictionary<PrebillGroupKey, (int Lines, int Minutes, decimal Value)>();
        var order = new List<PrebillGroupKey>();
        void Add(GroupedLine line, int sign)
        {
            if (!sums.TryGetValue(line.Key, out var acc))
            {
                order.Add(line.Key);
            }

            sums[line.Key] = (acc.Lines + sign, acc.Minutes + (sign * line.Minutes), acc.Value + (sign * line.Value));
        }

        foreach (var (before, after) in changes)
        {
            if (before is not null)
            {
                Add(before, -1);
            }

            if (after is not null)
            {
                Add(after, 1);
            }
        }

        return [.. order.Where(k => sums[k] != default).Select(k => new GroupDelta(k, sums[k].Lines, sums[k].Minutes, sums[k].Value))];
    }

    /// <summary>The groups after <paramref name="deltas"/>: a group left with no line is gone.</summary>
    public static void Apply(IDictionary<PrebillGroupKey, StoredGroup> groups, IEnumerable<GroupDelta> deltas)
    {
        foreach (var delta in deltas)
        {
            var current = groups.TryGetValue(delta.Key, out var g) ? g : new StoredGroup(delta.Key, 0, 0, 0m);
            var next = current with { Lines = current.Lines + delta.Lines, Minutes = current.Minutes + delta.Minutes, ValueSum = current.ValueSum + delta.Value };
            if (next.Lines < 0)
            {
                throw new InvalidOperationException("A group would have fewer than no lines: the act's 'before' doesn't match the stored lines.");
            }

            if (next.Lines == 0)
            {
                groups.Remove(delta.Key);
            }
            else
            {
                groups[delta.Key] = next;
            }
        }
    }

    /// <summary>
    /// Each stored row's part of its rounding group's amount (<c>prebill_group.amount</c>): Round(Σ value × factor) of the group, spread
    /// over its months by their exact sums (<see cref="Allocation.Spread"/>), as <see cref="PrebillMath"/> splits a group by month. So
    /// a Matter's rows add up to its time to the cent, and a group of one month is Round(its sum × factor). For display; the section's
    /// amounts come from the money function.
    /// </summary>
    public static Dictionary<PrebillGroupKey, decimal> Amounts(IEnumerable<StoredGroup> groups)
    {
        var amounts = new Dictionary<PrebillGroupKey, decimal>();
        foreach (var group in groups.GroupBy(g => g.Key.Group))
        {
            var rows = group.OrderBy(g => g.Key.Month).ToList();
            var amount = Money.Round(rows.Sum(r => r.ValueSum) * group.Key.Factor);
            var parts = Allocation.Spread(amount, [.. rows.Select(r => r.ValueSum)]);
            for (var i = 0; i < rows.Count; i++)
            {
                amounts[rows[i].Key] = parts[i];
            }
        }

        return amounts;
    }
}

/// <summary>A Matter of the Pre-bill as the money function took it at generation, in position order (Matter code order).</summary>
/// <param name="DiscountPercent">Its own discount when the Pre-bill isn't split by month.</param>
/// <param name="DiscountByMonth">Its own discount in force in each month, when split (a missing month or null: none).</param>
public sealed record TermsMatter(Guid MatterId, string Code, decimal? DiscountPercent = null, IReadOnlyList<MonthPercent>? DiscountByMonth = null);

/// <summary>A percentage in force in one month (first day).</summary>
public sealed record MonthPercent(DateOnly Month, decimal? Percent);

/// <summary>The arrangement discounts in force in one month (first day), by id, when the Pre-bill is split by month.</summary>
public sealed record MonthDiscounts(DateOnly Month, IReadOnlyList<string> Ids);

/// <summary>
/// The Valor mínimo or Misto periods a Pre-bill bills (billing-methods-m3.md §3.2-3.3), with what the recompute needs to bill them again
/// from the stored groups: the method's terms, the lead Matter, and for a late period what its earlier Pre-bills billed.
/// </summary>
/// <param name="Mixed">Misto: Excess Periods and <see cref="PrebillLineKind.ExcessAllowance"/> lines; else Minimum Periods.</param>
/// <param name="MinimumBase">The fixed base value (Valor mínimo's minimum), already corrected, in the fixed fee's currency.</param>
/// <param name="Rate">The Exchange Rate from the fixed fee's currency to the Pre-bill's (billing-methods-m3b.md §3.4): the minimum and a Misto
/// allowance given as a value are <c>Round(rate × value)</c>, as SISJURI's <c>ROUND(indice × valorbase, 2)</c>; 1 in one currency.</param>
public sealed record PeriodTerms(bool Mixed, MinimumTerms? Minimum, decimal MinimumBase, ExcessTerms? Excess, Guid LeadMatter, IReadOnlyList<PeriodTerm> Periods, decimal Rate = 1m)
{
    /// <summary>The first day of the period <paramref name="day"/> is in, or null (a day outside every period this Pre-bill bills).</summary>
    public DateOnly? RoundingPeriodOf(DateOnly day)
    {
        foreach (var period in Periods)
        {
            if (day >= period.From && day <= period.To)
            {
                return period.From;
            }
        }

        return null;
    }
}

/// <param name="Late">A period billed before: the Pre-bill bills only the difference its late entries make (billing-arrangements §4.2).</param>
/// <param name="Base">The period's minimum (Valor mínimo) or allowance in value (Misto) corrected to its last month, in the fixed fee's
/// currency (billing-methods-m3b.md §3.3); null when the arrangement doesn't correct (the terms' own value).</param>
/// <param name="Correction">How <paramref name="Base"/> was corrected ("Memória da correção").</param>
public sealed record PeriodTerm(Guid Id, DateOnly From, DateOnly To, bool Late, decimal BeforeHours = 0m, int BeforeMinutes = 0, decimal BeforeBilled = 0m,
    decimal? Base = null, CorrectionTrace? Correction = null);

/// <summary>What one period bills now and its adjustment spread over the Matters (in Matter code order, parts of zero left out).</summary>
public sealed record PeriodOutcome(PeriodTerm Period, MinimumResult Computed, decimal Adjustment, IReadOnlyList<(Guid Matter, decimal Amount)> Parts);

/// <summary>
/// The Minimum and Excess Periods' adjustments (billing-methods-m3.md §3.2-3.3) from the period's rounding groups: one function for
/// emission and the review's recompute, so a change of hours moves the top-up or the allowance exactly as a new emission would. Pure.
/// </summary>
public static class PeriodAdjustments
{
    /// <summary>
    /// Per period, in order: its hours (per Matter, Σ of its groups each rounded once, as the money function rounds them) and minutes;
    /// what it bills (a late one: the difference from what earlier Pre-bills billed, never below zero); the adjustment that takes its
    /// hours there, spread over its Matters by their hours (SISJURI <c>CValorHDRateado</c>; <see cref="MinimumFee.Spread"/>), on the
    /// lead Matter when it has none. A late period without any entry of its own is left out (nothing to bill).
    /// </summary>
    /// <param name="matterOrder">The Pre-bill's Matters in Matter code order (ties go to the earliest).</param>
    public static List<PeriodOutcome> Compute(PeriodTerms terms, IReadOnlyList<Guid> matterOrder, IEnumerable<StoredGroup> groups)
    {
        ArgumentNullException.ThrowIfNull(terms);
        var position = new Dictionary<Guid, int>();
        for (var i = 0; i < matterOrder.Count; i++)
        {
            position.TryAdd(matterOrder[i], i);
        }

        // Σ exact value per period and rounding group (months summed first), and minutes per period.
        var sums = new Dictionary<DateOnly, Dictionary<PrebillGroupKey, decimal>>();
        var minutes = new Dictionary<DateOnly, int>();
        foreach (var g in groups)
        {
            if (g.Key.RoundingPeriod is not { } from || g.Lines == 0)
            {
                continue;
            }

            var period = sums.TryGetValue(from, out var p) ? p : sums[from] = [];
            period[g.Key.Group] = period.GetValueOrDefault(g.Key.Group) + g.ValueSum;
            minutes[from] = minutes.GetValueOrDefault(from) + g.Minutes;
        }

        var outcomes = new List<PeriodOutcome>();
        foreach (var period in terms.Periods)
        {
            var has = sums.TryGetValue(period.From, out var periodGroups);
            if (period.Late && !has)
            {
                continue;
            }

            var byMatter = has
                ? periodGroups!.GroupBy(x => x.Key.MatterId).Select(x => (Matter: x.Key, Hours: x.Sum(y => Money.Round(y.Value * y.Key.Factor))))
                    .OrderBy(x => position.TryGetValue(x.Matter, out var n) ? n : int.MaxValue).ThenBy(x => x.Matter).ToList()
                : [];
            var hours = byMatter.Sum(x => x.Hours);
            var periodMinutes = minutes.GetValueOrDefault(period.From);
            MinimumResult computed;
            decimal adjustment;
            if (period.Late)
            {
                computed = Bill(terms, period, period.BeforeHours + hours, period.BeforeMinutes + periodMinutes);
                adjustment = Math.Max(computed.Billed - period.BeforeBilled, 0m) - hours;
            }
            else
            {
                computed = Bill(terms, period, hours, periodMinutes);
                adjustment = computed.Adjustment;
            }

            outcomes.Add(new PeriodOutcome(period, computed, adjustment, adjustment == 0m ? [] : MinimumFee.Spread(adjustment, byMatter, terms.LeadMatter)));
        }

        return outcomes;
    }

    /// <summary>The adjustment line's text (JSON, shown on the Pre-bill): the period, what it bills and the terms it was billed on.</summary>
    /// <summary>
    /// Each part's line text, in the order of <see cref="PeriodOutcome.Parts"/>: the correction trace only on the first part's line (the
    /// period's, not each Matter's share), so it isn't repeated on every Matter of the period.
    /// </summary>
    public static IReadOnlyList<string> Details(PeriodTerms terms, PeriodOutcome outcome)
    {
        if (outcome.Parts.Count == 0)
        {
            return [];
        }

        var first = Detail(terms, outcome);
        var rest = outcome.Period.Correction is null ? first : Detail(terms, outcome, withCorrection: false);
        return [first, .. Enumerable.Repeat(rest, outcome.Parts.Count - 1)];
    }

    public static string Detail(PeriodTerms terms, PeriodOutcome outcome, bool withCorrection = true)
    {
        var period = outcome.Period;
        var computed = outcome.Computed;
        var text = terms.Mixed
            ? JsonSerializer.Serialize(new
            {
                period = $"{period.From:yyyy-MM-dd}/{period.To:yyyy-MM-dd}",
                periodId = period.Id,
                late = period.Late,
                allowanceKind = terms.Excess?.AllowanceKind?.ToString(),
                allowance = computed.Minimum,
                hours = Cents(computed.Hours),
                excess = computed.Billed,
                allowanceHours = terms.Excess?.AllowanceHours,
            })
            : JsonSerializer.Serialize(new
            {
                period = $"{period.From:yyyy-MM-dd}/{period.To:yyyy-MM-dd}",
                periodId = period.Id,
                late = period.Late,
                variant = terms.Minimum?.Variant?.ToString(),
                minimum = computed.Minimum,
                hours = Cents(computed.Hours),
                discountPercent = terms.Minimum?.DiscountPercent,
                allowanceHours = terms.Minimum?.AllowanceHours,
            });
        if (!withCorrection || period.Correction is not { } correction)
        {
            return text;
        }

        // "Memória da correção" (billing-methods-m3b.md §3.3): only on a corrected period, so other lines read as before.
        var node = System.Text.Json.Nodes.JsonNode.Parse(text)!.AsObject();
        node["correction"] = JsonSerializer.SerializeToNode(correction, TraceOptions);
        return node.ToJsonString();
    }

    /// <summary>How a correction trace is written on a line: camelCase, like the rest of the line's text.</summary>
    public static readonly JsonSerializerOptions TraceOptions = new(JsonSerializerDefaults.Web);

    /// <summary>
    /// An amount in cents written with two decimals, whatever scale its sum came with (PostgreSQL keeps a sum's scale, Oracle drops
    /// trailing zeros): the text shown on the line is the same on both databases and on both emission paths.
    /// </summary>
    public static decimal Cents(decimal amount) => Money.Round(amount) + 0.00m;

    private static MinimumResult Bill(PeriodTerms terms, PeriodTerm period, decimal hours, int minutes)
    {
        if (terms.Mixed)
        {
            var excess = terms.Excess ?? throw new InvalidOperationException("Misto terms without excess terms.");
            return ExcessFee.Compute(period.Base is { } corrected ? excess with { AllowanceValue = corrected } : excess, hours, minutes, terms.Rate);
        }

        return MinimumFee.Compute(terms.Minimum ?? throw new InvalidOperationException("Valor mínimo terms without minimum terms."), period.Base ?? terms.MinimumBase, hours, minutes, terms.Rate);
    }
}

/// <summary>
/// Everything but the time that a Pre-bill's amounts were computed from (docs/specs/prebill-review.md §3.8): the money function's
/// input as emission built it, less the lines. Written once at generation (<c>prebill.math_terms</c>, JSON), never changed, so the
/// review's recompute runs <see cref="PrebillMath"/> again from the stored groups without reading the arrangement, whose terms may
/// have changed since (ADR-0055 §1).
/// </summary>
/// <param name="Matters">In position order (Matter code order).</param>
/// <param name="DiscountsByMonth">Null: one set of discounts (<paramref name="Discounts"/>). Given: split by month (PE §3.6 step 3).</param>
/// <param name="Cap">The caps as the unit found them: the Carried Balance and the remaining before this Pre-bill.</param>
/// <param name="Instalments">The Fixed-fee Instalments it bills, in cents, with their reference month.</param>
/// <param name="Periods">Valor mínimo or Misto: the periods it bills; null for other methods.</param>
/// <param name="Labels">Each arrangement discount's printed text (in the invoice language) and whether it is itemised.</param>
/// <param name="CapOverall">The overall cap, shown on the cap lines.</param>
/// <param name="CapRate">The Exchange Rate from the cap's currency to the Pre-bill's when they differ (billing-methods-m3b.md §3.4): then
/// <paramref name="Cap"/> is converted and <paramref name="CapInCapCurrency"/> keeps the caps as found, so what the Pre-bill reserves,
/// carries and draws goes back to the Cap Ledger in the cap's currency (<see cref="PrebillConversion.CapMoves"/>); null in one currency.</param>
public sealed record PrebillMathTerms(
    IReadOnlyList<TermsMatter> Matters,
    IReadOnlyList<MathDiscount> Discounts,
    IReadOnlyList<MathPayor> Payors,
    IReadOnlyList<MonthDiscounts>? DiscountsByMonth = null,
    MathInvoiceDiscount? InvoiceDiscount = null,
    MathCap? Cap = null,
    IReadOnlyList<InstalmentAmount>? Instalments = null,
    PeriodTerms? Periods = null,
    IReadOnlyList<DiscountLabel>? Labels = null,
    decimal? CapOverall = null,
    decimal? CapRate = null,
    MathCap? CapInCapCurrency = null)
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web);

    /// <summary>
    /// Whether a step of the money function works on the whole Pre-bill and spreads over its Matters (spec §3.8.4): Misto allowance,
    /// Valor mínimo top-up, caps, fixed-amount discounts, the invoice discount. Then every change of an amount re-spreads every section,
    /// in the background; without them a section is recomputed alone and the Payor and Pre-bill totals change by difference.
    /// </summary>
    public bool SpansMatters =>
        Cap is not null || InvoiceDiscount is not null || Periods is not null || Discounts.Any(d => d.Kind == DiscountKind.FixedAmount);

    public string ToJson() => JsonSerializer.Serialize(this, Options);

    /// <summary>What <paramref name="outcome"/> moves of the caps, in the cap's currency (the Cap Ledger's): converted back when the caps were converted.</summary>
    public (decimal Reserve, decimal Carry, decimal Draw) CapMoves(CapOutcome outcome) =>
        CapRate is { } rate && CapInCapCurrency is { } original ? PrebillConversion.CapMoves(outcome, original, rate) : (outcome.Reserve, outcome.Carry, outcome.Draw);

    public static PrebillMathTerms FromJson(string json) =>
        JsonSerializer.Deserialize<PrebillMathTerms>(json, Options) ?? throw new JsonException("Empty Pre-bill terms.");

    /// <summary>The terms of <paramref name="input"/> (as emission built it, with its Payors and cap) and the period terms.</summary>
    public static PrebillMathTerms Of(PrebillMathInput input, PeriodTerms? periods)
    {
        ArgumentNullException.ThrowIfNull(input);
        var instalments = new List<InstalmentAmount>();
        foreach (var m in input.Matters)
        {
            for (var i = 0; i < m.Instalments.Count; i++)
            {
                instalments.Add(new InstalmentAmount(m.MatterId, m.Instalments[i], m.InstalmentMonths is { } months && i < months.Count ? months[i] : null));
            }
        }

        return new PrebillMathTerms(
            [.. input.Matters.Select(m => new TermsMatter(m.MatterId, m.Code, m.MatterDiscountPercent,
                m.MatterDiscountByMonth?.OrderBy(x => x.Key).Select(x => new MonthPercent(x.Key, x.Value)).ToList()))],
            input.Discounts, input.Payors,
            input.DiscountsByMonth?.OrderBy(x => x.Key).Select(x => new MonthDiscounts(x.Key, [.. x.Value.Select(d => d.Id)])).ToList(),
            input.InvoiceDiscount, input.Cap, instalments, periods);
    }
}

/// <summary>The money function's result on the stored layers, and what the periods bill.</summary>
public sealed record LayersResult(PrebillMathResult Math, IReadOnlyList<PeriodOutcome> Periods);

/// <summary>
/// The Pre-bill's amounts from its stored layers (docs/specs/prebill-review.md §3.8.1): the groups and the terms, through the one money
/// function. The emission's draft, the local recompute of a section, the background re-spread and the nightly check all call
/// <see cref="Compute"/>. Pure, decimal only.
/// </summary>
public static class PrebillLayers
{
    /// <summary>
    /// The amounts of the Pre-bill, or of <paramref name="only"/> its touched Matters when the terms don't span Matters (then a
    /// Matter's amounts depend on its own groups alone, and this equals the full run for those Matters).
    /// </summary>
    public static LayersResult Compute(PrebillMathTerms terms, IReadOnlyList<StoredGroup> groups, IReadOnlySet<Guid>? only = null)
    {
        ArgumentNullException.ThrowIfNull(terms);
        if (only is not null && terms.SpansMatters)
        {
            throw new InvalidOperationException("A Pre-bill whose terms span its Matters is recomputed whole (spec §3.8.4).");
        }

        var order = terms.Matters.Select(m => m.MatterId).ToList();
        var known = order.ToHashSet();
        foreach (var g in groups)
        {
            if (!known.Contains(g.Key.MatterId))
            {
                throw new InvalidOperationException("A stored group's Matter isn't one of the Pre-bill's sections.");
            }
        }

        var periods = terms.Periods is { } p ? PeriodAdjustments.Compute(p, order, groups) : [];
        var adjustments = periods.SelectMany(o => o.Parts.Select(x => (x.Matter, x.Amount, Month: o.Period.From))).ToLookup(x => x.Matter);
        if (adjustments.Any(a => !known.Contains(a.Key)))
        {
            // The lead Matter took a period's adjustment but has no section: never dropped silently (it would bill less).
            throw new InvalidOperationException("A period's adjustment falls on a Matter that isn't one of the Pre-bill's sections.");
        }

        var split = terms.DiscountsByMonth is not null;
        var byMatter = groups.Where(g => only is null || only.Contains(g.Key.MatterId)).ToLookup(g => g.Key.MatterId);
        var instalments = (terms.Instalments ?? []).ToLookup(i => i.MatterId);
        var matters = new List<MathMatter>();
        foreach (var m in terms.Matters)
        {
            if (only is not null && !only.Contains(m.MatterId))
            {
                continue;
            }

            var mine = instalments[m.MatterId].ToList();
            var adjusted = adjustments[m.MatterId].ToList();
            matters.Add(new MathMatter(
                m.MatterId, m.Code,
                [.. byMatter[m.MatterId].Select(g => g.AsMathLine())],
                [.. mine.Select(i => i.Amount)],
                m.DiscountPercent,
                split ? [.. mine.Select(i => i.Month is { } month ? Months.Start(month) : DateOnly.MinValue)] : null,
                split ? m.DiscountByMonth?.ToDictionary(x => x.Month, x => x.Percent) : null,
                adjusted.Count > 0 ? [.. adjusted.Select(a => a.Amount)] : null,
                split && adjusted.Count > 0 ? [.. adjusted.Select(a => a.Month)] : null));
        }

        var discounts = terms.Discounts.ToDictionary(d => d.Id);
        var byMonth = terms.DiscountsByMonth?.ToDictionary(x => x.Month, x => (IReadOnlyList<MathDiscount>)[.. x.Ids.Select(id => discounts[id])]);
        var input = new PrebillMathInput(matters, terms.Discounts, terms.Payors, terms.InvoiceDiscount, byMonth, terms.Cap);
        return new LayersResult(PrebillMath.Compute(input), periods);
    }
}

/// <summary>An arrangement discount's printed text, in the invoice language, and whether it is itemised (the snapshot keeps the rest).</summary>
public sealed record DiscountLabel(string Id, string Label, bool Itemised);

/// <summary>A discount line of the money function as the Pre-bill stores it: one mapping for emission and the recompute.</summary>
public static class PrebillDiscountRows
{
    public static PrebillDraftDiscount Draft(DiscountLine d, IReadOnlyDictionary<string, DiscountLabel> labels)
    {
        var label = d.DiscountId is { } id ? labels.GetValueOrDefault(id) : null;
        return new PrebillDraftDiscount(
            d.MatterId, d.PayorId, d.Source.ToString().ToLowerInvariant(), d.DiscountId is { } key && Guid.TryParse(key, out var g) ? g : null,
            label?.Label ?? d.Source.ToString(), d.Percent, d.Base, d.Amount, label?.Itemised ?? true, d.Order, d.Month);
    }

    public static IReadOnlyDictionary<string, DiscountLabel> Labels(PrebillMathTerms terms) =>
        (terms.Labels ?? []).ToDictionary(l => l.Id, StringComparer.Ordinal);
}

/// <summary>The caps' lines on a Pre-bill (billing-methods-m3.md §3.4-3.5): one mapping for emission and the recompute.</summary>
public static class PrebillCapLines
{
    public static readonly PrebillLineKind[] Kinds = [PrebillLineKind.InvoiceCapExcess, PrebillLineKind.CarriedBalanceDraw, PrebillLineKind.OverallCapExcess];

    public static PrebillLineKind Kind(CapLineKind kind) => kind switch
    {
        CapLineKind.InvoiceCapExcess => PrebillLineKind.InvoiceCapExcess,
        CapLineKind.CarriedBalanceDraw => PrebillLineKind.CarriedBalanceDraw,
        _ => PrebillLineKind.OverallCapExcess,
    };

    /// <summary>The line's text (JSON): the fees the caps applied to, and the caps as the unit found them.</summary>
    public static string Detail(CapOutcome outcome, MathCap cap, decimal? overall) => JsonSerializer.Serialize(new
    {
        fees = PeriodAdjustments.Cents(outcome.Fees),
        invoiceCap = cap.InvoiceCap,
        carriedBefore = cap.Carried,
        overallCap = overall,
        remainingBefore = cap.Remaining,
    });
}
