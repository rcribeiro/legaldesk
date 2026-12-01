using LegalDesk.Modules.TimeExpense.Contracts;
using LegalDesk.Platform.Tenancy.Contracts;
using LegalDesk.Platform.Tenancy.Contracts.Lists;

namespace LegalDesk.Modules.TimeExpense.Domain;

/// <summary>Where a Time Entry stands in billing (LegalDesk 12 <c>SITUACAO</c> P / F / W). Nothing in this slice changes it.</summary>
[System.Text.Json.Serialization.JsonConverter(typeof(System.Text.Json.Serialization.JsonStringEnumConverter<BillingStatus>))]
public enum BillingStatus
{
    Unbilled,
    Billed,
    WrittenOff,
}

/// <summary>
/// A record that a Professional worked a number of minutes on a Matter on one day (glossary: Time Entry; ADR-0034). The
/// Professional's Category for it is read from the Professional Period of its month, never stored here (ADR-0033). Valuing
/// it, reviewing it and billing it belong to later slices.
/// </summary>
public sealed class TimeEntry : IVersioned
{
    public const int NarrativeMaxLength = 4000;
    public const int NoteMaxLength = 2000;

    private TimeEntry()
    {
        CreatedBy = UpdatedBy = "";
    }

    public Guid Id { get; private set; }

    /// <summary>The Professional who did the work (LegalDesk 12 <c>ID_PROFISSIONAL_TRAB</c>).</summary>
    public Guid ProfessionalId { get; private set; }

    /// <summary>
    /// The Professional the time is billed under (LegalDesk 12 <c>ID_PROFISSIONAL_REV</c>, SISJURI v11 <c>cod_advg</c>). The
    /// worker unless the legacy system said otherwise or a User whose Active Profile grants
    /// <c>time-entries.change-billed-as</c> set another one (ADR-0036 §8).
    /// </summary>
    public Guid BilledAsProfessionalId { get; private set; }

    /// <summary>The Matter worked on (Legal's <c>matter</c>; cross-module foreign key, ADR-0031).</summary>
    public Guid MatterId { get; private set; }

    public Guid ActivityTypeId { get; private set; }

    /// <summary>The calendar day worked, without a time or time zone (ADR-0034).</summary>
    public DateOnly WorkedOn { get; private set; }

    /// <summary>
    /// Worked Time (glossary): the whole minutes the Professional recorded, a multiple of the billing increment for entries
    /// recorded here (ADR-0034). Column <c>duration_minutes</c>, API field <c>minutes</c>. No review changes it (ADR-0053 §1).
    /// </summary>
    public int WorkedMinutes { get; private set; }

    /// <summary>
    /// Billable Time as a reviewer set it (column <c>billable_minutes</c>), or null while it follows <see cref="WorkedMinutes"/>
    /// (ADR-0053 §1). Set only by a billing action or the Pre-load; it may exceed the Worked Time and is never re-rounded.
    /// </summary>
    public int? BillableMinutesSet { get; private set; }

    /// <summary>
    /// Billable Time (glossary): what billing, valuation, totals and exports read. In queries write
    /// <c>e.BillableMinutesSet ?? e.WorkedMinutes</c> (<see cref="TimeEntryRules.EffectiveBillableMinutes"/>), which translates to SQL.
    /// </summary>
    public int BillableMinutes => BillableMinutesSet ?? WorkedMinutes;

    /// <summary>
    /// What was done, as the Client will read it (LegalDesk 12 <c>DESCRICAO</c>). Required here; null only on a migrated entry
    /// that had none, which carries a Data Issue (Oracle stores an empty text as NULL, so empty is never kept).
    /// </summary>
    public string? Narrative { get; private set; }

    /// <summary>The narrative's search key (ListText.SearchKey): the list finds text in it ignoring case and accents.</summary>
    public string? NarrativeSearch { get; private set; }

    /// <summary>An internal note the Client never sees (LegalDesk 12 <c>OBSERVACAO</c>).</summary>
    public string? Note { get; private set; }

