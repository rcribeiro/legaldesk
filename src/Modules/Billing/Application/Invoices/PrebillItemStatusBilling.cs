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
/// Time &amp; Expense finished a generation (§3.4.1): <i>d</i> = that generation when it is still the Pre-bill's <i>g</i> and above <i>d</i>.
/// One conditional update of the header row by key (level 2 of the lock order, held for that statement only); a redelivered or stale
/// message changes nothing.
/// </summary>
internal sealed class PrebillItemStatusDoneHandler(BillingDbContext db) : IOutboxHandler
{
    public string Kind => PrebillItemStatusDone.Kind;

    public async Task<bool> HandleAsync(OutboxMessage message, Func<Task> saveProgress, DateTimeOffset deadline, CancellationToken cancellationToken)
    {
        var done = PrebillItemStatusDone.FromJson(message.Scope);
        await db.Prebills.Where(p => p.Id == done.PrebillId && p.ItemStatusGeneration == done.Generation && p.ItemStatusDone < done.Generation)
            .ExecuteUpdateAsync(u => u.SetProperty(p => p.ItemStatusDone, done.Generation), cancellationToken);
        return true;
    }
}
