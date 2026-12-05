using LegalDesk.Modules.Billing.Contracts;
using LegalDesk.Modules.Billing.Domain;
using LegalDesk.Modules.Billing.Infrastructure;
using LegalDesk.Platform.Messaging.Contracts;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Modules.Billing.Application.Invoices;

/// <summary>A Pre-bill's time lines for Time &amp; Expense's item-status consumer (invoices.md §3.4.1), by the unique (prebill_id, source_id).</summary>
internal sealed class PrebillLineSources(BillingDbContext db) : IPrebillLineSources
{
    public async Task<IReadOnlyList<Guid>> TimeEntriesAsync(Guid prebillId, Guid? after, int take, CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(take, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(take, 5_000);
        var query = db.PrebillLines.AsNoTracking().Where(l => l.PrebillId == prebillId && l.Kind == PrebillLineKind.Time);
        if (after is { } a)
        {
            query = query.Where(l => l.SourceId.CompareTo(a) > 0);
        }

        return await query.OrderBy(l => l.SourceId).Select(l => l.SourceId).Take(take).ToListAsync(cancellationToken);
    }

    public Task<int> TimeEntryCountAsync(Guid prebillId, CancellationToken cancellationToken) =>
        db.PrebillLines.AsNoTracking().CountAsync(l => l.PrebillId == prebillId && l.Kind == PrebillLineKind.Time, cancellationToken);
}

/// <summary>
/// Time &amp; Expense finished a generation (§3.4.1). Billing, which owns the valuations, then freezes them (target <c>billed</c>: the value
/// the entry was billed with stays, ADR-0041 §5) or thaws them (the step-7 targets, Unbilled again) for the Pre-bill's time lines, by
/// keyset over <c>prebill_line (prebill_id, source_id)</c> in batches of 5,000 ids, 500 a statement, each batch idempotent and its keyset
/// saved as the message's cursor; then <i>d</i> = that generation when it is still the Pre-bill's <i>g</i> and above <i>d</i> (one
/// conditional update of the header by key). A stale generation (a newer act started) changes nothing: the newer one does its own.
/// </summary>
internal sealed class PrebillItemStatusDoneHandler(BillingDbContext db, BillingClock clock) : IOutboxHandler
{
    public const int Batch = 5_000;

    private const int Chunk = 500;

    public string Kind => PrebillItemStatusDone.Kind;

    public async Task<bool> HandleAsync(OutboxMessage message, Func<Task> saveProgress, DateTimeOffset deadline, CancellationToken cancellationToken)
    {
        var done = PrebillItemStatusDone.FromJson(message.Scope);
        var current = await db.Prebills.AsNoTracking().Where(p => p.Id == done.PrebillId)
            .Select(p => new { p.ItemStatusGeneration, p.ItemStatusDone }).FirstOrDefaultAsync(cancellationToken);
        if (current is null || current.ItemStatusGeneration != done.Generation || current.ItemStatusDone >= done.Generation)
        {
            return true;
        }

        var lines = new PrebillLineSources(db);
        Guid? after = message.Cursor is { } cursor ? Guid.Parse(cursor) : null;
        while (true)
        {
            var ids = await lines.TimeEntriesAsync(done.PrebillId, after, Batch, cancellationToken);
            var now = clock.Now;
            foreach (var chunk in ids.Chunk(Chunk))
            {
                var list = chunk.ToList();
                if (done.Target == PrebillItemTargets.Billed)
                {
                    await db.Valuations.Where(v => list.Contains(v.TimeEntryId) && (v.State != ValuationState.Frozen || v.FrozenAt == null))
                        .ExecuteUpdateAsync(u => u.SetProperty(v => v.State, ValuationState.Frozen).SetProperty(v => v.FrozenAt, now)
                            .SetProperty(v => v.Version, v => v.Version + 1), cancellationToken);
                }
                else
                {
                    await db.Valuations.Where(v => list.Contains(v.TimeEntryId) && v.State == ValuationState.Frozen)
                        .ExecuteUpdateAsync(u => u.SetProperty(v => v.State, ValuationState.Current).SetProperty(v => v.FrozenAt, (DateTimeOffset?)null)
                            .SetProperty(v => v.Version, v => v.Version + 1), cancellationToken);
                }
            }

            if (ids.Count < Batch)
            {
                break;
            }

            after = ids[^1];
            message.Progress(after.Value.ToString());
            await saveProgress();
            if (clock.Now >= deadline)
            {
                return false; // the next run resumes after this batch
            }
        }

        await db.Prebills.Where(p => p.Id == done.PrebillId && p.ItemStatusGeneration == done.Generation && p.ItemStatusDone < done.Generation)
            .ExecuteUpdateAsync(u => u.SetProperty(p => p.ItemStatusDone, done.Generation), cancellationToken);
        return true;
    }
}
