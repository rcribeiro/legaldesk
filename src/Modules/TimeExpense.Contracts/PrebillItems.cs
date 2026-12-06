using System.Data.Common;

namespace LegalDesk.Modules.TimeExpense.Contracts;

/// <summary>
/// The Time Entries a Pre-bill bills, for Billing's Pre-bill Batch units (docs/specs/prebill-emission.md §3.7; ADR-0047 §7, ADR-0055
/// §3). Every call runs on the unit's own connection and transaction (<paramref name="transaction"/> of each method), so the Pre-bill,
/// its lines and the entries' link commit together or not at all. Time &amp; Expense keeps only the entry's "on a Pre-bill" flag;
/// which Pre-bill holds an entry is Billing's to answer.
/// </summary>
public interface IPrebillItems
{
    /// <summary>
    /// One page of the billable Time Entries in <paramref name="ranges"/> that can go on a Pre-bill: billable, Unbilled, not on a
    /// Pre-bill, not locked by the fixed-fee review. Ordered by Matter, day and id; <paramref name="after"/> is the last entry of the
    /// previous page (keyset, never OFFSET). At most <paramref name="pageSize"/> entries (1 to 5,000).
    /// </summary>
    /// <param name="deferred">The months before the ranges that the arrangement covers: their deferred entries whose deferral ended by
    /// <paramref name="deferredBy"/> are read too (prebill-review §3.6, as <see cref="StageAsync"/> stages them).</param>
    Task<IReadOnlyList<PrebillTimeItem>> PageTimeAsync(
        IReadOnlyList<MatterDays> ranges, PrebillTimeCursor? after, int pageSize, DbTransaction? transaction, CancellationToken cancellationToken,
        IReadOnlyList<MatterDays>? deferred = null, DateOnly deferredBy = default);

    /// <summary>
    /// Marks these entries as on a Pre-bill, 500 at a time: each must still be Unbilled, not on a Pre-bill and at the version read.
    /// Any difference throws <see cref="PrebillItemsChangedException"/> and leaves the transaction for the caller to roll back (the
    /// unit retries, ADR-0047 §5). An edit after the commit is refused with <c>entry-locked</c>.
    /// </summary>
    Task LinkAsync(IReadOnlyList<PrebillItemVersion> items, DbTransaction transaction, CancellationToken cancellationToken);

