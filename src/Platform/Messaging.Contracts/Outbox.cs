using LegalDesk.Platform.Tenancy.Contracts;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace LegalDesk.Platform.Messaging.Contracts;

/// <summary>
/// A change that other work must follow, written in the same transaction as the change (the transactional outbox, ADR-0041 §3).
/// <see cref="Kind"/> picks the handler; <see cref="Scope"/> is the handler's JSON (e.g. which Matters, Professionals or entries).
/// A publisher maps this type in its own DbContext with <see cref="OutboxModel.MapOutbox"/> and adds rows with
/// <see cref="Create"/>; the Messaging module owns the table and the worker dispatches the rows in order.
/// </summary>
public sealed class OutboxMessage
{
    public const int KindMaxLength = 60;
    public const int ScopeMaxLength = 4000;

    private OutboxMessage()
    {
        Kind = Scope = "";
    }

    public Guid Id { get; private set; }
    public string Kind { get; private set; }
    public string Scope { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }

    /// <summary>When it was handled (or coalesced into an identical one); null while pending.</summary>
    public DateTimeOffset? ProcessedAt { get; private set; }

    public int Attempts { get; private set; }

    /// <summary>Not before this moment (backoff after a failure).</summary>
    public DateTimeOffset NextAttemptAt { get; private set; }

    public string? Error { get; private set; }

    /// <summary>A handler's progress (e.g. the last entry it revalued), so a restarted worker resumes, not restarts.</summary>
    public string? Cursor { get; private set; }

    /// <summary>
    /// Until when a worker (or a Pre-bill's readiness check) holds it: a live claim, unlike <see cref="NextAttemptAt"/> in the future
    /// after a failure, which is only a backoff. Null when nobody holds it; an expired one is free to claim at once.
    /// </summary>
    public DateTimeOffset? LeasedUntil { get; private set; }

    public static OutboxMessage Create(string kind, string scope, DateTimeOffset now) => new()
    {
        Id = Guid.CreateVersion7(now),
        Kind = kind,
        Scope = scope.Length > ScopeMaxLength ? throw new ArgumentException("An outbox scope is at most 4,000 characters; split the change.", nameof(scope)) : scope,
        CreatedAt = now,
        NextAttemptAt = now,
    };

    public void MarkDone(DateTimeOffset now)
    {
        ProcessedAt = now;
        Error = null;
        LeasedUntil = null;
    }

    public void MarkFailed(string error, DateTimeOffset retryAt)
    {
        Attempts++;
        Error = error.Length > 2000 ? error[..2000] : error;
        NextAttemptAt = retryAt;
        LeasedUntil = null;
    }

    public void Progress(string cursor) => Cursor = cursor;

    /// <summary>A newer identical change was coalesced into this one: its work must start over, so nothing after the cursor is lost.</summary>
    public void RestartProgress() => Cursor = null;

    /// <summary>A worker's claim, extended while the handler works (saved with its progress).</summary>
    public void RenewLease(DateTimeOffset until)
    {
        NextAttemptAt = until;
        LeasedUntil = until;
    }

    /// <summary>Its run's time is up: released with its cursor, due again now, so the next run (or another Tenant first) goes on.</summary>
    public void Yield(DateTimeOffset now)
    {
        NextAttemptAt = now;
        LeasedUntil = null;
    }
}

/// <summary>Maps <see cref="OutboxMessage"/> in a publisher's DbContext without migrations (the Messaging module owns the table).</summary>
public static class OutboxModel
{
    public const string Table = "outbox_message";

    public static void MapOutbox(this ModelBuilder modelBuilder, DbContext context, bool ownsTable = false)
    {
        var message = modelBuilder.Entity<OutboxMessage>();
        message.ToTable(context.PortableTable(Table), t =>
        {
            if (!ownsTable)
            {
                t.ExcludeFromMigrations();
            }
        });
        message.Property(m => m.Id).ValueGeneratedNever();
        message.Property(m => m.Kind).HasMaxLength(OutboxMessage.KindMaxLength);
        message.Property(m => m.Scope).HasMaxLength(OutboxMessage.ScopeMaxLength).HasPortableName(context, "scope_json");
        message.Property(m => m.Error).HasMaxLength(2000);
        message.Property(m => m.Cursor).HasMaxLength(200);
        if (!ownsTable)
        {
            message.Ignore(m => m.LeasedUntil); // publishers only insert; the claim is the Messaging module's
        }

        message.HasIndex(m => new { m.ProcessedAt, m.NextAttemptAt, m.CreatedAt }); // the dispatcher's pending query
    }
}

