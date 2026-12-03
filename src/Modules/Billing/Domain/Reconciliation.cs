using System.Globalization;

namespace LegalDesk.Modules.Billing.Domain;

/// <summary>
/// The unit's last check before it writes a Pre-bill (docs/specs/prebill-emission.md §3.4 step 9, §3.6): what the money function
/// computed must add up, or nothing is written. Pure and exact (decimal). It checks, per Matter section:
/// <list type="bullet">
/// <item>every line belongs to a section, and every section has a line;</item>
/// <item>the lines' values (in the Pre-bill's currency) sum to the section's fees gross within half a cent per line, the most that
/// rounding each rounding group can move (§3.6 step 1);</item>
/// <item>discounts never exceed the gross (§3.6 step 5);</item>
/// <item>when the draft has Payor amounts, they sum to the section's gross and discounts exactly (§3.6 step 6).</item>
/// </list>
/// </summary>
public static class Reconciliation
{
    /// <summary>Null when the draft adds up; otherwise what didn't (JSON, for the Billing Issue's detail; no personal data).</summary>
    public static string? Check(PrebillDraft draft)
    {
        var sections = draft.Sections.ToDictionary(s => s.MatterId);
        var lines = new Dictionary<Guid, (decimal Sum, int Count)>();
        foreach (var line in draft.Lines)
        {
            if (!sections.ContainsKey(line.MatterId))
            {
                return Detail("line-without-section", line.MatterId, 0m, 0m);
            }

            var (sum, count) = lines.GetValueOrDefault(line.MatterId);
            lines[line.MatterId] = (sum + (line.Value * line.Factor), count + 1);
        }

        // The lines still in the Item Stage (set-based emission): their exact sums per Matter, already × their factor.
        foreach (var (matterId, own) in draft.Staged?.PerMatter ?? new Dictionary<Guid, (int Lines, int Minutes, decimal Value)>())
        {
            if (!sections.ContainsKey(matterId))
            {
                return Detail("line-without-section", matterId, 0m, 0m);
            }

            var (sum, count) = lines.GetValueOrDefault(matterId);
            lines[matterId] = (sum + own.Value, count + own.Lines);
        }

        // Each Matter's Payor sums: given by emission (it keeps one row per Payor), else from the Payor × Matter rows.
        var payors = draft.PayorSumsByMatter
            ?? draft.PayorAmounts.GroupBy(p => p.MatterId).ToDictionary(g => g.Key, g => (Gross: g.Sum(p => p.Gross), Discounts: g.Sum(p => p.Discounts)));
        var payorsGiven = draft.PayorSumsByMatter is { Count: > 0 } || draft.PayorAmounts.Count > 0;
        foreach (var section in draft.Sections)
        {
            if (!lines.TryGetValue(section.MatterId, out var own))
            {
                return Detail("section-without-lines", section.MatterId, section.FeesGross, 0m);
            }

            if (Math.Abs(own.Sum - section.FeesGross) > 0.005m * own.Count)
            {
                return Detail("lines-differ-from-gross", section.MatterId, section.FeesGross, own.Sum);
            }

            if (section.Discounts < 0m || section.Discounts > section.FeesGross)
            {
                return Detail("discounts-exceed-gross", section.MatterId, section.FeesGross, section.Discounts);
            }

            if (payorsGiven)
            {
                var split = payors.GetValueOrDefault(section.MatterId);
                if (split.Gross != section.FeesGross)
                {
                    return Detail("payors-differ-from-gross", section.MatterId, section.FeesGross, split.Gross);
                }

                if (split.Discounts != section.Discounts)
                {
                    return Detail("payors-differ-from-discounts", section.MatterId, section.Discounts, split.Discounts);
                }
            }
        }

        return null;
    }

    private static string Detail(string check, Guid matterId, decimal expected, decimal actual) =>
        string.Create(CultureInfo.InvariantCulture, $$"""{"check":"{{check}}","matterId":"{{matterId}}","expected":{{expected}},"actual":{{actual}}}""");
}
