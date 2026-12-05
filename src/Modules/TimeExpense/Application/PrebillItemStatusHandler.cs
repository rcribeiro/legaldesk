using LegalDesk.Modules.Billing.Contracts;
using LegalDesk.Modules.TimeExpense.Contracts;
using LegalDesk.Modules.TimeExpense.Domain;
using LegalDesk.Modules.TimeExpense.Infrastructure;
using LegalDesk.Platform.Messaging.Contracts;
using LegalDesk.Platform.Tenancy.Contracts;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Modules.TimeExpense.Application;

/// <summary>The consumer's batch size (5,000 entries a transaction) and a test seam before each batch's commit.</summary>
public sealed class PrebillItemSyncOptions
{
    public int BatchSize { get; set; } = 5_000;

    /// <summary>Tests only: runs before each batch commits (throwing rolls the batch back, as a crash would).</summary>
    public Func<Guid, int, Task>? BeforeCommit { get; set; }
}

/// <summary>
/// Applies a Pre-bill's item-status generation to its Time Entries (docs/specs/invoices.md §3.4 step 7, §3.4.1), in the worker. Per batch
/// of the Pre-bill's time lines (keyset over Billing's <see cref="IPrebillLineSources"/>), in one transaction under the Pre-bill's
/// <see cref="PrebillItemSync"/> row: a message below the stored generation is stale and skipped, an equal one resumes after the last
/// committed batch, a higher one starts over. Each batch sets the target only on the entries still on a Pre-bill whose status differs (it
/// never toggles), writes their history rows and moves the keyset. The last batch publishes <see cref="PrebillItemStatusDone"/>.
/// </summary>
internal sealed class PrebillItemStatusHandler(TimeExpenseDbContext db, IPrebillLineSources lines, PrebillItemSyncOptions options, TimeProvider clock)
    : IOutboxHandler
{
    /// <summary>Who changed the entries, by the act behind the target: an Invoice issue, or an Invoice cancel (step 7).</summary>
    public static string UserFor(string target) => target == PrebillItemTargets.Billed ? "system:invoice-issue" : "system:invoice-cancel";

    public string Kind => PrebillItemStatus.Kind;

    public async Task<bool> HandleAsync(OutboxMessage message, Func<Task> saveProgress, DateTimeOffset deadline, CancellationToken cancellationToken)
    {
        var status = PrebillItemStatus.FromJson(message.Scope);
        if (!PrebillItemTargets.All.Contains(status.Target))
        {
            throw new FormatException($"Unknown item-status target '{status.Target}'.");
        }

        var user = UserFor(status.Target);
        await EnsureRowAsync(status, cancellationToken);
        var batch = 0;
        while (true)
        {
            db.ChangeTracker.Clear();
            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
            await LockAsync(status.PrebillId, cancellationToken);
            var sync = await db.PrebillItemSyncs.SingleAsync(s => s.PrebillId == status.PrebillId, cancellationToken);
            var now = clock.GetUtcNow();
            if (sync.Generation > status.Generation)
            {
                return true; // stale: a newer act already replaced it (rolled back: nothing written)
            }

            if (sync.Generation < status.Generation)
            {
                sync.Restart(status.Generation, status.Target, status.InvoiceRef, await lines.TimeEntryCountAsync(status.PrebillId, cancellationToken), now);
            }

            if (!sync.Finished)
            {
                var ids = await lines.TimeEntriesAsync(status.PrebillId, sync.AfterEntryId, options.BatchSize, cancellationToken);
                if (ids.Count > 0)
                {
                    await ApplyAsync(ids, status, user, now, cancellationToken);
                    sync.Advance(ids[^1], ids.Count, now);
                }

                if (ids.Count < options.BatchSize)
                {
                    sync.Finish(now);
                }
            }

            if (sync.Finished)
            {
                // Every line went through: Billing records the generation done (again, harmlessly, on a redelivery).
                db.Outbox.Add(OutboxMessage.Create(PrebillItemStatusDone.Kind, new PrebillItemStatusDone(status.PrebillId, status.Generation, status.Target).ToJson(), now));
            }

            await db.SaveChangesAsync(cancellationToken);
            if (options.BeforeCommit is { } hook)
            {
                await hook(status.PrebillId, batch);
            }

            await transaction.CommitAsync(cancellationToken);
            batch++;
            if (sync.Finished)
            {
                return true;
            }

            if (clock.GetUtcNow() >= deadline)
            {
                return false; // resumed by the next run, after this committed batch
            }

            await saveProgress(); // still working: the dispatcher's lease is renewed after each batch
        }
    }

    /// <summary>The Pre-bill's row exists before any batch locks it (two first messages at once: one insert wins, the other finds it).</summary>
    private async Task EnsureRowAsync(PrebillItemStatus status, CancellationToken ct)
    {
        if (await db.PrebillItemSyncs.AsNoTracking().AnyAsync(s => s.PrebillId == status.PrebillId, ct))
        {
            return;
        }

        // Generation 0: the first batch's transaction starts the message's generation under the lock, as any newer one.
        db.PrebillItemSyncs.Add(PrebillItemSync.Start(status.PrebillId, 0, status.Target, null, 0, clock.GetUtcNow()));
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException e) when (DbErrors.IsUniqueViolation(e))
        {
            // Another run inserted it meanwhile.
        }

        db.ChangeTracker.Clear();
    }

    /// <summary>
    /// The Pre-bill's sync row, at most 5 s (WAIT 5 on Oracle, <c>lock_timeout</c> on PostgreSQL, as every worker lock, §3.4.3 item v):
    /// only a second run of the same message (a lost lease) waits here, and a timeout fails this run, which the dispatcher retries.
    /// </summary>
    private async Task LockAsync(Guid prebillId, CancellationToken ct)
    {
        if (db.IsOracle())
        {
            await db.Database.ExecuteSqlAsync($"SELECT PREBILL_ID FROM PREBILL_ITEM_SYNC WHERE PREBILL_ID = {prebillId} FOR UPDATE WAIT 5", ct);
            return;
        }

        await db.Database.ExecuteSqlRawAsync("SET LOCAL lock_timeout = '5s'", ct);
        await db.Database.ExecuteSqlAsync($"SELECT prebill_id FROM prebill_item_sync WHERE prebill_id = {prebillId} FOR UPDATE", ct);
    }

    /// <summary>
    /// One batch: the entries still on a Pre-bill whose status is not the target's, read then updated with the same filter (the entries
    /// are locked to the Pre-bill, so no User changes them between the two), 500 ids a statement; one history row each.
    /// </summary>
    private async Task ApplyAsync(IReadOnlyList<Guid> ids, PrebillItemStatus status, string user, DateTimeOffset now, CancellationToken ct)
    {
        var (action, after) = status.Target switch
        {
            PrebillItemTargets.Billed => ("billed", BillingStatus.Billed),
            PrebillItemTargets.OnPrebill => ("unbilled-invoice-canceled", BillingStatus.Unbilled),
            _ => ("released-invoice-canceled", BillingStatus.Unbilled),
        };
        foreach (var chunk in ids.Chunk(QueryableIn.ChunkSize))
        {
            var list = chunk.ToList();
            var linked = db.TimeEntries.Where(e => list.Contains(e.Id) && e.OnPreBill);
            var due = status.Target switch
            {
                PrebillItemTargets.Billed => linked.Where(e => e.BillingStatus == BillingStatus.Unbilled),
                PrebillItemTargets.OnPrebill => linked.Where(e => e.BillingStatus == BillingStatus.Billed),
                _ => linked,
            };
            var rows = await due.AsNoTracking().OrderBy(e => e.Id).Select(e => new { e.Id, e.ApprovalStatus, e.BillingStatus, e.InvoiceRef }).ToListAsync(ct);
            if (rows.Count == 0)
            {
                continue;
            }

            var reference = status.Target == PrebillItemTargets.Billed ? status.InvoiceRef : null;
            var onPrebill = status.Target != PrebillItemTargets.Released;
            await due.ExecuteUpdateAsync(s => s
                .SetProperty(e => e.BillingStatus, after)
                .SetProperty(e => e.InvoiceRef, reference)
                .SetProperty(e => e.OnPreBill, onPrebill)
                .SetProperty(e => e.UpdatedBy, user)
                .SetProperty(e => e.UpdatedAt, now)
                .SetProperty(e => e.Version, e => e.Version + 1), ct);
            db.TimeEntryApprovalChanges.AddRange(rows.Select(r => TimeEntryApprovalChange.OfBilling(r.Id, action, r.ApprovalStatus,
            [
                new FieldChange("billingStatus", r.BillingStatus.ToString(), after.ToString()),
                new FieldChange("invoiceRef", r.InvoiceRef?.ToString(), reference?.ToString()),
                new FieldChange("prebillItemStatus", null, $"{status.PrebillId}/{status.Generation}"),
            ], null, user, now)));
        }
    }
}

/// <summary>The consumer's position for a Pre-bill (one row by key), for Billing's screens.</summary>
internal sealed class PrebillItemProgress(TimeExpenseDbContext db) : IPrebillItemProgress
{
    public async Task<PrebillItemApplied?> GetAsync(Guid prebillId, CancellationToken cancellationToken) =>
        await db.PrebillItemSyncs.AsNoTracking().Where(s => s.PrebillId == prebillId && s.Generation > 0)
            .Select(s => new PrebillItemApplied(s.Generation, s.Target, s.Applied, s.Total, s.Finished)).FirstOrDefaultAsync(cancellationToken);
}
