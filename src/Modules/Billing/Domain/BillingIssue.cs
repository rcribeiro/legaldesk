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
/// A condition that keeps billable work from being billed correctly (glossary: Billing Issue; ADR-0045 §11, spec §13). This
/// slice raises one kind, <see cref="NotCovered"/>: a Matter has unbilled work of a kind in a month that no Billing Arrangement
/// covers (ADR-0045 §2, Coverage Check). One per Matter, kind and month; it closes by itself when the work is covered or billed.
/// Pre-bill emission adds the per-arrangement codes of spec §13 later.
/// </summary>
public sealed class BillingIssue
{
    public const string NotCovered = "not-covered";

    private BillingIssue()
    {
        Code = OpenedBy = "";
    }

    public Guid Id { get; private set; }
    public string Code { get; private set; }
    public Guid MatterId { get; private set; }
    public ItemKind ItemKind { get; private set; }
    public DateOnly Month { get; private set; }

    /// <summary>How many unbilled items the last check found.</summary>
    public int Items { get; private set; }

    public BillingIssueState State { get; private set; }
    public string OpenedBy { get; private set; }
    public DateTimeOffset OpenedAt { get; private set; }
    public DateTimeOffset CheckedAt { get; private set; }
    public DateTimeOffset? ClosedAt { get; private set; }
    public string? ClosedBy { get; private set; }

    public static BillingIssue OpenNotCovered(Guid matterId, ItemKind kind, DateOnly month, int items, string user, DateTimeOffset now) => new()
    {
        Id = Guid.CreateVersion7(now),
        Code = NotCovered,
        MatterId = matterId,
        ItemKind = kind,
        Month = Months.Start(month),
        Items = items,
        State = BillingIssueState.Open,
        OpenedBy = user,
        OpenedAt = now,
        CheckedAt = now,
    };

    /// <summary>Still uncovered: counted again, and reopened if it had been closed.</summary>
    internal void StillOpen(int items, DateTimeOffset now)
    {
        Items = items;
        CheckedAt = now;
        if (State != BillingIssueState.Open)
        {
            State = BillingIssueState.Open;
            ClosedAt = null;
            ClosedBy = null;
        }
    }

    internal void Resolve(string user, DateTimeOffset now)
    {
        State = BillingIssueState.Resolved;
        ClosedAt = now;
        ClosedBy = user;
        CheckedAt = now;
    }
}