    public bool Billable { get; private set; }

    /// <summary>
    /// The e-billing codes, copied as text (ADR-0037 §4): the Code Set's key and the phase, task and activity codes, set when
    /// the Matter's effective E-billing Profile is enabled and empty otherwise. A later change to the set never changes them.
    /// </summary>
    public string? EbillingCodeSet { get; private set; }

    public string? EbillingPhase { get; private set; }

    public string? EbillingTask { get; private set; }

    public string? EbillingActivity { get; private set; }

    /// <summary>The codes as one value, or null when the entry has none.</summary>
    public EbillingCodes? Ebilling => EbillingCodeSet is null ? null : new(EbillingCodeSet, EbillingPhase, EbillingTask, EbillingActivity);

    public BillingStatus BillingStatus { get; private set; }

    /// <summary>Marked reviewed in the legacy billing review (<c>REVISAO_FATURAMENTO</c>): locked (LegalDesk 12 RN-157).</summary>
    public bool Reviewed { get; private set; }

    /// <summary>On a legacy pre-bill or fixed-fee review (<c>ID_PREFATURA</c>, <c>ID_REVISAO_FIXO</c>): locked (RN-159, RN-195).</summary>
    public bool OnPreBill { get; private set; }

    /// <summary>
    /// A billed, written-off, reviewed or pre-billed entry can't be changed or deleted here, nor change approval. The one seam
    /// Billing's states reach: when Pre-bills and write-offs are built, they set these fields and every rule follows.
    /// </summary>
    public bool Locked => BillingStatus != BillingStatus.Unbilled || Reviewed || OnPreBill;

    /// <summary>Time Approval (ADR-0042 §5): Pending, Approved (frozen) or Rejected (back to the worker).</summary>
    public ApprovalStatus ApprovalStatus { get; private set; }

    public string? ApprovedBy { get; private set; }
    public DateTimeOffset? ApprovedAt { get; private set; }

    /// <summary>Who rejected it (the User's sign-in; a migrated rejection: <c>ldesk:</c> and the reviewer's legacy Professional id).</summary>
    public string? RejectedBy { get; private set; }
    public DateTimeOffset? RejectedAt { get; private set; }

    /// <summary>The reviewer's note on rejecting (LegalDesk 12 <c>MOTIVO_REPROVACAO</c>).</summary>
    public string? RejectionNote { get; private set; }

    /// <summary>When the worker saved the Rejected entry, which made it Pending again (LegalDesk 12 <c>DATA_REENVIO_REVISAO</c>).</summary>
    public DateTimeOffset? ResubmittedAt { get; private set; }

    /// <summary>The worker's response on resubmitting.</summary>
    public string? ApprovalResponse
    {
        get => _approvalResponse;
        private set
        {
            _approvalResponse = value;
            HasApprovalResponse = !string.IsNullOrWhiteSpace(value); // a blank response is no response
        }
    }

    private string? _approvalResponse;

    /// <summary>
    /// Whether the worker answered on resubmitting (<see cref="ApprovalResponse"/> set; only a Pending entry has one): the review
    /// list's "Com resposta" filter reads it through its own index, never the response text.
    /// </summary>
    public bool HasApprovalResponse { get; private set; }

    /// <summary>Approved entries are frozen for everyone except a reviewer's undo (ADR-0042 §5).</summary>
    public bool Approved => ApprovalStatus == ApprovalStatus.Approved;

    /// <summary>Where a migrated row came from (ADR-0016), e.g. <c>ldesk.fat_timesheet</c>; null for rows created here.</summary>
    public string? LegacySource { get; private set; }

    /// <summary>The legacy primary key; with <see cref="LegacySource"/> it makes the Pre-load re-runnable.</summary>
    public string? LegacyId { get; private set; }

