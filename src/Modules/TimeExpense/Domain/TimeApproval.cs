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

/// <summary>Which review a history row belongs to (ADR-0053 §9).</summary>
[System.Text.Json.Serialization.JsonConverter(typeof(System.Text.Json.Serialization.JsonStringEnumConverter<ReviewKind>))]
public enum ReviewKind
{
    /// <summary>The quality review (Time Approval) and the record.</summary>
    Quality,

    /// <summary>The Billing Review and the billing fields.</summary>
    Billing,

    /// <summary>
    /// A billing field changed by a reviewer from a Pre-bill (docs/specs/prebill-review.md §3.1, §3.16): the changes name the Pre-bill's
    /// number, and the row carries the act's request key, so an act's rows are found together.
    /// </summary>
    Prebill,
}

/// <summary>One field a review action changed, with the values before and after (ADR-0053 §9).</summary>
public sealed record FieldChange(string Field, object? Before, object? After);

/// <summary>
/// One step in a Time Entry's review history (ADR-0042 §5, ADR-0053 §9): quality (approve, reject, undo, resubmit, and a
/// reviewer's transfer or day change) or billing (mark-reviewed, undo-review, review-reset, billable-time, billable, billed-as,
/// edit-narrative), with the resulting approval status, the reasons' names as they were, the note, response or justification,
/// the fields changed (before and after), who and when. Append-only; it outlives a deleted entry (no foreign key to it).
/// </summary>
public sealed class TimeEntryApprovalChange
{
    public const int TextMaxLength = 2000;

    private static readonly System.Text.Json.JsonSerializerOptions Json = new(System.Text.Json.JsonSerializerDefaults.Web);

    private TimeEntryApprovalChange()
    {
        Action = ChangedBy = "";
        Kind = ReviewKind.Quality;
    }

    public ReviewKind Kind { get; private set; }

    /// <summary>The fields changed, as JSON <c>[{ field, before, after }]</c>; null when none.</summary>
    public string? Changes { get; private set; }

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

    /// <summary>The Pre-bill act's request key (its <c>Idempotency-Key</c>), on <see cref="ReviewKind.Prebill"/> rows; null on the others.</summary>
    public string? RequestKey { get; private set; }

    public const int RequestKeyMaxLength = 100;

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

    /// <summary>A billing action's row (ADR-0053 §9), with the fields it changed and the justification of a cut.</summary>
    public static TimeEntryApprovalChange OfBilling(
        Guid timeEntryId, string action, ApprovalStatus status, IReadOnlyList<FieldChange>? changes, string? text, string user, DateTimeOffset now, ReviewKind kind = ReviewKind.Billing)
    {
        var row = Of(timeEntryId, action, status, null, text, user, now);
        row.Kind = kind;
        row.Changes = changes is null or [] ? null : System.Text.Json.JsonSerializer.Serialize(changes, Json);
        return row;
    }

    /// <summary>A Pre-bill reviewer's change (kind <see cref="ReviewKind.Prebill"/>): the fields, the Pre-bill's number and the act's key.</summary>
    public static TimeEntryApprovalChange OfPrebill(
        Guid timeEntryId, string action, ApprovalStatus status, IReadOnlyList<FieldChange> changes, long prebillNumber, string requestKey, string? text, string user,
        DateTimeOffset now)
    {
        var row = OfBilling(timeEntryId, action, status, [.. changes, new FieldChange("prebill", null, prebillNumber)], text, user, now, ReviewKind.Prebill);
        row.RequestKey = requestKey.Length > RequestKeyMaxLength ? requestKey[..RequestKeyMaxLength] : requestKey;
        return row;
    }

    private static string? Clip(string? text) =>
        string.IsNullOrWhiteSpace(text) ? null : text.Length > TextMaxLength ? text[..TextMaxLength] : text;
}
