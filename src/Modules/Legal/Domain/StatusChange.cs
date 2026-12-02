namespace LegalDesk.Modules.Legal.Domain;

[System.Text.Json.Serialization.JsonConverter(typeof(System.Text.Json.Serialization.JsonStringEnumConverter<StatusChangeKind>))]
public enum StatusChangeKind
{
    Closed,
    Reopened,
    TimeEntriesBlocked,
    TimeEntriesUnblocked,
    ExpensesBlocked,
    ExpensesUnblocked,
    Deactivated,
    Reactivated,
}

/// <summary>
/// One status change of a Client or Matter: who, when and why (ADR-0024). Never edited. Each kind of record has its own
/// history table with a foreign key to it (client_status_change, matter_status_change).
/// </summary>
public abstract class StatusChange
{
    public Guid Id { get; private set; }

    /// <summary><c>client</c> or <c>matter</c> (not stored: the table says it).</summary>
    public abstract string EntityType { get; }

    /// <summary>The Client's or Matter's id (column client_id or matter_id, with its foreign key).</summary>
    public Guid EntityId { get; private set; }

    public StatusChangeKind Kind { get; private set; }
    /// <summary>Why; null when none was needed or given (unblocking, reactivating). Never "": Oracle stores '' as NULL (ADR-0026).</summary>
    public string? Reason { get; private set; }
    public string ChangedBy { get; private set; } = "";
    public DateTimeOffset ChangedAt { get; private set; }

    internal static StatusChange For(Client client, StatusChangeKind kind, string reason, string user, DateTimeOffset now) =>
        Fill(new ClientStatusChange(), client.Id, kind, reason, user, now, reasonRequired: true);

    internal static StatusChange ForMatter(Guid matterId, StatusChangeKind kind, string reason, string user, DateTimeOffset now, bool reasonRequired = true) =>
        Fill(new MatterStatusChange(), matterId, kind, reason, user, now, reasonRequired);

    private static StatusChange Fill(StatusChange change, Guid entityId, StatusChangeKind kind, string reason, string user, DateTimeOffset now, bool reasonRequired)
    {
        if (reasonRequired && string.IsNullOrWhiteSpace(reason))
        {
            throw new DomainException("reason-required", "A reason is required.");
        }

        change.Id = Guid.CreateVersion7(now);
        change.EntityId = entityId;
        change.Kind = kind;
        change.Reason = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim();
        change.ChangedBy = user;
        change.ChangedAt = now;
        return change;
    }
}

public sealed class ClientStatusChange : StatusChange
{
    public override string EntityType => "client";
}

public sealed class MatterStatusChange : StatusChange
{
    public override string EntityType => "matter";
}

/// <summary>A business rule was broken; the code is stable for the UI to translate.</summary>
public sealed class DomainException(string code, string message) : Exception(message)
{
    public string Code { get; } = code;
}
