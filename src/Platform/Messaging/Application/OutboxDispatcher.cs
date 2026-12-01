using LegalDesk.Platform.Jobs.Contracts;
using LegalDesk.Platform.Messaging.Contracts;
using LegalDesk.Platform.Messaging.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace LegalDesk.Platform.Messaging.Application;

/// <summary>
/// The worker's outbox dispatcher for one Tenant (ADR-0041 §4): pending messages in creation order, identical pending ones
/// (same kind and scope) coalesced into the oldest, each claimed with a 10-minute lease and handled by its kind's handler (at least
/// once: handlers are idempotent); a failure retries with backoff (1, 4, 16 minutes…) and stays visible with its error; handled
/// messages are deleted after 7 days.
/// </summary>
internal sealed partial class OutboxDispatcher(MessagingDbContext db, IEnumerable<IOutboxHandler> handlers, TimeProvider clock, ILogger<OutboxDispatcher> logger)
    : IPeriodicJob
{
    internal const int Batch = 50;

    /// <summary>At most this many messages per Tenant per run, so one Tenant's backlog never starves the others (fairness).</summary>
    internal const int PerRun = 20;

    public string Name => "outbox-dispatcher";

    public TimeSpan Interval => TimeSpan.FromSeconds(2);

    public async Task RunAsync(CancellationToken cancellationToken) => await DrainAsync(null, null, PerRun, cancellationToken);

    /// <summary>
    /// Handles pending messages (of <paramref name="kind"/> and selected by <paramref name="affects"/>, when given) that are due now,
    /// at most <paramref name="limit"/>; returns how many it handled.
    /// </summary>
    public async Task<int> DrainAsync(string? kind, Func<OutboxMessage, bool>? affects, int limit, CancellationToken cancellationToken)
    {
        var byKind = handlers.ToDictionary(h => h.Kind, StringComparer.Ordinal);
        var handled = 0;
        while (true)
        {
            var now = clock.GetUtcNow();
            var query = db.Messages.Where(m => m.ProcessedAt == null && m.NextAttemptAt <= now);
            if (kind is not null)
            {
                query = query.Where(m => m.Kind == kind);
            }

            var read = await query.OrderBy(m => m.CreatedAt).ThenBy(m => m.Id).Take(Batch).ToListAsync(cancellationToken);
            var pending = affects is null ? read : [.. read.Where(affects)];
            if (pending.Count == 0 || handled >= limit)
            {
                break;
            }

            foreach (var group in pending.GroupBy(m => (m.Kind, m.Scope)))
            {
                var first = group.First();

                // Claim with a lease, so two workers never handle the same message at once: only the one whose update finds it
                // still due moves its next attempt 10 minutes on. A worker that dies leaves it due again when the lease ends.
                var due = first.NextAttemptAt;
                var lease = now.AddMinutes(10);
                if (await db.Messages.Where(m => m.Id == first.Id && m.ProcessedAt == null && m.NextAttemptAt == due)
                        .ExecuteUpdateAsync(u => u.SetProperty(m => m.NextAttemptAt, lease), cancellationToken) != 1)
                {
                    continue;
                }

                foreach (var duplicate in group.Skip(1))
                {
                    duplicate.MarkDone(now); // coalesced: the first one does the same work
                }

                if (group.Count() > 1)
                {
                    first.RestartProgress(); // a newer change joined: start over, so the entries before the cursor see it too
                }

                if (!byKind.TryGetValue(first.Kind, out var handler))
                {
                    first.MarkFailed("no handler for this kind", now.AddHours(1));
                    continue;
                }

                try
                {
                    await handler.HandleAsync(first, async () =>
                    {
                        first.RenewLease(clock.GetUtcNow().AddMinutes(10)); // still working: keep the claim
                        await db.SaveChangesAsync(cancellationToken);
                    }, cancellationToken);
                    first.MarkDone(clock.GetUtcNow());
                    handled++;
                }
                catch (Exception e) when (e is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
                {
                    first.MarkFailed(e.Message, clock.GetUtcNow().AddMinutes(Math.Pow(4, Math.Min(first.Attempts, 5))));
                    if (first.Attempts >= 3)
                    {
                        LogFailing(e, first.Kind, first.Id, first.Attempts);
                    }
                }

                await db.SaveChangesAsync(cancellationToken);
            }

            if (read.Count < Batch)
            {
                break;
            }
        }

        var old = clock.GetUtcNow().AddDays(-7);
        await db.Messages.Where(m => m.ProcessedAt != null && m.ProcessedAt < old).ExecuteDeleteAsync(cancellationToken);
        return handled;
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Outbox message {Kind} {Id} failed {Attempts} times")]
    private partial void LogFailing(Exception error, string kind, Guid id, int attempts);
}

/// <summary>Pending messages of a kind, for "updating" (ADR-0041 §6).</summary>
internal sealed class OutboxStatus(MessagingDbContext db) : IOutboxStatus
{
    public Task<int> PendingAsync(string kind, CancellationToken cancellationToken) =>
        db.Messages.CountAsync(m => m.ProcessedAt == null && m.Kind == kind, cancellationToken);

    public async Task<IReadOnlyList<OutboxMessage>> PendingMessagesAsync(string kind, int take, CancellationToken cancellationToken) =>
        await db.Messages.AsNoTracking().Where(m => m.ProcessedAt == null && m.Kind == kind).OrderBy(m => m.CreatedAt).Take(take).ToListAsync(cancellationToken);
}

internal sealed class OutboxDrain(OutboxDispatcher dispatcher, MessagingDbContext db, TimeProvider clock) : IOutboxDrain
{
    public Task<int> DrainAsync(string kind, CancellationToken cancellationToken) => dispatcher.DrainAsync(kind, null, int.MaxValue, cancellationToken);

    public async Task<bool> DrainAsync(string kind, Func<OutboxMessage, bool> affects, TimeSpan timeout, CancellationToken cancellationToken)
    {
        var until = clock.GetUtcNow() + timeout;
        while (true)
        {
            await dispatcher.DrainAsync(kind, affects, int.MaxValue, cancellationToken);
            db.ChangeTracker.Clear();
            var left = (await db.Messages.AsNoTracking().Where(m => m.Kind == kind && m.ProcessedAt == null).ToListAsync(cancellationToken)).Count(affects);
            if (left == 0)
            {
                return true;
            }

            if (clock.GetUtcNow() >= until)
            {
                return false; // held by another worker or waiting for a retry: the caller raises it, never bills stale values
            }

            await Task.Delay(TimeSpan.FromMilliseconds(500), clock, cancellationToken);
        }
    }
}