    /// <summary>
    /// What a Pre-bill page shows of its time lines (ADR-0055 §2: read from the entry, which is locked while on a Pre-bill): the
    /// Narrative and the Activity Type's name, for at most one page of lines
    /// (≤ 200 ids), read in IN lists of 500. Ids that are no Time Entry are left out.
    /// </summary>
    Task<IReadOnlyDictionary<Guid, PrebillTimeText>> TextsAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken);

    /// <summary>
    /// The review grid's Descrição filter (docs/specs/prebill-review-ux-v2.md §11, step 8b2b): which of these entries' Narratives meet
    /// <paramref name="test"/>, compared through the Narrative's search key (<c>narrative_search</c>, ignoring case and accents). One
    /// primary-key <c>IN</c> statement for at most <see cref="NarrativeTest.MaxIds"/> ids, its list OR-ed by 500 (Oracle's limit is 1,000);
    /// Billing walks a section in chunks of that size. Ids that are no Time Entry are left out.
    /// </summary>
    Task<IReadOnlySet<Guid>> NarrativeMatchesAsync(IReadOnlyCollection<Guid> ids, NarrativeTest test, CancellationToken cancellationToken);

    /// <summary>Releases these entries from a canceled Pre-bill: Unbilled and editable again.</summary>
    Task UnlinkAsync(IReadOnlyCollection<Guid> ids, DbTransaction transaction, CancellationToken cancellationToken);

    /// <summary>
    /// Fills the Item Stage (<c>Tenancy.Contracts.ItemStage</c>) with the entries a unit bills, set-based, in the caller's transaction
    /// (docs/specs/prebill-review.md §4 "Set-based emission"; ADR-0057 §7): the selectable entries of <paramref name="ranges"/> whose
    /// deferral, if any, ended by the range's end; then the deferred entries of <paramref name="deferred"/> (the months before the ranges
    /// that the arrangement covers) whose deferral ended by <paramref name="deferredBy"/> (§3.6: picked up whatever the batch's "from").
    /// One <c>INSERT … SELECT</c> per 100 Matters each; the stage's key refuses an entry twice. Returns how many entries were staged. The
    /// caller narrows the stage (periods, fixed-fee consumption) and links what is left with <see cref="LinkStagedAsync"/>.
    /// </summary>
    Task<int> StageAsync(IReadOnlyList<MatterDays> ranges, IReadOnlyList<MatterDays> deferred, DateOnly deferredBy, DbTransaction transaction, CancellationToken cancellationToken);

    /// <summary>
    /// Links every staged entry at the version it was staged with: one <c>UPDATE … WHERE id IN (SELECT … FROM item_stage …)</c>. Fewer
    /// than <paramref name="expected"/> throws <see cref="PrebillItemsChangedException"/> (an entry changed or was taken since; the unit
    /// retries, ADR-0047 §5).
    /// </summary>
    Task LinkStagedAsync(int expected, DbTransaction transaction, CancellationToken cancellationToken);

    /// <summary>
    /// Marks the Billing Review of these entries Reviewed because their Pre-bill section was concluded (docs/specs/prebill-review.md
    /// §3.1 "Conclusion"; LegalDesk 12 writes the reviewed flag back at conclusion): only those on a Pre-bill, still Pending and not
    /// Rejected; the others are left as they are. Each one gets a billing history row <c>mark-reviewed</c> whose change names
    /// <paramref name="source"/> (<c>prebill-conclude:&lt;number&gt;</c>). In the caller's transaction, 500 ids per statement, in id
    /// order (lock level 4 of §3.8.8). Returns how many were marked.
    /// </summary>
    Task<int> MarkReviewedAsync(IReadOnlyCollection<Guid> ids, string source, string user, DateTimeOffset now, DbTransaction transaction, CancellationToken cancellationToken);

    /// <summary>
    /// A Pre-bill reviewer's edit of these entries (docs/specs/prebill-review.md §3.1, §3.4; ADR-0057 §1-§2b), in Billing's transaction
    /// (lock level 4 of §3.8.8, after the caller locked their sections): the same rules and refusals as <i>Revisão por caso</i>, through the
    /// Pre-bill's lock exception: only entries on a Pre-bill, Unbilled, not Billing-Reviewed; the day and Activity Type also on Approved
    /// entries, never Cut-off checked. Each entry is answered on its own with its facts before and after; each changed entry gets a history
    /// row of kind <c>Prebill</c> with the Pre-bill's number and <see cref="PrebillEdit.RequestKey"/>. Who may (Section Reviewer or
    /// <c>prebills.review-edit</c>, the per-action Permission) is the caller's check; one's own time is checked here. ≤ 500 entries.
    /// </summary>
    Task<IReadOnlyList<PrebillEditResult>> ReviewEditAsync(PrebillEdit edit, DbTransaction transaction, CancellationToken cancellationToken);

    /// <summary>
    /// What Edit Total needs of these entries to tell which lines it may adjust (docs/specs/prebill-review.md §3.5 rule 1): the worker,
    /// the Billing Review status, the Worked and Billable Time, the version, and whether the Activity Type is protected from Edit Total
    /// or zeroes Billable Time. Read without a lock, in IN lists of 500; ≤ 500 ids. Ids that are no Time Entry are left out.
    /// </summary>
    Task<IReadOnlyDictionary<Guid, PrebillTotalEditFacts>> TotalEditFactsAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken);

    /// <summary>
    /// The billing state of these entries for the nightly integrity check (docs/specs/billing-integrity-check.md §2): its Billing Status
    /// and the Invoice it points to. Read by primary key without a lock, in IN lists of 500; ≤ 1,000 ids. Ids that are no Time
    /// Entry are left out.
    /// </summary>
    Task<IReadOnlyList<PrebillEntryBilling>> BillingStatesAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken);

    /// <summary>The Tenant's Billing Increment in minutes (ADR-0044, <c>timeExpense.billingIncrementMinutes</c>): the unit Edit Total rounds time to.</summary>
    Task<int> BillingIncrementAsync(CancellationToken cancellationToken);

    /// <summary>
    /// The Billable Time changes one act wrote on Pre-bill <paramref name="prebillNumber"/> (its history rows of kind <c>Prebill</c> with <paramref name="requestKey"/>, by the
    /// <c>(request_key)</c> index), for undo (docs/specs/prebill-review.md §3.8.7): each entry's stored Billable Time before and after
    /// (null: following the Worked Time) and whether a later history row changed the entry since (then the undo is refused).
    /// </summary>
    Task<IReadOnlyList<PrebillActEntry>> ActEntriesAsync(long prebillNumber, string requestKey, CancellationToken cancellationToken);

    /// <summary>
    /// One page of a Time Entry's history, newest first, for the review panel's line history (docs/specs/prebill-review-ux-v2.md §2.4,
    /// §11 "Detail panel"): every row of the entry's review history (quality, billing and Pre-bill), by keyset on (changed at, id)
    /// descending over the <c>(time_entry_id, changed_at)</c> index, never OFFSET; at most <see cref="PrebillEntryHistory.MaxPage"/> rows.
    /// The Activity Types the rows name come with their names, in one more query only when a row names one; the billed-as
    /// Professionals and the Users who made the changes, in one query for Professionals and one for their Persons' names.
    /// </summary>
    Task<PrebillEntryHistory> HistoryAsync(Guid entryId, PrebillHistoryCursor? after, int pageSize, CancellationToken cancellationToken);
}

