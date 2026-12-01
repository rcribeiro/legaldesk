namespace LegalDesk.Modules.TimeExpense.Contracts;

/// <summary>The kinds of billable work this module records, as Billing Coverage names them (ADR-0045 §2).</summary>
public static class WorkKinds
{
    /// <summary>Time Entries are billed as fees.</summary>
    public const string Fees = "Fees";

    public const string Expenses = "Expenses";
}

/// <summary>
/// Unbilled work by Matter and month, for the module that routes it to Billing Arrangements: the Coverage Check lists what no
/// arrangement covers, and coverage can't end where unbilled work would be left without one (ADR-0045 §2).
/// </summary>
public interface IUnbilledWork
{
    /// <summary>
    /// For these Matters (every Matter when null), each kind and month with billable, unbilled work and how many items it has.
    /// </summary>
    Task<IReadOnlyList<UnbilledMonth>> UnbilledMonthsAsync(IReadOnlyCollection<Guid>? matterIds, CancellationToken cancellationToken);
}

/// <summary>
/// Billable, unbilled items of one kind of one Matter in one month (its first day). <paramref name="LastChangedAt"/> is when the
/// newest of them was recorded or last changed: a Billing Issue dismissed before that moment has new work to show (spec
/// billing-arrangements §13a).
/// </summary>
public sealed record UnbilledMonth(Guid MatterId, string Kind, DateOnly Month, int Items, DateTimeOffset LastChangedAt = default);

/// <summary>
/// Billable work was recorded or changed (a Time Entry saved). The module that routes it answers with warnings for the User,
/// e.g. <c>not-covered</c> when no Billing Arrangement bills that Matter, kind and month. Recording is never refused for it.
/// </summary>
public interface IWorkRecordedHandler
{
    Task<IReadOnlyList<string>> OnWorkRecordedAsync(Guid matterId, string kind, DateOnly day, string user, CancellationToken cancellationToken);

    /// <summary>
    /// Billable work left a Matter, kind and day (deleted, moved to another Matter or day, or made non-billable): its "not
    /// covered" issue there may be settled now.
    /// </summary>
    Task OnWorkRemovedAsync(Guid matterId, string kind, DateOnly day, string user, CancellationToken cancellationToken);
}

/// <summary>
/// Time Entries as Billing values them (ADR-0041 §4): read through this contract, never by joining Time &amp; Expense's tables.
/// Pages are keyset by id (spec rates-and-valuation, Volumes and performance).
/// </summary>
public interface ITimeEntryFacts
{
    /// <summary>
    /// Up to <paramref name="size"/> entries after <paramref name="after"/> (by id), only those migrated from
    /// <paramref name="legacySource"/> when it is given.
    /// </summary>
    Task<IReadOnlyList<TimeEntryFact>> PageAsync(Guid? after, int size, string? legacySource, CancellationToken cancellationToken);

    /// <summary>
    /// Up to <paramref name="size"/> entries after <paramref name="after"/> (by id) matching <paramref name="filter"/>: these entries,
    /// or those of these Matters (at most 500), or billed as these Professionals; every entry when the filter names none.
    /// </summary>
    Task<IReadOnlyList<TimeEntryFact>> FilteredPageAsync(TimeEntryFilter filter, Guid? after, int size, CancellationToken cancellationToken);
}

/// <summary>Which entries a revaluation reads (ADR-0041 §4); <paramref name="UnbilledOnly"/> skips Billed and Written-off ones.</summary>
public sealed record TimeEntryFilter(
    IReadOnlyCollection<Guid>? EntryIds = null, IReadOnlyCollection<Guid>? MatterIds = null, IReadOnlyCollection<Guid>? ProfessionalIds = null,
    bool UnbilledOnly = true);

/// <summary>
/// What a valuation reads from a Time Entry: the billed-as Professional, Matter, day, Billable Time (<c>billable_minutes ??
/// duration_minutes</c>, ADR-0053 §8), the billable flag and the billing status (Unbilled, Billed, WrittenOff).
/// </summary>
public sealed record TimeEntryFact(
    Guid Id, Guid MatterId, Guid BilledAsProfessionalId, DateOnly WorkedOn, int BillableMinutes, bool Billable, string BillingStatus, string? LegacyId);

/// <summary>Whether a User sees a Time Entry, by the same rules as the Time Entries list (own, led Work Groups, view-all).</summary>
public interface ITimeEntryVisibility
{
    /// <summary>Null when the entry doesn't exist; otherwise whether the User sees it.</summary>
    Task<bool?> MaySeeAsync(Guid entryId, string login, IReadOnlyList<string> roles, IReadOnlySet<string> permissions, CancellationToken cancellationToken);
}

/// <summary>
/// The Billing Review state of billable, unbilled time (ADR-0053 §8): what a Pre-bill unit asks when the Tenant holds Pre-bills
/// until time is reviewed (<c>billing.holdPrebillsUntilTimeReviewed</c>).
/// </summary>
public interface ITimeBillingReview
{
    /// <summary>
    /// For these Matters, the billable, unbilled entries not on a Pre-bill in the period that are still Pending in Billing Review,
    /// counted per Matter (Matters with none are left out). One grouped query per 500 Matters.
    /// </summary>
    Task<IReadOnlyList<UnreviewedTime>> UnreviewedAsync(IReadOnlyCollection<Guid> matterIds, DateOnly from, DateOnly to, CancellationToken cancellationToken);
}

/// <summary>A Matter's billable entries still waiting for Billing Review in a period.</summary>
public sealed record UnreviewedTime(Guid MatterId, int Entries);
