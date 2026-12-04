using LegalDesk.Modules.Billing.Contracts;

namespace LegalDesk.Modules.Billing.Domain;

/// <summary>Where a Billing Issue stands (spec §13).</summary>
[System.Text.Json.Serialization.JsonConverter(typeof(System.Text.Json.Serialization.JsonStringEnumConverter<BillingIssueState>))]
public enum BillingIssueState
{
    Open,
    Resolved,
    Dismissed,
}

/// <summary>
/// A condition that keeps billable work from being billed correctly (glossary: Billing Issue; ADR-0045 §11, spec §13, §13a). The
/// Coverage Check raises <see cref="NotCovered"/>: a Matter has unbilled work of a kind in a month that no Billing Arrangement
/// covers (ADR-0045 §2). One per Matter, kind and month; it closes by itself when the work is covered or billed. Pre-bill emission
/// adds the per-arrangement codes of spec §13 later (<see cref="Codes"/> lists them all, so the list and its filters know them).
/// </summary>
public sealed class BillingIssue
{
    public const string NotCovered = "not-covered";

    /// <summary>A Matter had no Billing Arrangement at all (its creation failed part-way); the Coverage Check made its own one.</summary>
    public const string ArrangementRepaired = "arrangement-repaired";

    /// <summary>
    /// A child Matter's kind isn't on its parent's arrangement from the current month (rule 16) and the nightly Coverage Check couldn't
    /// move it (e.g. the month is on a Pre-bill): the billing team moves it. Resolved by the check once the child rides the parent.
    /// </summary>
    public const string ChildNotOnParent = "child-not-on-parent";

    /// <summary>Every code of spec §13, in the order the screen lists them. Only the first two are raised before Pre-bill emission.</summary>
    public static readonly IReadOnlyList<string> Codes =
    [
        NotCovered, ArrangementRepaired, ChildNotOnParent, "missing-rate", "missing-professional-period", "missing-rate-table", "rate-table-currency",
        "missing-exchange-rate", "discounts-exceed-amount", "arrangement-not-ready", "no-billing-office", "fixed-fee-incomplete", "missing-correction-index",
        "valuation-pending",
        NotReconciled, "time-not-reviewed", "instalment-not-approved", "billing-method-not-available", "minimum-many-periods", "deferred-outside-period",
        PrebillMath.CapExhausted, "cap-consumption-unknown", "cap-ledger-mismatch", "currency-not-iso", "payor-split-mismatch",
    ];

    /// <summary>
    /// The unit's last check before writing a Pre-bill found its amounts don't add up (lines against sections, discounts and Payor
    /// amounts against sections): nothing is written; a defect to report, never a wrong Pre-bill (docs/specs/prebill-emission.md §3.4).
    /// </summary>
    public const string NotReconciled = "prebill-not-reconciled";

    public const int ReasonMaxLength = 500;
    public const int DetailMaxLength = 2000;

    /// <summary>The codes a Pre-bill Batch unit raises for an arrangement (not the Coverage Check's).</summary>
    public static bool IsEmissionCode(string code) => code is not (NotCovered or ArrangementRepaired);

    private BillingIssue()
    {
        Code = OpenedBy = "";
    }

    public Guid Id { get; private set; }
    public string Code { get; private set; }
    public Guid MatterId { get; private set; }

    /// <summary>The Matter's Client, copied when raised and refreshed by every check, so the list filters without asking Legal.</summary>
    public Guid? ClientId { get; private set; }

    /// <summary>The arrangement the issue is about: the repaired one; for emission codes, the one whose Pre-bill was not generated.</summary>
    public Guid? ArrangementId { get; private set; }

    /// <summary>The Pre-bill Batch that raised or last met it (ADR-0047); empty for issues the Coverage Check raised.</summary>
    public Guid? BatchId { get; private set; }

    public ItemKind ItemKind { get; private set; }
    public DateOnly Month { get; private set; }

    /// <summary>How many unbilled items the last check found.</summary>
    public int Items { get; private set; }

    /// <summary>When the newest of those items was recorded or last changed (the last check's view).</summary>
    public DateTimeOffset? ItemsChangedAt { get; private set; }

    /// <summary>
    /// A dismissal covers the items as they were then: this is <see cref="ItemsChangedAt"/> when the User dismissed it. Any item
    /// recorded or changed after it reopens the issue (spec §13a: never lose billing).
    /// </summary>
    public DateTimeOffset? DismissedThrough { get; private set; }

    public BillingIssueState State { get; private set; }
    public string OpenedBy { get; private set; }
    public DateTimeOffset OpenedAt { get; private set; }

    /// <summary>The day it was raised, in the Tenant's time zone (the "raised on" filter).</summary>
    public DateOnly OpenedOn { get; private set; }

    public DateTimeOffset CheckedAt { get; private set; }

    /// <summary>When and by whom it was resolved or dismissed.</summary>
    public DateTimeOffset? ClosedAt { get; private set; }