/// <summary>The last history row of a page: when it was written and its id.</summary>
public sealed record PrebillHistoryCursor(DateTimeOffset At, Guid Id);

/// <summary>
/// One history row of an entry: its kind (<c>Quality</c>, <c>Billing</c>, <c>Prebill</c>), the action, the approval status it left, the
/// rejection reasons' names, the note or justification, who and when, and the fields changed as JSON <c>[{ field, before, after }]</c>.
/// </summary>
public sealed record PrebillEntryHistoryRow(
    Guid Id, string Kind, string Action, string Status, string? Reasons, string? Text, string ChangedBy, DateTimeOffset ChangedAt, string? Changes);

/// <summary>
/// A page of an entry's history; <paramref name="More"/> when older rows follow; the names of the Activity Types and billed-as
/// Professionals (<c>"Initials · Name"</c>) its changes name; and the names of the Users who made them, by lower-case sign-in name, for
/// those who are Professionals (any other User shows by sign-in name).
/// </summary>
public sealed record PrebillEntryHistory(
    IReadOnlyList<PrebillEntryHistoryRow> Rows, bool More, IReadOnlyDictionary<Guid, string> ActivityTypeNames,
    IReadOnlyDictionary<Guid, string> ProfessionalNames, IReadOnlyDictionary<string, string> UserNames)
{
    public const int MaxPage = 50;
}

/// <summary>An entry as Edit Total classifies it (docs/specs/prebill-review.md §3.5 rule 1).</summary>
public sealed record PrebillTotalEditFacts(
    Guid EntryId, Guid ProfessionalId, string BillingReviewStatus, int WorkedMinutes, int BillableMinutes, int Version, bool ActivityProtected, bool ActivityZeroesTime);

/// <summary>One entry of a past act: its stored Billable Time before and after the act, and whether it changed again since.</summary>
public sealed record PrebillActEntry(Guid EntryId, int? MinutesBefore, int? MinutesAfter, bool ChangedSince);

/// <summary>The edits a Pre-bill reviewer makes on its entries (docs/specs/prebill-review.md §3.14 actions).</summary>
public static class PrebillEditActions
{
    public const string MarkReviewed = "mark-reviewed";
    public const string UndoReview = "undo-review";
    public const string SetBillableTime = "set-billable-time";
    public const string SetProductiveTime = "set-productive-time";
    public const string EditNarrative = "edit-narrative";
    public const string SetBilledAs = "set-billed-as";
    public const string SetDay = "set-day";
    public const string SetActivityType = "set-activity-type";
    public const string SetBillable = "set-billable";
    public const string RestoreOriginal = "restore-original";

    public static readonly IReadOnlyList<string> All =
        [MarkReviewed, UndoReview, SetBillableTime, SetProductiveTime, EditNarrative, SetBilledAs, SetDay, SetActivityType, SetBillable, RestoreOriginal];
}

