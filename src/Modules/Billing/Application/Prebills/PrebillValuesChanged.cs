using System.Text.Json;
using LegalDesk.Modules.Billing.Domain;
using LegalDesk.Modules.Billing.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Modules.Billing.Application.Prebills;

/// <summary>
/// "Valores mudaram desde a geração" (ADR-0041 §5; docs/specs/prebill-emission.md §3.7): when entries on a Pre-bill in review are
/// revalued, the lines keep their values and the header says how much the current valuations differ, in one pass per revaluation batch
/// (≤ 1,000 entries): the lines found by their source index (IN lists of 500), then each affected Pre-bill summed once by the database.
/// </summary>
internal sealed class PrebillValuesChanged(BillingDbContext db, BillingClock clock)
{
    public async Task FlagAsync(IReadOnlyCollection<Guid> entryIds, string cause, CancellationToken ct)
    {
        var affected = new HashSet<Guid>();
        foreach (var chunk in entryIds.Distinct().Chunk(500))
        {
            var ids = chunk.ToList();
            affected.UnionWith(await db.PrebillLines.AsNoTracking()
                .Where(l => l.Kind == PrebillLineKind.Time && ids.Contains(l.SourceId))
                .Join(db.Prebills.Where(p => p.State == PrebillState.InReview), l => l.PrebillId, p => p.Id, (l, p) => p.Id)
                .Distinct().ToListAsync(ct));
        }

        foreach (var prebillId in affected)
        {
            for (var attempt = 1; ; attempt++)
            {
                try
                {
                    await FlagOneAsync(prebillId, cause, ct);
                    break;
                }
                catch (DbUpdateConcurrencyException) when (attempt < 3)
                {
                    db.ChangeTracker.Clear(); // canceled or flagged meanwhile: read it again
                }
            }
        }
    }

    private async Task FlagOneAsync(Guid prebillId, string cause, CancellationToken ct)
    {
        var prebill = await db.Prebills.FirstAsync(p => p.Id == prebillId, ct);
        if (prebill.State != PrebillState.InReview)
        {
            return;
        }

        // Summed by the database: a Pre-bill may have 50,000 lines.
        var differing = db.PrebillLines.AsNoTracking()
            .Where(l => l.PrebillId == prebillId && l.Kind == PrebillLineKind.Time)
            .Join(db.Valuations, l => l.SourceId, v => v.TimeEntryId, (l, v) => new { Difference = v.Value - l.Value, Same = l.Fingerprint == v.Fingerprint })
            .Where(x => !x.Same);
        var lines = await differing.CountAsync(ct);
        var by = lines == 0 ? (decimal?)null : Money.Round(await differing.SumAsync(x => x.Difference, ct));
        var before = prebill.ValuesChangedBy;
        if (prebill.MarkValuesChanged(by))
        {
            db.PrebillEvents.Add(PrebillEvent.Record(prebill.Id, PrebillEventKind.ValuesChanged, "valuation", clock.Now, prebill.Version + 1, cause,
                JsonSerializer.Serialize(new { before, after = by, lines })));
            await db.SaveChangesAsync(ct);
        }
    }
}
