using System.Text.Json;
using LegalDesk.Modules.Billing.Domain;
using LegalDesk.Modules.Billing.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Modules.Billing.Application.Prebills;

/// <summary>A revalued entry: its value before and after, and the new fingerprint.</summary>
internal sealed record ValuationDelta(Guid EntryId, decimal Before, decimal After, string Fingerprint);

/// <summary>
/// "Valores mudaram desde a geração" (ADR-0041 §5; docs/specs/prebill-emission.md §3.7): when entries on a Pre-bill in review are
/// revalued, the lines keep their values and the header says how much the current valuations differ. Kept incrementally: per
/// revaluation batch (≤ 1,000 entries) one indexed lookup of their lines (by source, IN lists of 500), and each affected Pre-bill's
/// difference moves by Σ (after − before) of its entries in the batch, never re-summing its lines. A new Pre-bill starts from the
/// valuations as they are at its commit (<see cref="AtCommitAsync"/>), so a revaluation committed while it was being built is not lost.
/// </summary>
internal sealed class PrebillValuesChanged(BillingDbContext db, BillingClock clock)
{
    public async Task FlagAsync(IReadOnlyList<ValuationDelta> changed, string cause, CancellationToken ct)
    {
        var byEntry = changed.ToDictionary(c => c.EntryId);
        var lines = new List<(Guid PrebillId, Guid EntryId, string? Fingerprint)>();
        foreach (var chunk in byEntry.Keys.Chunk(500))
        {
            var ids = chunk.ToList();
            lines.AddRange((await db.PrebillLines.AsNoTracking()
                    .Where(l => l.Kind == PrebillLineKind.Time && ids.Contains(l.SourceId))
                    .Join(db.Prebills.Where(p => PrebillStates.Open.Contains(p.State)), l => l.PrebillId, p => p.Id, (l, p) => new { l.PrebillId, l.SourceId, l.Fingerprint })
                    .ToListAsync(ct))
                .Select(l => (l.PrebillId, l.SourceId, l.Fingerprint)));
        }

        foreach (var group in lines.GroupBy(l => l.PrebillId))
        {
            var delta = group.Sum(l => byEntry[l.EntryId].After - byEntry[l.EntryId].Before);
            var differs = group.Any(l => l.Fingerprint != byEntry[l.EntryId].Fingerprint);
            for (var attempt = 1; ; attempt++)
            {
                try
                {
                    await ApplyAsync(group.Key, delta, differs, cause, group.Count(), ct);
                    break;
                }
                catch (DbUpdateConcurrencyException) when (attempt < 3)
                {
                    db.ChangeTracker.Clear(); // canceled or flagged meanwhile: read it again
                }
            }
        }
    }

    /// <summary>
    /// In the unit's transaction, just before its commit: compares the new Pre-bill's lines with the valuations as they are now (one
    /// statement), so a revaluation committed after the generator read them still shows.
    /// </summary>
    public async Task AtCommitAsync(Prebill prebill, CancellationToken ct)
    {
        var differing = db.PrebillLines.AsNoTracking()
            .Where(l => l.PrebillId == prebill.Id && l.Kind == PrebillLineKind.Time)
            .Join(db.Valuations, l => l.SourceId, v => v.TimeEntryId, (l, v) => new { Difference = v.Value - l.Value, Same = l.Fingerprint == v.Fingerprint })
            .Where(x => !x.Same)
            .GroupBy(_ => 1)
            .Select(g => new { Lines = g.Count(), Sum = g.Sum(x => x.Difference) });
        if (await differing.FirstOrDefaultAsync(ct) is { Lines: > 0 } found && prebill.MarkValuesChanged(Money.Round(found.Sum)))
        {
            db.PrebillEvents.Add(PrebillEvent.Record(prebill.Id, PrebillEventKind.ValuesChanged, "valuation", clock.Now, prebill.Version + 1, "generation",
                JsonSerializer.Serialize(new { before = (decimal?)null, after = prebill.ValuesChangedBy, lines = found.Lines })));
        }
    }

    private Task<bool> AnyLineDiffersAsync(Guid prebillId, CancellationToken ct) =>
        db.PrebillLines.AsNoTracking()
            .Where(l => l.PrebillId == prebillId && l.Kind == PrebillLineKind.Time)
            .Join(db.Valuations, l => l.SourceId, v => v.TimeEntryId, (l, v) => new { Line = l.Fingerprint, Now = v.Fingerprint })
            .AnyAsync(x => x.Line != x.Now, ct);

    private async Task ApplyAsync(Guid prebillId, decimal delta, bool differs, string cause, int lines, CancellationToken ct)
    {
        var prebill = await db.Prebills.FirstAsync(p => p.Id == prebillId, ct);
        if (!PrebillStates.IsOpen(prebill.State))
        {
            return;
        }

        var before = prebill.ValuesChangedBy;
        var total = Money.Round((before ?? 0m) + delta);
        // Still different while the sum differs or a line of this batch differs. Differences elsewhere may cancel out to 0,00, so
        // before saying "matching again" one indexed EXISTS over its lines confirms no line differs any more (ADR-0041 §5); only then.
        var stillDiffers = total != 0m || differs || (before is not null && await AnyLineDiffersAsync(prebillId, ct));
        var by = stillDiffers ? total : (decimal?)null;
        if (prebill.MarkValuesChanged(by))
        {
            db.PrebillEvents.Add(PrebillEvent.Record(prebill.Id, PrebillEventKind.ValuesChanged, "valuation", clock.Now, prebill.Version + 1, cause,
                JsonSerializer.Serialize(new { before, after = by, lines })));
            await db.SaveChangesAsync(ct);
        }
    }
}
