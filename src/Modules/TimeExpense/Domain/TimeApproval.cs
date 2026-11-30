using LegalDesk.Platform.Tenancy.Contracts;
using LegalDesk.Platform.Tenancy.Contracts.Lists;

namespace LegalDesk.Modules.TimeExpense.Domain;

/// <summary>
/// Where a Time Entry stands in Time Approval (glossary; ADR-0042 §5; LegalDesk 12 <c>FLUXO_APROVACAO</c> P / A / R). Every
/// new entry is Pending.
/// </summary>
[System.Text.Json.Serialization.JsonConverter(typeof(System.Text.Json.Serialization.JsonStringEnumConverter<ApprovalStatus>))]
public enum ApprovalStatus
{
    Pending,
    Approved,
    Rejected,
}

/// <summary>What a reviewer does with a Time Entry (docs/specs/timesheet-policies.md, "Time Approval").</summary>
[System.Text.Json.Serialization.JsonConverter(typeof(System.Text.Json.Serialization.JsonStringEnumConverter<ApprovalAction>))]
public enum ApprovalAction
{
    Approve,
    Reject,
    Undo,
}

/// <summary>
/// A named reason a reviewer picks when rejecting a Time Entry (glossary: Rejection Reason; LegalDesk 12
/// <c>CAD_MOTIVO_REPROVACAO</c>). A Tenant Admin list: no delete; an inactive reason stays on the entries that used it.
/// </summary>
public sealed class RejectionReason : IVersioned
{
    /// <summary>LegalDesk 12 <c>CAD_MOTIVO_REPROVACAO.DESCRICAO</c> is VARCHAR2(200).</summary>
    public const int NameMaxLength = 200;

    private RejectionReason()
    {
        Name = CreatedBy = UpdatedBy = "";
    }

    public Guid Id { get; private set; }
    public string Name { get; private set; }

    /// <summary>The name's search key (ListText.SearchKey).</summary>
    public string? NameSearch { get; private set; }

    public bool Active { get; private set; }
    public string? LegacySource { get; private set; }
    public string? LegacyId { get; private set; }
    public string CreatedBy { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public string UpdatedBy { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }
    public int Version { get; private set; }

    void IVersioned.IncrementVersion() => Version++;

    public static RejectionReason Create(string name, bool active, string user, DateTimeOffset now)
    {
        var reason = new RejectionReason { Id = Guid.CreateVersion7(now), CreatedBy = user, CreatedAt = now };
        reason.Update(name, active, user, now);
        return reason;
    }

    public void Update(string name, bool active, string user, DateTimeOffset now)
    {
        Name = name.Trim();
        NameSearch = ListText.SearchKey(Name);
        Active = active;
        UpdatedBy = user;
        UpdatedAt = now;
    }

    internal void SetLegacyKey(string source, string id)
    {
        LegacySource = source;
        LegacyId = id;
    }
}

/// <summary>One reason of a Time Entry's current rejection (LegalDesk 12 <c>FAT_TIMESHEET_FLUXO_APROV</c>).</summary>
public sealed class TimeEntryRejectionReason
{
    private TimeEntryRejectionReason()
    {
    }

    public Guid TimeEntryId { get; private set; }
    public Guid RejectionReasonId { get; private set; }

    public static TimeEntryRejectionReason Of(Guid timeEntryId, Guid reasonId) => new() { TimeEntryId = timeEntryId, RejectionReasonId = reasonId };
}

/// <summary>
/// One step in a Time Entry's approval (ADR-0042 §5): approve, reject, undo or resubmit, with the resulting status, the reasons'
/// names as they were, the note or response, who and when. Append-only; it outlives a deleted entry (no foreign key to it).
/// </summary>
public sealed class TimeEntryApprovalChange
{
    public const int TextMaxLength = 2000;

    private TimeEntryApprovalChange()
    {
        Action = ChangedBy = "";
    }

    public Guid Id { get; private set; }
    public Guid TimeEntryId { get; private set; }

    /// <summary><c>approve</c>, <c>reject</c>, <c>undo</c> or <c>resubmit</c>.</summary>
    public string Action { get; private set; }

    public ApprovalStatus Status { get; private set; }

    /// <summary>The rejection reasons' names, joined with "; ", as they were named then.</summary>
    public string? Reasons { get; private set; }

    /// <summary>The reviewer's note (reject) or the worker's response (resubmit).</summary>
    public string? Text { get; private set; }

    public string ChangedBy { get; private set; }
    public DateTimeOffset ChangedAt { get; private set; }

    public static TimeEntryApprovalChange Of(Guid timeEntryId, string action, ApprovalStatus status, string? reasons, string? text, string user, DateTimeOffset now) =>
        new()
        {
            Id = Guid.CreateVersion7(now),
            TimeEntryId = timeEntryId,
            Action = action,
            Status = status,
            Reasons = Clip(reasons),
            Text = Clip(text),
            ChangedBy = user,
            ChangedAt = now,
        };

    private static string? Clip(string? text) =>
        string.IsNullOrWhiteSpace(text) ? null : text.Length > TextMaxLength ? text[..TextMaxLength] : text;
}
