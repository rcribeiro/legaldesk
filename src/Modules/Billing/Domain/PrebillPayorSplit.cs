namespace LegalDesk.Modules.Billing.Domain;

/// <summary>
/// A section's split over the Pre-bill's Payors from what is stored (docs/specs/prebill-review.md §3.8.9): Payor × Matter amounts are
/// computed, not stored. Pure: the section's gross, its discount lines and the Pre-bill's Payor rows (share and own discount, copied
/// from the snapshot) go through <see cref="PrebillMath.SplitSection"/>, the function emission runs.
/// </summary>
public static class PrebillPayorSplit
{
    /// <summary>
    /// Every Payor's gross and discounts on the section, in <paramref name="payors"/>' order (position). <paramref name="lines"/> holds
    /// the section's Matter-wide lines and the own discount lines of the Payors asked about; another Payor's discounts then miss its
    /// own lines, while its gross and every part of a Matter-wide line stay exact, since a line's parts depend only on the shares.
    /// </summary>
    public static (decimal Gross, decimal Discounts)[] Of(decimal gross, IReadOnlyList<PrebillDiscount> lines, IReadOnlyList<PrebillPayorTotal> payors)
    {
        var math = payors.Select(p => p.AsMathPayor()).ToList();
        // Emission's flag is "some Payor has its own discount, and no invoice discount replaced the percentages". When one did, the
        // section has no percentage line the flag could act on (they were never computed), so the Payors alone decide it here.
        var ownDiscount = math.Any(p => p.DiscountPercent is not null);
        var matterWide = lines.Where(l => l.PayorId is null).Select(l => PrebillMath.AsSplit(AsLine(l), ownDiscount));
        var split = PrebillMath.SplitSection(gross, matterWide, math, ownDiscount);
        var own = lines.Where(l => l.PayorId is not null).ToLookup(l => l.PayorId!.Value);
        return payors.Select((p, i) => (split.Gross[i], split.Discounts[i] + own[p.PayorId].Sum(l => l.Amount))).ToArray();
    }

    /// <summary>
    /// The same split as <see cref="Of"/>, with each discount line's part kept apart (the Issuance's <c>issuance_discount</c> rows,
    /// invoices.md §3.2): each Matter-wide line is split alone by <see cref="PrebillMath.SplitSection"/>, which splits every line on its
    /// own, so a Payor's parts add up to what <see cref="Of"/> gives, to the cent. A Payor's own lines are its own, whole. Zero parts are
    /// left out. <paramref name="lines"/> must hold every discount line of the section.
    /// </summary>
    public static (decimal Gross, IReadOnlyList<(PrebillDiscount Line, decimal Amount)> Discounts)[] Itemised(
        decimal gross, IReadOnlyList<PrebillDiscount> lines, IReadOnlyList<PrebillPayorTotal> payors)
    {
        var math = payors.Select(p => p.AsMathPayor()).ToList();
        var ownDiscount = math.Any(p => p.DiscountPercent is not null);
        var grossParts = PrebillMath.SplitSection(gross, [], math, ownDiscount).Gross;
        var parts = payors.Select(_ => new List<(PrebillDiscount, decimal)>()).ToArray();
        var index = new Dictionary<Guid, int>();
        for (var p = 0; p < payors.Count; p++)
        {
            index.TryAdd(payors[p].PayorId, p);
        }

        foreach (var line in lines.OrderBy(l => l.Position).ThenBy(l => l.Id))
        {
            if (line.PayorId is { } own)
            {
                if (index.TryGetValue(own, out var at) && line.Amount != 0m)
                {
                    parts[at].Add((line, line.Amount));
                }

                continue;
            }

            var split = PrebillMath.SplitSection(0m, [PrebillMath.AsSplit(AsLine(line), ownDiscount)], math, ownDiscount).Discounts;
            for (var p = 0; p < payors.Count; p++)
            {
                if (split[p] != 0m)
                {
                    parts[p].Add((line, split[p]));
                }
            }
        }

        return payors.Select((_, p) => (grossParts[p], (IReadOnlyList<(PrebillDiscount, decimal)>)parts[p])).ToArray();
    }

    private static DiscountLine AsLine(PrebillDiscount d) => new(
        d.MatterId, d.PayorId, Enum.Parse<DiscountSource>(d.Source, ignoreCase: true), d.SourceId?.ToString(),
        d.Percent is null ? DiscountKind.FixedAmount : DiscountKind.Percentage, d.Percent, d.Base, d.Amount, d.Position, d.Month);
}
