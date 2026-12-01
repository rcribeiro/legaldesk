using LegalDesk.Platform.Tenancy.Contracts;

namespace LegalDesk.Modules.TimeExpense.Domain;

/// <summary>The state of a Shared Entry offer (LegalDesk 12 <c>FAT_TIMESHEETVINCULADO.SITUACAO</c> P/A/R; Withdrawn is new: LegalDesk 12 deleted the row).</summary>
[System.Text.Json.Serialization.JsonConverter(typeof(System.Text.Json.Serialization.JsonStringEnumConverter<SharedEntryStatus>))]
public enum SharedEntryStatus
{
    Pending,
    Accepted,
    Rejected,

    /// <summary>The source entry was deleted, or the colleague removed from it, before an answer; or the colleague's entry was deleted.</summary>
    Withdrawn,
}

/// <summary>
/// A Shared Entry (glossary; docs/specs/timesheet-productivity.md §3.10; LegalDesk 12 <c>FAT_TIMESHEETVINCULADO</c>): a Time Entry
/// offered to a colleague who did the same work. Nothing counts as the colleague's time until they accept: accepting creates
/// their own entry (<see cref="ColleagueEntryId"/>). While that entry is unchanged and Pending approval, the source's time and
/// narrative follow into it, per flag (LegalDesk 12 <c>SINCRONIZA_TEMPO</c>, <c>SINCRONIZA_DESCRICAO</c>; TSVinculadosSync.cs:118-181).
/// </summary>
public sealed class SharedEntry : IVersioned
{
    public const int MaxPerEntry = 20;
    public const int NoteMaxLength = 2000;

    private SharedEntry()
    {
        OfferedBy = "";
    }

    public Guid Id { get; private set; }

    public Guid SourceEntryId { get; private set; }

    public Guid ColleagueProfessionalId { get; private set; }

    public SharedEntryStatus Status { get; private set; }

    public bool SyncTime { get; private set; }

    public bool SyncNarrative { get; private set; }

    public Guid? ColleagueEntryId { get; private set; }

    /// <summary>The colleague entry's version as this offer last wrote it: another version means the colleague changed it.</summary>
    public int? ColleagueEntryVersion { get; private set; }

    public string OfferedBy { get; private set; }

    public DateTimeOffset OfferedAt { get; private set; }

    public string? AnsweredBy { get; private set; }

    public DateTimeOffset? AnsweredAt { get; private set; }

    public string? RejectionNote { get; private set; }

    public string? LegacySource { get; private set; }

    public string? LegacyId { get; private set; }

    public int Version { get; private set; }

    void IVersioned.IncrementVersion() => Version++;

    public bool Syncs => SyncTime || SyncNarrative;

    public static SharedEntry Offer(Guid sourceEntryId, Guid colleagueProfessionalId, bool syncTime, bool syncNarrative, string user, DateTimeOffset now) =>
        new()
        {
            Id = Guid.CreateVersion7(now),
            SourceEntryId = sourceEntryId,
            ColleagueProfessionalId = colleagueProfessionalId,
            Status = SharedEntryStatus.Pending,
            SyncTime = syncTime,
            SyncNarrative = syncNarrative,
            OfferedBy = user,
            OfferedAt = now,
        };

    /// <summary>Accepted: the colleague's own entry. Edited before accepting, it never follows the source (TimesheetViewsController.cs:205-210).</summary>
    public void Accept(Guid colleagueEntryId, int colleagueEntryVersion, bool edited, string user, DateTimeOffset now)
    {
        Status = SharedEntryStatus.Accepted;
        ColleagueEntryId = colleagueEntryId;
        ColleagueEntryVersion = colleagueEntryVersion;
        if (edited)
        {
            StopSync();
        }

        AnsweredBy = user;
        AnsweredAt = now;
    }

    public void Reject(string? note, string user, DateTimeOffset now)
    {
        Status = SharedEntryStatus.Rejected;
        RejectionNote = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
        AnsweredBy = user;
        AnsweredAt = now;
    }

    public void Withdraw(DateTimeOffset now)
    {
        Status = SharedEntryStatus.Withdrawn;
        AnsweredAt ??= now;
    }

    /// <summary>The colleague's entry was changed by its owner, approved or rejected, or moved: it follows the source no more.</summary>
    public void StopSync()
    {
        SyncTime = false;
        SyncNarrative = false;
    }

    public void Synced(int colleagueEntryVersion) => ColleagueEntryVersion = colleagueEntryVersion;

    internal void Migrate(
        SharedEntryStatus status, Guid? colleagueEntryId, int? colleagueEntryVersion, bool syncTime, bool syncNarrative, string source, string id,
        string? answeredBy, DateTimeOffset? answeredAt)
    {
        Status = status;
        AnsweredBy = status == SharedEntryStatus.Pending ? null : answeredBy;
        AnsweredAt = status == SharedEntryStatus.Pending ? null : answeredAt;
        ColleagueEntryId = colleagueEntryId;
        ColleagueEntryVersion = colleagueEntryVersion;
        SyncTime = syncTime;
        SyncNarrative = syncNarrative;
        LegacySource = source;
        LegacyId = id;
    }
}
