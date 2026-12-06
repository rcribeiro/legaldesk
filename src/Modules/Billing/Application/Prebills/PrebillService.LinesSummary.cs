using System.Globalization;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Modules.Billing.Application.Prebills;

/// <summary>
/// The lines grid's totals row and row counts (docs/specs/prebill-review-ux-v2.md §2.5, §11 "Totals over a filter"), the path with
/// no filter: the sums come from the sections' stored totals (≤ 500 rows of (prebill_id, position)), and the number of line rows of
/// each section (non-billable ones included, which the stored totals leave out) from one index-only count grouped by section over
/// (prebill_id, matter_position, line_ordinal). Two queries whatever the Pre-bill's size; a third only when nothing is found, to tell
/// an empty answer from a missing Pre-bill. The filtered path (build step 8) adds its predicates to the same answer.
/// </summary>
internal sealed partial class PrebillService
{
    /// <summary>A Pre-bill holds at most this many sections (prebill-review §4), so a list of positions is never longer.</summary>
    public const int MaxSummaryPositions = 500;

    /// <param name="positions">The sections to add up (the navigator's listed ones), "1,2,3"; null or empty: every section.</param>
    /// <param name="after">Descrição only: where the previous part of its walk stopped (<c>walk.after</c>).</param>
    public async Task<Outcome<PrebillLinesSummary>> LinesSummaryAsync(Guid id, string? positions, Actor actor, CancellationToken ct, LineQuery? view = null, string? after = null)
    {
        List<int>? list = null;
        if (!string.IsNullOrWhiteSpace(positions))
        {
            var parts = positions.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length > MaxSummaryPositions)
            {
                return Outcome<PrebillLinesSummary>.Invalid("positions", "too-many-positions", $"At most {MaxSummaryPositions} sections at once.");
            }

            list = new List<int>(parts.Length);
            foreach (var part in parts)
            {
                if (!int.TryParse(part, NumberStyles.None, CultureInfo.InvariantCulture, out var position))
                {
                    return Outcome<PrebillLinesSummary>.Invalid("positions", "invalid-positions", "Positions are whole numbers separated by commas.");
                }

                list.Add(position);
            }

            list = [.. list.Distinct()];
        }

        if (view is { Narrative: not null })
        {
            // Descrição is read inside one section only (ux-v2 §11), never kept in the cache.
            return list is [var only]
                ? await NarrativeSummaryAsync(id, only, await ResolvePlacesAsync(view, ct), after, actor, ct)
                : Outcome<PrebillLinesSummary>.Invalid("positions", NarrativeNeedsSection, "Descrição filters the entries of one section: name one position.");
        }

        if (!string.IsNullOrEmpty(after))
        {
            return Outcome<PrebillLinesSummary>.Invalid("after", "invalid-cursor", "Only a Descrição filter's totals go on from a place.");
        }

        if (view is { Active: true })
        {
            return await FilteredSummaryAsync(id, list, await ResolvePlacesAsync(view, ct), actor, ct);
        }

        var sections = db.PrebillMatters.AsNoTracking().Where(s => s.PrebillId == id);
        var lines = db.PrebillLines.AsNoTracking().Where(l => l.PrebillId == id);
        if (list is not null)
        {
            sections = sections.Where(s => list.Contains(s.Position));
            lines = lines.Where(l => list.Contains(l.MatterPosition));
        }

        var totals = await sections.GroupBy(_ => 1)
            .Select(g => new { Sections = g.Count(), Lines = g.Sum(s => s.Lines), Minutes = g.Sum(s => s.Minutes), Gross = g.Sum(s => s.FeesGross) })
            .FirstOrDefaultAsync(ct);
        if (totals is null)
        {
            return await db.Prebills.AnyAsync(p => p.Id == id, ct)
                ? Outcome<PrebillLinesSummary>.Ok(new PrebillLinesSummary(0, 0, 0, actor.Can(ViewAmounts) ? 0m : null, []))
                : Outcome<PrebillLinesSummary>.Missing();
        }

        var rows = await lines.GroupBy(l => l.MatterPosition).Select(g => new PrebillSectionRows(g.Key, g.Count())).ToListAsync(ct);
        rows.Sort((a, b) => a.Position.CompareTo(b.Position));
        return Outcome<PrebillLinesSummary>.Ok(new PrebillLinesSummary(
            rows.Sum(r => r.Rows), totals.Lines, totals.Minutes, actor.Can(ViewAmounts) ? totals.Gross : null, rows));
    }
}

/// <summary>
/// The totals row of the lines grid with no filter (prebill-review-ux-v2 §2.5). <paramref name="Rows"/> counts every line shown,
/// non-billable ones included; <paramref name="Lines"/>, <paramref name="Minutes"/> (Billable Time) and <paramref name="Value"/>
/// (gross fees, only with <c>billing.view-amounts</c>) are the stored totals, which count only the lines in the totals.
/// <paramref name="Sections"/> gives each section's rows, in position order, so the grouped view places its header rows.
/// <para>
/// Over a filter (ux-v2 §11, step 8b1) the same answer adds up the matching lines themselves: <paramref name="Value"/> is the sum of
/// their values rounded once to cents (the billable ones, as <paramref name="Minutes"/>), <paramref name="Sections"/> only the
/// sections with matches; <paramref name="Unavailable"/> when the sum took longer than its 5 s timeout.
/// </para>
/// </summary>
public sealed record PrebillLinesSummary(
    int Rows, int Lines, int Minutes, decimal? Value, IReadOnlyList<PrebillSectionRows> Sections,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)] bool Unavailable = false,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] PrebillSummaryWalk? Walk = null);

/// <summary>The marker of the filtered totals' cache (<c>billing.prebill-lines-summary</c>, ux-v2 §11).</summary>
internal sealed class PrebillLineSummaries;

public sealed record PrebillSectionRows(int Position, int Rows);