/// <summary>
/// One act on entries of a Pre-bill: the action and its value (the same for every entry; null Minutes with <c>set-billable-time</c> or
/// <c>set-productive-time</c> follows the Worked Time again), who and when, the Pre-bill's number and the act's request key. The actor's
/// own entries may be billing-edited only on the Matters of <paramref name="OwnTimeMatters"/> (the sections they review, ADR-0053 §6), and
/// their billed-as never.
/// </summary>
public sealed record PrebillEdit(
    string Action, IReadOnlyList<PrebillEditItem> Items, long PrebillNumber, string RequestKey, string User, DateTimeOffset Now, Guid? OwnProfessionalId,
    IReadOnlySet<Guid> OwnTimeMatters, string? Justification = null, int? Minutes = null, bool? Billable = null, string? Narrative = null,
    Guid? ProfessionalId = null, DateOnly? Day = null, Guid? ActivityTypeId = null)
{
    /// <summary>
    /// For <c>restore-original</c>: the fields (<see cref="PrebillRestoreFields"/>) the User may put back, each by its own Permission;
    /// the others stay as they are and are named in <see cref="PrebillEditResult.Kept"/>. All of them when null.
    /// </summary>
    public IReadOnlySet<string>? RestoreFields { get; init; }

    /// <summary>
    /// For <c>restore-original</c>: only these fields are put back (the per-field ↺, docs/specs/prebill-review-ux-v2.md §2.4); the others
    /// are left as they are and are not <see cref="PrebillEditResult.Kept"/>. All of them when null.
    /// </summary>
    public IReadOnlySet<string>? OnlyFields { get; init; }

    /// <summary>
    /// The act the change comes from when it is not a plain edit (<c>edit-total</c>, <c>undo</c>): written into each history row's
    /// changes as <c>source</c> (docs/specs/prebill-review.md §5 example 1). The minutes are then taken as given: Edit Total already
    /// rounded them to the Billing Increment, and undo puts back values that were stored. An <see cref="UndoSource"/> act needs no
    /// justification for a cut below the Worked Time (<c>timeExpense.justifyBillableCuts</c>): it restores the time the entry had before
    /// the act it undoes, so it cuts nothing that wasn't already there (§3.8.7).
    /// </summary>
    public string? Source { get; init; }

    /// <summary>The <see cref="Source"/> of an undo (§3.8.7).</summary>
    public const string UndoSource = "undo";
}

/// <summary>The fields <c>restore-original</c> puts back (docs/specs/prebill-review.md §3.4 "Back to original").</summary>
public static class PrebillRestoreFields
{
    public const string BillableMinutes = "billableMinutes";
    public const string Billable = "billable";
    public const string BilledAs = "billedAsProfessionalId";
    public const string Day = "workedOn";
    public const string ActivityType = "activityTypeId";
    public const string Narrative = "narrative";
    public const string ProductiveMinutes = "productiveMinutes";
}

/// <summary>An entry of the act, with the version the User read (null: not checked) and, for <c>restore-original</c>, its originals.</summary>
public sealed record PrebillEditItem(Guid EntryId, int? Version = null, PrebillEntryOriginal? Original = null)
{
    /// <summary>
    /// For <c>set-billable-time</c>: this entry's own Billable Time instead of <see cref="PrebillEdit.Minutes"/> (Edit Total gives each
    /// line its share, and undo each its time before; null follows the Worked Time again). Used only when <see cref="SetsMinutes"/>.
    /// </summary>
    public int? Minutes { get; init; }

    /// <summary>Whether <see cref="Minutes"/> is this entry's own value.</summary>
    public bool SetsMinutes { get; init; }
}

/// <summary>
/// The entry's values when its line joined the Pre-bill (docs/specs/prebill-review.md §3.1 "Originals on the line"); the Narrative is
/// the one before the first change of this Pre-bill, found in the entry's history from <paramref name="JoinedAt"/> on.
/// </summary>
public sealed record PrebillEntryOriginal(int? BillableMinutes, bool Billable, Guid BilledAsProfessionalId, DateOnly Day, Guid ActivityTypeId, DateTimeOffset JoinedAt);

/// <summary>One entry's answer: done (<paramref name="Code"/> null, with its facts before and after) or refused with a code.</summary>
public sealed record PrebillEditResult(Guid EntryId, string? Code, string? Message, PrebillEntryFacts? Before, PrebillEntryFacts? After)
{
    /// <summary>For <c>restore-original</c>: the fields that differ from the original but stayed, for want of their Permission.</summary>
    public IReadOnlyList<string>? Kept { get; init; }

    /// <summary>
    /// For <c>restore-original</c>: every field the line keeps an original of is back to it, and so are the Narrative and the Productive
    /// Time if this Pre-bill changed them (nothing kept); the line is then no longer edited (docs/specs/prebill-review.md §3.1).
    /// </summary>
    public bool BackToOriginal { get; init; }