/// <summary>Handles the messages of one kind, in the worker, acting for the message's Tenant. Must be idempotent.</summary>
public interface IOutboxHandler
{
    string Kind { get; }

    /// <summary>
    /// Does the work; records progress with <see cref="OutboxMessage.Progress"/> and saves it through <paramref name="saveProgress"/>
    /// (which also renews the lease). Past <paramref name="deadline"/> it stops after the batch it is on and returns false: the
    /// dispatcher releases the message with its cursor and the next run resumes it. True when the work is done.
    /// </summary>
    Task<bool> HandleAsync(OutboxMessage message, Func<Task> saveProgress, DateTimeOffset deadline, CancellationToken cancellationToken);
}

public static class OutboxServiceCollectionExtensions
{
    public static IServiceCollection AddOutboxHandler<THandler>(this IServiceCollection services)
        where THandler : class, IOutboxHandler =>
        services.AddScoped<IOutboxHandler, THandler>();
}

/// <summary>How many messages are pending for the current Tenant, for screens that show "updating" (ADR-0041 §6).</summary>
public interface IOutboxStatus
{
    Task<int> PendingAsync(string kind, CancellationToken cancellationToken);

    /// <summary>The oldest pending messages of a kind (at most <paramref name="take"/>), to tell whether one touches a record.</summary>
    Task<IReadOnlyList<OutboxMessage>> PendingMessagesAsync(string kind, int take, CancellationToken cancellationToken);
}

/// <summary>Handles pending messages now, in the caller's scope (tests and tools).</summary>
public interface IOutboxDrain
{
    /// <summary>Every pending message of the kind that is due, to the end (no time budget).</summary>
    Task<int> DrainAsync(string kind, CancellationToken cancellationToken);
}

/// <summary>
/// The pending messages of a kind, read and claimed one by one, for a caller that must know nothing pending touches its records
/// (before a Pre-bill, ADR-0041 §6): it snapshots the pending ones by keyset, claims those that are due (so no worker handles them
/// meanwhile), waits only for the ones another worker holds, does its own bounded work, and releases its claims.
/// </summary>
public interface IOutboxClaims
{
    /// <summary>Pending messages of the kind after <paramref name="after"/> (creation time, id), oldest first.</summary>
    Task<IReadOnlyList<OutboxMessage>> PendingPageAsync(string kind, (DateTimeOffset CreatedAt, Guid Id)? after, int take, CancellationToken cancellationToken);

    /// <summary>
    /// Claims a pending message for <paramref name="lease"/>, whether due or waiting for a retry; null only when a live claim holds
    /// it (a worker handling it now). An expired claim (a worker that died) is taken at once. The claim returned is the caller's
    /// token: renewing and releasing touch the message only while that claim is still the live one.
    /// </summary>
    Task<OutboxClaim?> TryClaimAsync(Guid id, TimeSpan lease, CancellationToken cancellationToken);

    /// <summary>Of these, the ones still pending under a live claim (a worker handling them now).</summary>
    Task<IReadOnlyList<Guid>> HeldAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken);

    /// <summary>Extends the caller's claims while its own work goes on; returns them renewed (a claim lost meanwhile drops out).</summary>
    Task<IReadOnlyList<OutboxClaim>> RenewAsync(IReadOnlyCollection<OutboxClaim> claims, TimeSpan lease, CancellationToken cancellationToken);

    /// <summary>
    /// Releases the caller's claims, cursor and retry time kept: the worker still does their work for other records. A claim that
    /// expired and was taken by a worker is left alone.
    /// </summary>
    Task ReleaseAsync(IReadOnlyCollection<OutboxClaim> claims, CancellationToken cancellationToken);

    /// <summary>How many messages of the kind are still pending although created before <paramref name="before"/> (§7: none older than an hour).</summary>
    Task<int> PendingOlderThanAsync(string kind, DateTimeOffset before, CancellationToken cancellationToken);
}

/// <summary>A caller's claim on an outbox message: its id and the claim's end, which identifies the claim (whole milliseconds).</summary>
public sealed record OutboxClaim(Guid Id, DateTimeOffset Until);
