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
    }

    public void MarkFailed(string error, DateTimeOffset retryAt)
    {
        Attempts++;
        Error = error.Length > 2000 ? error[..2000] : error;
        NextAttemptAt = retryAt;
    }

    public void Progress(string cursor) => Cursor = cursor;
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
        message.HasIndex(m => new { m.ProcessedAt, m.NextAttemptAt, m.CreatedAt }); // the dispatcher's pending query
    }
}

/// <summary>Handles the messages of one kind, in the worker, acting for the message's Tenant. Must be idempotent.</summary>
public interface IOutboxHandler
{
    string Kind { get; }

    /// <summary>Does the work; may record progress with <see cref="OutboxMessage.Progress"/> and save it through the dispatcher.</summary>
    Task HandleAsync(OutboxMessage message, Func<Task> saveProgress, CancellationToken cancellationToken);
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
}

/// <summary>Handles the pending messages of a kind now, in the caller's scope: before a Pre-bill (ADR-0041 §6) and in tests.</summary>
public interface IOutboxDrain
{
    Task<int> DrainAsync(string kind, CancellationToken cancellationToken);
}
