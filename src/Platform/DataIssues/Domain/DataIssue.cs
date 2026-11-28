using LegalDesk.Platform.DataIssues.Contracts;

namespace LegalDesk.Platform.DataIssues.Domain;

/// <summary>A Data Issue (glossary; ADR-0028). Unique per entity, record and code.</summary>
public sealed class DataIssue
{
    public Guid Id { get; init; }
    public required string Entity { get; init; }
    public Guid RecordId { get; init; }
    public required string Code { get; init; }
    public DataIssueStatus Status { get; private set; }

    /// <summary>Where the issue came from; "migration" for the Pre-load and the Delta.</summary>
    public required string Origin { get; init; }

    public string? LegacyId { get; private set; }
    public string? LegacyValue { get; private set; }
    public DateTimeOffset RaisedAt { get; private set; }
    public DateTimeOffset? ClosedAt { get; private set; }
    public string? ClosedBy { get; private set; }
    public string? Note { get; private set; }

    public static DataIssue Raise(DataIssueInput input, string origin, DateTimeOffset now) => new()
    {
        Id = Guid.NewGuid(),
        Entity = input.Entity,
        RecordId = input.RecordId,
        Code = input.Code,
        Origin = origin,
        Status = DataIssueStatus.Open,
        LegacyId = input.LegacyId,
        LegacyValue = input.LegacyValue,
        RaisedAt = now,
    };

    /// <summary>Raised again by a later run: values refreshed; reopened if it had been resolved, but an acceptance stands.</summary>
    public void Refresh(DataIssueInput input, DateTimeOffset now)
    {
        LegacyId = input.LegacyId;
        LegacyValue = input.LegacyValue;
        if (Status == DataIssueStatus.Resolved)
        {
            Status = DataIssueStatus.Open;
            RaisedAt = now;
            ClosedAt = null;
            ClosedBy = null;
            Note = null;
        }
    }

    public bool Resolve(string by, string note, DateTimeOffset now)
    {
        if (Status != DataIssueStatus.Open)
        {
            return false;
        }

        (Status, ClosedAt, ClosedBy, Note) = (DataIssueStatus.Resolved, now, by, note);
        return true;
    }

    public bool Accept(string by, string reason, DateTimeOffset now)
    {
        if (Status != DataIssueStatus.Open)
        {
            return false;
        }

        (Status, ClosedAt, ClosedBy, Note) = (DataIssueStatus.Accepted, now, by, reason);
        return true;
    }

    public DataIssueView ToView() => new(Id, Entity, RecordId, Code, Status, LegacyId, LegacyValue, RaisedAt, ClosedAt, ClosedBy, Note);
}