    public string CreatedBy { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public string UpdatedBy { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }

    /// <summary>Open Data Issues of this record (ADR-0028), kept up to date by the Data Issues module, for list filters.</summary>
    public int OpenDataIssues { get; private set; }

    /// <summary>Optimistic concurrency (ADR-0026): checked on update, incremented on every save.</summary>
    public int Version { get; private set; }

    void IVersioned.IncrementVersion() => Version++;

    public static TimeEntry Create(TimeEntryData data, string user, DateTimeOffset now)
    {
        var entry = new TimeEntry
        {
            Id = Guid.CreateVersion7(now),
            BillingStatus = BillingStatus.Unbilled,
            ApprovalStatus = ApprovalStatus.Pending,
            BilledAsProfessionalId = data.BilledAsProfessionalId ?? data.ProfessionalId,
            CreatedBy = user,
            CreatedAt = now,
        };
        entry.Apply(data, user, now);
        return entry;
    }

    /// <summary>
    /// Applies validated data. A billed-as Professional in the data replaces the current one; otherwise, when the worker
    /// changes, the billed-as Professional follows if it was the worker (the legacy timesheet screen always sets it to the
    /// worker; only pre-bill review sets another one).
    /// </summary>
    public void Update(TimeEntryData data, string user, DateTimeOffset now)
    {
        if (Locked)
        {
            throw new DomainException("entry-locked", "This time entry is billed, written off, reviewed or on a pre-bill, and can't be changed.");
        }

        if (Approved)
        {
            throw new DomainException("entry-approved", "This time entry is approved and can't be changed. Ask its reviewer to undo the approval.");
        }

        if (data.MatterId != MatterId)
        {
            // A Billable Time set by a reviewer was a decision about the old Matter's bill: on another Matter it follows the
            // Worked Time again (owner, 2026-12-01; docs/specs/time-review-by-matter.md §3.2 rule 4). A new day keeps it.
            BillableMinutesSet = null;
        }

        if (data.BilledAsProfessionalId is { } billedAs)
        {
            BilledAsProfessionalId = billedAs;
        }
        else if (BilledAsProfessionalId == ProfessionalId)
        {
            BilledAsProfessionalId = data.ProfessionalId;
        }

        Apply(data, user, now);
    }

    /// <summary>
    /// Changes only who the time is billed as and whether it is billable (a reviewer's or the billing team's correction, ADR-0036
    /// §8 and its 2026-11-30 amendment).
    /// </summary>
    public void Review(Guid billedAsProfessionalId, bool billable, string user, DateTimeOffset now)
    {
        if (Locked)
        {
            throw new DomainException("entry-locked", "This time entry is billed, written off, reviewed or on a pre-bill, and can't be changed.");
        }

        if (Approved)
        {
            throw new DomainException("entry-approved", "This time entry is approved and can't be changed. Ask its reviewer to undo the approval.");
        }

        BilledAsProfessionalId = billedAsProfessionalId;
        Billable = billable;
        UpdatedBy = user;
        UpdatedAt = now;
    }

    /// <summary>
    /// Sets the Billable Time to a typed time, rounded up to the Billing Increment (<see cref="Durations.BillableMinutes"/>), or
    /// back to following the Worked Time with null (ADR-0053 §1; docs/specs/time-review-by-matter.md §3.2). 0 bills nothing and
    /// more than the Worked Time is allowed; more than 24 hours is <c>out-of-range</c>. Sending the Worked Time sets it
    /// explicitly: it stops following. Who may do it is the caller's check (billing actions, plan step 5).
    /// </summary>
    public void SetBillableMinutes(int? minutes, int incrementMinutes, string user, DateTimeOffset now)
    {
        if (Locked)
        {
            throw new DomainException("entry-locked", "This time entry is billed, written off, reviewed or on a pre-bill, and can't be changed.");
        }

        int? value = null;
        if (minutes is { } typed)
        {
            value = Durations.BillableMinutes(typed, incrementMinutes)
                ?? throw new DomainException("out-of-range", $"Billable time is from 0 to {Durations.MinutesPerDay} minutes.");
        }

        BillableMinutesSet = value;

        UpdatedBy = user;
        UpdatedAt = now;
    }

    /// <summary>Approves a Pending entry (ADR-0042 §5); the caller has checked who may and that it isn't locked.</summary>
    public void Approve(string user, DateTimeOffset now)
    {
        Require(ApprovalStatus.Pending);
        ApprovalStatus = ApprovalStatus.Approved;
        ApprovedBy = user;
        ApprovedAt = now;
        ClearRejection();
    }

    /// <summary>Rejects a Pending entry with a note (its reasons are rows of their own); the worker gets the Grace Window.</summary>
    public void Reject(string? note, string user, DateTimeOffset now)
    {
        Require(ApprovalStatus.Pending);
        ApprovalStatus = ApprovalStatus.Rejected;
        ApprovedBy = null;
        ApprovedAt = null;
        RejectedBy = user;
        RejectedAt = now;
        RejectionNote = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
        ResubmittedAt = null;
        ApprovalResponse = null;
    }

    /// <summary>Back to Pending from Approved or Rejected (a reviewer's undo).</summary>
    public void Undo()
    {
        if (ApprovalStatus == ApprovalStatus.Pending)
        {
            throw new DomainException("invalid-approval-status", "This time entry is already pending.");
        }

        ApprovalStatus = ApprovalStatus.Pending;
        ApprovedBy = null;
        ApprovedAt = null;
        ClearRejection();
    }

    /// <summary>A saved Rejected entry goes back to its reviewer: Pending, with when and the worker's response.</summary>
    public void Resubmit(string? response, DateTimeOffset now)
    {
        Require(ApprovalStatus.Rejected);
        ApprovalStatus = ApprovalStatus.Pending;
        ResubmittedAt = now;
        ApprovalResponse = string.IsNullOrWhiteSpace(response) ? null : response.Trim();
    }

    private void Require(ApprovalStatus status)
    {
        if (ApprovalStatus != status)
        {
            throw new DomainException("invalid-approval-status", $"This time entry is {ApprovalStatus.ToString().ToLowerInvariant()}.");
        }
    }

    private void ClearRejection()
    {
        RejectedBy = null;
        RejectedAt = null;
        RejectionNote = null;
        ResubmittedAt = null;
        ApprovalResponse = null;
    }

    /// <summary>Pre-load only: the approval state as the legacy system has it (ADR-0017).</summary>
    internal void ApplyLegacyApproval(ApprovalStatus status, string? rejectedBy, DateTimeOffset? rejectedAt, string? note, DateTimeOffset? resubmittedAt, string? response)
    {
        ApprovalStatus = status;
        ApprovedBy = null;
        ApprovedAt = null;
        RejectedBy = rejectedBy;
        RejectedAt = rejectedAt;
        RejectionNote = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
        ResubmittedAt = resubmittedAt;
        ApprovalResponse = string.IsNullOrWhiteSpace(response) ? null : response.Trim();
    }

    /// <summary>Pre-load only: every field as the legacy system has it, including the billing state (ADR-0017).</summary>
    internal static TimeEntry FromLegacy(string source, string legacyId, DateTimeOffset now)
    {
        var entry = new TimeEntry { Id = Guid.CreateVersion7(now), CreatedBy = "migration", CreatedAt = now };
        entry.LegacySource = source;
        entry.LegacyId = legacyId;
        return entry;
    }

    /// <summary>
    /// Pre-load only: who recorded the entry in LegalDesk 12 (<c>USUARIO_INCLUSAO</c>, its sign-in name), so that a User with
    /// <c>time-entries.record-for-others</c> keeps seeing what they recorded (ADR-0036 §11); "migration" when unknown.
    /// </summary>
    internal void SetLegacyRecorder(string? login) =>
        CreatedBy = Professional.NormalizeLogin(login) is { } normalized && normalized.Length <= 200 ? normalized : "migration";

    /// <summary>Pre-load only: the legacy values, unvalidated and unrounded (ADR-0017).</summary>
    internal void ApplyLegacy(
        TimeEntryData data, Guid billedAsProfessionalId, BillingStatus status, bool reviewed, bool onPreBill, DateTimeOffset now, int? billableMinutes = null)
    {
        Apply(data, "migration", now);
        BillableMinutesSet = billableMinutes; // as repaired by the Pre-load, never re-rounded (spec §6)
        BilledAsProfessionalId = billedAsProfessionalId;
        BillingStatus = status;
        Reviewed = reviewed;
        OnPreBill = onPreBill;
    }

    private void Apply(TimeEntryData data, string user, DateTimeOffset now)
    {
        ProfessionalId = data.ProfessionalId;
        MatterId = data.MatterId;
        ActivityTypeId = data.ActivityTypeId;
        WorkedOn = data.WorkedOn;
        WorkedMinutes = data.Minutes; // a set Billable Time doesn't move with it (docs/specs/time-review-by-matter.md §3.2 rule 4)
        Narrative = string.IsNullOrWhiteSpace(data.Narrative) ? null : data.Narrative.Trim();
        NarrativeSearch = ListText.SearchKey(Narrative);
        Note = string.IsNullOrWhiteSpace(data.Note) ? null : data.Note.Trim();
        Billable = data.Billable;
        EbillingCodeSet = data.Ebilling?.CodeSet;
        EbillingPhase = data.Ebilling?.Phase;
        EbillingTask = data.Ebilling?.Task;
        EbillingActivity = data.Ebilling?.Activity;
        UpdatedBy = user;
        UpdatedAt = now;
    }
}

/// <summary>
/// A Time Entry's fields as the User sends them; <see cref="Minutes"/> is already rounded (<see cref="TimeEntryRules"/>).
/// <see cref="BilledAsProfessionalId"/> is null unless a permitted User changes who the time is billed as. <see cref="Ebilling"/>
/// holds the validated codes, or null when the Matter is not e-billed (ADR-0037 §5).
/// </summary>
public sealed record TimeEntryData(
    Guid ProfessionalId, Guid MatterId, Guid ActivityTypeId, DateOnly WorkedOn, int Minutes, string Narrative, string? Note, bool Billable,
    Guid? BilledAsProfessionalId = null, EbillingCodes? Ebilling = null);

/// <summary>Durations (ADR-0034, ADR-0044). The arithmetic itself is <see cref="Durations"/>, shared with other modules and the browser.</summary>
public static class TimeEntryRules
{
    /// <summary>A day has 24 hours: no Professional records more on one calendar day (LegalDesk 12 RN-187).</summary>
    public const int MinutesPerDay = Durations.MinutesPerDay;