    public string? ClosedBy { get; private set; }

    /// <summary>Why a User dismissed it (required to dismiss).</summary>
    public string? DismissReason { get; private set; }

    /// <summary>The cause's parameters for its message (JSON: names, codes and counts the unit found; spec §13 "cause").</summary>
    public string? Detail { get; private set; }

    /// <summary>How many batch units met this cause (spec §13: a later run that meets an open Issue counts an attempt).</summary>
    public int Attempts { get; private set; }

    /// <summary>A Pre-bill Batch unit met a cause that keeps <paramref name="arrangementId"/>'s Pre-bill from being generated (ADR-0047 §3).</summary>
    public static BillingIssue RaiseForEmission(
        string code, Guid arrangementId, Guid clientId, Guid matterId, ItemKind kind, DateOnly month, Guid batchId, int items, string? detail,
        string user, DateTimeOffset now, DateOnly today) => new()
        {
            Id = Guid.CreateVersion7(now),
            Code = code,
            MatterId = matterId,
            ClientId = clientId,
            ArrangementId = arrangementId,
            BatchId = batchId,
            ItemKind = kind,
            Month = Months.Start(month),
            Items = items,
            Detail = Clip(detail),
            Attempts = 1,
            State = BillingIssueState.Open,
            OpenedBy = user,
            OpenedAt = now,
            OpenedOn = today,
            CheckedAt = now,
        };

    /// <summary>
    /// A check about a whole arrangement found a cause (the nightly Cap Ledger check, billing-methods-m3.md §4): shown on one of its Matters.
    /// </summary>
    public static BillingIssue RaiseForArrangement(
        string code, Guid arrangementId, Guid clientId, Guid matterId, DateOnly month, string? detail, string user, DateTimeOffset now, DateOnly today) => new()
        {
            Id = Guid.CreateVersion7(now),
            Code = code,
            MatterId = matterId,
            ClientId = clientId,
            ArrangementId = arrangementId,
            ItemKind = ItemKind.Fees,
            Month = Months.Start(month),
            Detail = Clip(detail),
            Attempts = 1,
            State = BillingIssueState.Open,
            OpenedBy = user,
            OpenedAt = now,
            OpenedOn = today,
            CheckedAt = now,
        };

    /// <summary>
    /// A check about a whole arrangement found its cause again after the issue was closed this month: a resolved issue reopens; one a User
    /// dismissed stays dismissed. Its detail as found now either way. True when reopened.
    /// </summary>
    internal bool ReopenedByCheck(Guid arrangementId, string? detail, DateTimeOffset now)
    {
        ArrangementId = arrangementId;
        Rechecked(detail, now);
        if (State != BillingIssueState.Resolved)
        {
            return false;
        }

        Reopen();
        return true;
    }

    /// <summary>The same check found the cause again: its detail as found now, one more attempt.</summary>
    internal void Rechecked(string? detail, DateTimeOffset now)
    {
        Detail = Clip(detail);
        Attempts++;
        CheckedAt = now;
    }

    /// <summary>
    /// A later unit met the same cause: one more attempt, the batch and cause as found now. A resolved or dismissed issue reopens
    /// (spec §13 lifecycle). True when reopened.
    /// </summary>
    internal bool MetAgain(Guid arrangementId, Guid batchId, int items, string? detail, DateTimeOffset now)
    {
        ArrangementId = arrangementId;
        BatchId = batchId;
        Items = items;
        Detail = Clip(detail);
        Attempts++;
        CheckedAt = now;
        if (State == BillingIssueState.Open)
        {
            return false;
        }

        Reopen();
        return true;
    }

    private static string? Clip(string? detail) => detail is { Length: > DetailMaxLength } ? detail[..DetailMaxLength] : detail;

    public static BillingIssue OpenNotCovered(
        Guid matterId, Guid? clientId, ItemKind kind, DateOnly month, int items, DateTimeOffset? itemsChangedAt, string user, DateTimeOffset now, DateOnly today) => new()
        {
            Id = Guid.CreateVersion7(now),
            Code = NotCovered,
            MatterId = matterId,
            ClientId = clientId,
            ItemKind = kind,
            Month = Months.Start(month),
            Items = items,
            ItemsChangedAt = itemsChangedAt,
            State = BillingIssueState.Open,
            OpenedBy = user,
            OpenedAt = now,
            OpenedOn = today,
            CheckedAt = now,
        };

    /// <summary>An issue of any code on a Matter's month (e.g. <c>valuation-pending</c>, raised before a Pre-bill).</summary>
    public static BillingIssue Open(string code, Guid matterId, Guid? clientId, ItemKind kind, DateOnly month, string user, DateTimeOffset now, DateOnly today) => new()
    {
        Id = Guid.CreateVersion7(now),
        Code = code,
        MatterId = matterId,
        ClientId = clientId,
        ItemKind = kind,
        Month = Months.Start(month),
        State = BillingIssueState.Open,
        OpenedBy = user,
        OpenedAt = now,
        OpenedOn = today,
        CheckedAt = now,
    };

