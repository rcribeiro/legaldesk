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
/// messages are deleted after 7 days. A run has a time budget (<see cref="Budget"/>) and a message cap (<see cref="PerRun"/>):
/// a message whose work outlasts it is released with its cursor and resumed by the next run, so one Tenant's large change (every
/// entry, say) never holds the worker from the other Tenants or from their notifications and exports.
/// </summary>
internal sealed partial class OutboxDispatcher(MessagingDbContext db, IEnumerable<IOutboxHandler> handlers, TimeProvider clock, ILogger<OutboxDispatcher> logger)
    : IPeriodicJob
{
    internal const int Batch = 50;

    /// <summary>At most this many messages per Tenant per run.</summary>
    internal const int PerRun = 20;

    /// <summary>At most this long per Tenant per run (a handler stops after the batch it is on).</summary>
    internal static readonly TimeSpan Budget = TimeSpan.FromSeconds(2);

    public string Name => "outbox-dispatcher";

    public TimeSpan Interval => TimeSpan.FromSeconds(2);

    public async Task RunAsync(CancellationToken cancellationToken) =>
        await DrainAsync(null, PerRun, clock.GetUtcNow() + Budget, cancellationToken);

    /// <summary>
    /// Handles due pending messages (of <paramref name="kind"/>, when given), at most <paramref name="limit"/>, until
    /// <paramref name="deadline"/>; returns how many it finished.
    /// </summary>
    public async Task<int> DrainAsync(string? kind, int limit, DateTimeOffset deadline, CancellationToken cancellationToken)
    {
        var byKind = handlers.ToDictionary(h => h.Kind, StringComparer.Ordinal);
        var handled = 0;
        var started = 0;
        while (started < limit && clock.GetUtcNow() < deadline)
        {
            var now = clock.GetUtcNow();
            var query = db.Messages.Where(m => m.ProcessedAt == null && m.NextAttemptAt <= now && (m.LeasedUntil == null || m.LeasedUntil <= now));
            if (kind is not null)
            {
                query = query.Where(m => m.Kind == kind);
            }

            // Small targeted changes first, then the long ones (every entry, or one already under way): a long change spanning many
            // runs never holds back an entry's or a Matter's change saved after it (no head-of-line blocking).
            var pending = await query
                .OrderBy(m => m.Cursor != null || m.Scope.Contains("\"all\":true") ? 1 : 0)
                .ThenBy(m => m.CreatedAt).ThenBy(m => m.Id).Take(Batch).ToListAsync(cancellationToken);
            if (pending.Count == 0)
            {
                break;
            }

            var yielded = false;
            foreach (var group in pending.GroupBy(m => (m.Kind, m.Scope)))
            {
                if (started >= limit || clock.GetUtcNow() >= deadline)
                {
                    break;
                }

                var first = group.First();

                // Claim with a lease, so two workers never handle the same message at once: only the one whose update finds it
                // still due moves its next attempt 10 minutes on. A worker that dies leaves it due again when the lease ends.
                var due = first.NextAttemptAt;
                var lease = now.AddMinutes(10);
                if (await db.Messages.Where(m => m.Id == first.Id && m.ProcessedAt == null && m.NextAttemptAt == due && (m.LeasedUntil == null || m.LeasedUntil <= now))
                        .ExecuteUpdateAsync(u => u.SetProperty(m => m.NextAttemptAt, lease).SetProperty(m => m.LeasedUntil, lease), cancellationToken) != 1)
                {
                    continue;
                }

                first.RenewLease(lease); // the tracked copy agrees with the row, so saving progress never undoes the claim
                started++;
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
                    await db.SaveChangesAsync(cancellationToken);
                    continue;
                }

                try
                {
                    var done = await handler.HandleAsync(first, async () =>
                    {
                        first.RenewLease(clock.GetUtcNow().AddMinutes(10)); // still working: keep the claim
                        await db.SaveChangesAsync(cancellationToken);
                    }, deadline, cancellationToken);
                    if (done)
                    {
                        first.MarkDone(clock.GetUtcNow());
                        handled++;
                    }
                    else
                    {
                        first.Yield(clock.GetUtcNow()); // time's up: the next run resumes from its cursor
                        yielded = true;
                    }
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
                if (yielded)
                {
                    break;
                }
            }

            db.ChangeTracker.Clear();
            if (yielded || pending.Count < Batch)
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
        await db.Messages.AsNoTracking().Where(m => m.ProcessedAt == null && m.Kind == kind).OrderBy(m => m.CreatedAt).ThenBy(m => m.Id).Take(take).ToListAsync(cancellationToken);
}

internal sealed class OutboxDrain(OutboxDispatcher dispatcher) : IOutboxDrain
{
    public Task<int> DrainAsync(string kind, CancellationToken cancellationToken) =>
        dispatcher.DrainAsync(kind, int.MaxValue, DateTimeOffset.MaxValue, cancellationToken);
}

internal sealed class OutboxClaims(MessagingDbContext db, TimeProvider clock) : IOutboxClaims
{
    public async Task<IReadOnlyList<OutboxMessage>> PendingPageAsync(string kind, (DateTimeOffset CreatedAt, Guid Id)? after, int take, CancellationToken cancellationToken)
    {
        var query = db.Messages.AsNoTracking().Where(m => m.ProcessedAt == null && m.Kind == kind);
        if (after is { } a)
        {
            query = query.Where(m => m.CreatedAt > a.CreatedAt || m.CreatedAt == a.CreatedAt && m.Id.CompareTo(a.Id) > 0);
        }

        return await query.OrderBy(m => m.CreatedAt).ThenBy(m => m.Id).Take(take).ToListAsync(cancellationToken);
    }

    public async Task<OutboxClaim?> TryClaimAsync(Guid id, TimeSpan lease, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        DateTimeOffset? until = Whole(now + lease);
        return await db.Messages.Where(m => m.Id == id && m.ProcessedAt == null && (m.LeasedUntil == null || m.LeasedUntil <= now))
            .ExecuteUpdateAsync(u => u.SetProperty(m => m.LeasedUntil, until), cancellationToken) == 1
            ? new OutboxClaim(id, until.Value)
            : null;
    }

    public async Task<IReadOnlyList<Guid>> HeldAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken)
    {
        if (ids.Count == 0)
        {
            return [];
        }

        var now = clock.GetUtcNow();
        var list = ids.ToList();
        return await db.Messages.AsNoTracking().Where(m => list.Contains(m.Id) && m.ProcessedAt == null && m.LeasedUntil > now)
            .Select(m => m.Id).ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<OutboxClaim>> RenewAsync(IReadOnlyCollection<OutboxClaim> claims, TimeSpan lease, CancellationToken cancellationToken)
    {
        var renewed = new List<OutboxClaim>();
        DateTimeOffset? until = Whole(clock.GetUtcNow() + lease);
        foreach (var claim in claims)
        {
            DateTimeOffset? mine = claim.Until;
            if (await db.Messages.Where(m => m.Id == claim.Id && m.ProcessedAt == null && m.LeasedUntil == mine)
                    .ExecuteUpdateAsync(u => u.SetProperty(m => m.LeasedUntil, until), cancellationToken) == 1)
            {
                renewed.Add(claim with { Until = until.Value });
            }
        }

        return renewed;
    }

    public async Task ReleaseAsync(IReadOnlyCollection<OutboxClaim> claims, CancellationToken cancellationToken)
    {
        foreach (var claim in claims)
        {
            DateTimeOffset? mine = claim.Until;
            await db.Messages.Where(m => m.Id == claim.Id && m.ProcessedAt == null && m.LeasedUntil == mine)
                .ExecuteUpdateAsync(u => u.SetProperty(m => m.LeasedUntil, (DateTimeOffset?)null), cancellationToken);
        }
    }

    /// <summary>Whole milliseconds, so the claim compares equal to what both databases store.</summary>
    private static DateTimeOffset Whole(DateTimeOffset at) =>
        new(at.UtcTicks - at.UtcTicks % TimeSpan.TicksPerMillisecond, TimeSpan.Zero);

    public Task<int> PendingOlderThanAsync(string kind, DateTimeOffset before, CancellationToken cancellationToken) =>
        db.Messages.CountAsync(m => m.ProcessedAt == null && m.Kind == kind && m.CreatedAt < before, cancellationToken);
}