    public bool Ok => Code is null;
}

/// <summary>What a Pre-bill line shows and is valued from, read from its Time Entry.</summary>
public sealed record PrebillEntryFacts(
    Guid MatterId, Guid ProfessionalId, Guid BilledAsProfessionalId, DateOnly Day, Guid ActivityTypeId, int WorkedMinutes, int? BillableMinutesSet,
    int? ProductiveMinutesSet, bool Billable, string? Narrative, string ApprovalStatus, string BillingReviewStatus, int Version)
{
    public int BillableMinutes => BillableMinutesSet ?? WorkedMinutes;

    public int ProductiveMinutes => ProductiveMinutesSet ?? WorkedMinutes;

    /// <summary>The line's review state as generation wrote it: <c>approval/billingReview</c>.</summary>
    public string ReviewState => $"{ApprovalStatus}/{BillingReviewStatus}";
}

/// <summary>
/// A time line's entry on a Pre-bill page: its Narrative and Activity Type and, for the review grid (docs/specs/prebill-review.md
/// §3.15), its times, billable flag, review states, worker and version as they are now.
/// </summary>
public sealed record PrebillTimeText(string? Narrative, string? ActivityType, PrebillEntryFacts? Facts = null, bool ActivityZeroesTime = false);

/// <summary>
/// A test of a Time Entry's Narrative (<see cref="IPrebillItems.NarrativeMatchesAsync"/>): <c>contains</c>, <c>notContains</c>,
/// <c>empty</c> or <c>notEmpty</c>, the list grammar's long-text operators. <paramref name="Text"/> is the typed text for the first two;
/// it is compared through its search key (<c>ListText.SearchKey</c>). <c>notContains</c> also keeps an entry with no Narrative.
/// </summary>
public sealed record NarrativeTest(string Operator, string? Text)
{
    /// <summary>The most ids one call reads.</summary>
    public const int MaxIds = 1_000;

    public static readonly IReadOnlyList<string> Operators = ["contains", "notContains", "empty", "notEmpty"];
}

/// <summary>The days of one Matter a unit bills: from <paramref name="From"/> (null: everything pending) to <paramref name="To"/>.</summary>
public sealed record MatterDays(Guid MatterId, DateOnly? From, DateOnly To);

/// <summary>
/// A Time Entry as a Pre-bill unit reads it: its Billable Time (ADR-0053 §1), who it is billed as, its Time Approval and Billing Review
/// statuses (the hold setting reads the latter, ADR-0053 §8) and its version (compared when it is linked).
/// </summary>
public sealed record PrebillTimeItem(
    Guid Id, Guid MatterId, DateOnly WorkedOn, int BillableMinutes, Guid ProfessionalId, Guid BilledAsProfessionalId, string ApprovalStatus, int Version,
    string BillingReviewStatus = "", DateOnly? DeferredUntil = null, int? WorkedMinutes = null, Guid? ActivityTypeId = null, int? ProductiveMinutes = null)
{
    public PrebillTimeCursor Cursor => new(MatterId, WorkedOn, Id);
}

/// <summary>Where a page of <see cref="IPrebillItems.PageTimeAsync"/> ended.</summary>
public sealed record PrebillTimeCursor(Guid MatterId, DateOnly WorkedOn, Guid Id);

/// <summary>An item and the version the unit read.</summary>
public readonly record struct PrebillItemVersion(Guid Id, int Version);

/// <summary>An item changed or was taken by another Pre-bill after the unit read it: the unit rolls back and runs again.</summary>
public sealed class PrebillItemsChangedException(int expected, int linked)
    : Exception($"{expected - linked} of {expected} items changed since they were read.")
{
    public const string Code = "concurrent-change";

    public int Expected { get; } = expected;

    public int Linked { get; } = linked;
}

/// <summary>
/// A Time Entry's billing state as the integrity check reads it: its Billing Status (<see cref="PrebillEntryBilling.Unbilled"/>,
/// <see cref="PrebillEntryBilling.Billed"/> or <see cref="PrebillEntryBilling.WrittenOff"/>) and the Invoice that billed it.
/// </summary>
public sealed record PrebillEntryBilling(Guid Id, string Status, Guid? InvoiceRef)
{
    public const string Unbilled = "Unbilled";
    public const string Billed = "Billed";
    public const string WrittenOff = "WrittenOff";
}