    public static BillingIssue Repaired(Guid matterId, Guid clientId, Guid arrangementId, DateOnly openedOn, string user, DateTimeOffset now, DateOnly today) => new()
    {
        Id = Guid.CreateVersion7(now),
        Code = ArrangementRepaired,
        MatterId = matterId,
        ClientId = clientId,
        ArrangementId = arrangementId,
        ItemKind = ItemKind.Fees,
        Month = Months.Start(openedOn),
        State = BillingIssueState.Open,
        OpenedBy = user,
        OpenedAt = now,
        OpenedOn = today,
        CheckedAt = now,
    };

    /// <summary>
    /// Still uncovered: counted again, and reopened if it had been resolved. A dismissed one reopens when any of its items was
    /// recorded or changed after the dismissal (<see cref="DismissedThrough"/>), however many there are now (spec §13a). True
    /// when reopened.
    /// </summary>
    internal bool StillOpen(int items, DateTimeOffset? itemsChangedAt, Guid? clientId, DateTimeOffset now)
    {
        Items = items;
        ItemsChangedAt = itemsChangedAt;
        CheckedAt = now;
        ClientId = clientId ?? ClientId;
        var newWork = DismissedThrough is not { } through || itemsChangedAt is not { } changed || changed > through;
        if (State == BillingIssueState.Open || (State == BillingIssueState.Dismissed && !newWork))
        {
            return false;
        }

        Reopen();
        return true;
    }

    internal void Resolve(string user, DateTimeOffset now)
    {
        State = BillingIssueState.Resolved;
        ClosedAt = now;
        ClosedBy = user;
        CheckedAt = now;
    }

    internal void Dismiss(string reason, string user, DateTimeOffset now)
    {
        State = BillingIssueState.Dismissed;
        DismissReason = reason;
        DismissedThrough = ItemsChangedAt;
        ClosedAt = now;
        ClosedBy = user;
    }

    internal void Reopen(Guid? clientId = null)
    {
        State = BillingIssueState.Open;
        ClientId = clientId ?? ClientId;
        DismissReason = null;
        DismissedThrough = null;
        ClosedAt = null;
        ClosedBy = null;
    }
}

/// <summary>What happened to a Billing Issue (its history, spec §13a).</summary>
[System.Text.Json.Serialization.JsonConverter(typeof(System.Text.Json.Serialization.JsonStringEnumConverter<BillingIssueEventKind>))]
public enum BillingIssueEventKind
{
    Raised,
    Resolved,
    Dismissed,

    /// <summary>A User reopened a dismissed issue.</summary>
    Reopened,

    /// <summary>A check met the cause again and reopened a resolved or dismissed issue.</summary>
    Recurred,
}

/// <summary>One change of a Billing Issue's state, append-only: who, when, and the reason a User gave.</summary>
public sealed class BillingIssueEvent
{
    private BillingIssueEvent()
    {
        By = "";
    }

    public Guid Id { get; private set; }
    public Guid IssueId { get; private set; }
    public BillingIssueEventKind Kind { get; private set; }
    public DateTimeOffset At { get; private set; }
    public string By { get; private set; }
    public string? Reason { get; private set; }

    /// <summary>The items the check counted at that moment, when it was the check.</summary>
    public int? Items { get; private set; }

    public static BillingIssueEvent Record(Guid issueId, BillingIssueEventKind kind, string by, DateTimeOffset now, string? reason = null, int? items = null) => new()
    {
        Id = Guid.CreateVersion7(now),
        IssueId = issueId,
        Kind = kind,
        At = now,
        By = by,
        Reason = reason,
        Items = items,
    };
}

/// <summary>
/// A Coverage Check someone asked for (<c>POST /api/billing-issues/coverage-check</c>): the Worker runs it, not the request
/// (ADR-0045 §2), and stores what it found.
/// </summary>
public sealed class CoverageCheckRequest
{
    private CoverageCheckRequest()
    {
        RequestedBy = "";
    }

    public Guid Id { get; private set; }
    public string RequestedBy { get; private set; }
    public DateTimeOffset RequestedAt { get; private set; }
    public DateTimeOffset? StartedAt { get; private set; }
    public DateTimeOffset? FinishedAt { get; private set; }
    public int? OpenIssues { get; private set; }
    public string? Failure { get; private set; }

    public static CoverageCheckRequest Create(string user, DateTimeOffset now) => new() { Id = Guid.CreateVersion7(now), RequestedBy = user, RequestedAt = now };

    internal void Start(DateTimeOffset now) => StartedAt = now;

    internal void Finish(int openIssues, DateTimeOffset now)
    {
        OpenIssues = openIssues;
        FinishedAt = now;
    }

    internal void Fail(string failure, DateTimeOffset now)
    {
        Failure = failure.Length > 2000 ? failure[..2000] : failure;
        FinishedAt = now;
    }
}