    /// <summary>
    /// Whether a new Time Entry is billable when the User may not choose (no <c>time-entries.set-billable</c>) or doesn't send it:
    /// yes, as LegalDesk 12, whose entry screen never sets the flag (<c>Timesheet.cs:128-134</c> default 'S', DDL
    /// <c>FAT_TIMESHEET.COBRAVEL DEFAULT 'S'</c>). Billing decides later whether the time is charged, from the Activity Type and
    /// the Matter (<c>fat_fn_tempocob_flag</c>), not by changing this flag. DEFAULT_BILLABLE in the browser.
    /// </summary>
    public const bool DefaultBillable = true;

    /// <summary>
    /// Rounds up to the Tenant's Billing Increment (Tenant Setting <c>timeExpense.billingIncrementMinutes</c>,
    /// LegalDesk 12 <c>UT_QUANT_MINUTOS</c>, default 10; RN-200): 61 minutes become 70 with 10, 66 with 6.
    /// </summary>
    public static int RoundUp(int minutes, int incrementMinutes) => Durations.RoundUp(minutes, incrementMinutes);

    /// <summary>
    /// The effective Billable Time as a query expression (<see cref="TimeEntry.BillableMinutes"/>): <c>COALESCE(billable_minutes,
    /// duration_minutes)</c> in SQL, the one rule every list, total, export and Dataset reads.
    /// </summary>
    public static readonly System.Linq.Expressions.Expression<Func<TimeEntry, int>> EffectiveBillableMinutes = e => e.BillableMinutesSet ?? e.WorkedMinutes;
}
