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
    Task<IReadOnlyList<PrebillTimeItem>> PageTimeAsync(
        IReadOnlyList<MatterDays> ranges, PrebillTimeCursor? after, int pageSize, DbTransaction? transaction, CancellationToken cancellationToken);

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

    /// <summary>Releases these entries from a canceled Pre-bill: Unbilled and editable again.</summary>
    Task UnlinkAsync(IReadOnlyCollection<Guid> ids, DbTransaction transaction, CancellationToken cancellationToken);

    /// <summary>
    /// Marks the Billing Review of these entries Reviewed because their Pre-bill section was concluded (docs/specs/prebill-review.md
    /// §3.1 "Conclusion"; LegalDesk 12 writes the reviewed flag back at conclusion): only those on a Pre-bill, still Pending and not
    /// Rejected; the others are left as they are. Each one gets a billing history row <c>mark-reviewed</c> whose change names
    /// <paramref name="source"/> (<c>prebill-conclude:&lt;number&gt;</c>). In the caller's transaction, 500 ids per statement, in id
    /// order (lock level 4 of §3.8.8). Returns how many were marked.
    /// </summary>
    Task<int> MarkReviewedAsync(IReadOnlyCollection<Guid> ids, string source, string user, DateTimeOffset now, DbTransaction transaction, CancellationToken cancellationToken);
}

/// <summary>A time line's text on a Pre-bill page: its entry's Narrative and Activity Type.</summary>
public sealed record PrebillTimeText(string? Narrative, string? ActivityType);

/// <summary>The days of one Matter a unit bills: from <paramref name="From"/> (null: everything pending) to <paramref name="To"/>.</summary>
public sealed record MatterDays(Guid MatterId, DateOnly? From, DateOnly To);

/// <summary>
/// A Time Entry as a Pre-bill unit reads it: its Billable Time (ADR-0053 §1), who it is billed as, its Time Approval and Billing Review
/// statuses (the hold setting reads the latter, ADR-0053 §8) and its version (compared when it is linked).
/// </summary>
public sealed record PrebillTimeItem(
    Guid Id, Guid MatterId, DateOnly WorkedOn, int BillableMinutes, Guid ProfessionalId, Guid BilledAsProfessionalId, string ApprovalStatus, int Version,
    string BillingReviewStatus = "")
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
