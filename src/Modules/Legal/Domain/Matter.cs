using System.Text.Json.Nodes;
using LegalDesk.Platform.Tenancy.Contracts;
using LegalDesk.Platform.Tenancy.Contracts.Lists;

namespace LegalDesk.Modules.Legal.Domain;

/// <summary>
/// A unit of work and billing for a Client (glossary: Matter, ADR-0024). Dossiers (legal records) belong to a Matter
/// and arrive with the legal-work slice.
/// </summary>
public sealed class Matter : IVersioned
{
    private readonly List<MatterPayor> _payors = [];

    private Matter()
    {
        Number = Title = NormalizedTitle = CreatedBy = UpdatedBy = "";
        CustomFields = [];
    }

    public Guid Id { get; private set; }
    public Guid ClientId { get; private set; }
    public Client Client { get; private set; } = null!;

    /// <summary>Sequential per Client; the legacy number is kept on migration (ADR-0016).</summary>
    public string Number { get; private set; }

    public string Title { get; private set; }

    /// <summary>Title in lower case with single spaces: unique per Client.</summary>
    public string NormalizedTitle { get; private set; }

    /// <summary>The title's search key (ListText.SearchKey): lists find and sort by it ignoring case and accents.</summary>
    public string? TitleSearch { get; private set; }

    public string? Description { get; private set; }
    public Guid? ParentMatterId { get; private set; }
    public OpenStatus Status { get; private set; }
    public DateOnly OpenedOn { get; private set; }
    public DateOnly? ClosedOn { get; private set; }
    public bool TimeEntriesBlocked { get; private set; }
    public bool ExpensesBlocked { get; private set; }

    /// <summary>Inactive Matters are hidden from pickers; nothing else changes.</summary>
    public bool Active { get; private set; }

    public bool Confidential { get; private set; }

    /// <summary>Where a migrated row came from (ADR-0016), e.g. <c>ldesk.cad_cliente</c>; null for rows created here.</summary>
    public string? LegacySource { get; private set; }

    /// <summary>The legacy primary key; with <see cref="LegacySource"/> it makes the Pre-load re-runnable.</summary>
    public string? LegacyId { get; private set; }

    internal void SetLegacyKey(string source, string id)
    {
        LegacySource = source;
        LegacyId = id;
    }
    public IReadOnlyList<MatterPayor> Payors => _payors;
    public JsonObject CustomFields { get; private set; }
    public string CreatedBy { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public string UpdatedBy { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }
    /// <summary>Optimistic concurrency (ADR-0026): checked on update, incremented on every save.</summary>
    /// <summary>Open Data Issues of this record (ADR-0028), kept up to date by the Data Issues module, for list filters.</summary>
    public int OpenDataIssues { get; private set; }

    public int Version { get; private set; }

    void IVersioned.IncrementVersion() => Version++;

    public static string Normalize(string title) => string.Join(' ', title.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)).ToLowerInvariant();

    public static Matter Create(Client client, string number, MatterData data, string user, DateTimeOffset now)
    {
        var matter = new Matter
        {
            Id = Guid.CreateVersion7(now),
            ClientId = client.Id,
            Client = client,
            Number = number,
            Status = OpenStatus.Open,
            Active = true,
            CreatedBy = user,
            CreatedAt = now,
        };
        matter.Update(data, user, now);
        return matter;
    }

    /// <summary>Applies already-validated data (see MatterService).</summary>
    public void Update(MatterData data, string user, DateTimeOffset now)
    {
        Title = string.Join(' ', data.Title.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        NormalizedTitle = Normalize(data.Title);
        TitleSearch = ListText.SearchKey(Title);
        Description = string.IsNullOrWhiteSpace(data.Description) ? null : data.Description.Trim();
        ParentMatterId = data.ParentMatterId;
        OpenedOn = data.OpenedOn;
        Confidential = data.Confidential;
        CustomFields = data.CustomFields?.DeepClone().AsObject() ?? [];
        _payors.Clear();
        _payors.AddRange(data.Payors.Select(p => new MatterPayor(Guid.CreateVersion7(now), p.PersonId, p.AddressId, p.Share)));
        UpdatedBy = user;
        UpdatedAt = now;
    }

    /// <summary>Pre-load only: the legacy status, blocks and parent, as they are (ADR-0017).</summary>
    internal void ApplyLegacyState(OpenStatus status, DateOnly? closedOn, bool timeEntriesBlocked, bool expensesBlocked, bool active)
    {
        Status = status;
        ClosedOn = status == OpenStatus.Closed ? closedOn : null;
        TimeEntriesBlocked = timeEntriesBlocked;
        ExpensesBlocked = expensesBlocked;
        Active = active;
    }

    internal void SetParent(Guid? parentMatterId) => ParentMatterId = parentMatterId;

    public StatusChange Close(DateOnly closedOn, string reason, string user, DateTimeOffset now)
    {
        if (Status == OpenStatus.Closed)
        {
            throw new DomainException("already-closed", "The Matter is already closed.");
        }

        var change = Record(StatusChangeKind.Closed, reason, user, now, reasonRequired: true);
        Status = OpenStatus.Closed;
        ClosedOn = closedOn;
        return change;
    }

    public StatusChange Reopen(string reason, string user, DateTimeOffset now)
    {
        if (Status == OpenStatus.Open)
        {
            throw new DomainException("already-open", "The Matter is already open.");
        }

        var change = Record(StatusChangeKind.Reopened, reason, user, now, reasonRequired: true);
        Status = OpenStatus.Open;
        ClosedOn = null;
        return change;
    }

    public StatusChange BlockTimeEntries(bool block, string reason, string user, DateTimeOffset now)
    {
        if (TimeEntriesBlocked == block)
        {
            throw new DomainException("no-change", block ? "Time entries are already blocked." : "Time entries are not blocked.");
        }

        var change = Record(block ? StatusChangeKind.TimeEntriesBlocked : StatusChangeKind.TimeEntriesUnblocked, reason, user, now, reasonRequired: block);
        TimeEntriesBlocked = block;
        return change;
    }

    public StatusChange BlockExpenses(bool block, string reason, string user, DateTimeOffset now)
    {
        if (ExpensesBlocked == block)
        {
            throw new DomainException("no-change", block ? "Expenses are already blocked." : "Expenses are not blocked.");
        }

        var change = Record(block ? StatusChangeKind.ExpensesBlocked : StatusChangeKind.ExpensesUnblocked, reason, user, now, reasonRequired: block);
        ExpensesBlocked = block;
        return change;
    }

    public StatusChange SetActive(bool active, string reason, string user, DateTimeOffset now)
    {
        if (Active == active)
        {
            throw new DomainException("no-change", active ? "The Matter is already active." : "The Matter is already inactive.");
        }

        var change = Record(active ? StatusChangeKind.Reactivated : StatusChangeKind.Deactivated, reason, user, now, reasonRequired: false);
        Active = active;
        return change;
    }

    /// <summary>
    /// Merged Persons' shares move to the kept Person (ADR-0028). If both paid this Matter, they become one Payor with the
    /// shares added, at the first Payor's address, so each Person still appears once and the shares still add up to 100.
    /// </summary>
    internal bool MovePayors(IReadOnlySet<Guid> merged, Guid kept)
    {
        if (!_payors.Any(p => merged.Contains(p.PersonId)))
        {
            return false;
        }

        var keptOwn = _payors.Where(p => p.PersonId == kept).ToHashSet();
        foreach (var payor in _payors.Where(p => merged.Contains(p.PersonId)))
        {
            payor.MoveTo(kept);
        }

        foreach (var group in _payors.GroupBy(p => p.PersonId).Where(g => g.Count() > 1).ToList())
        {
            // The kept Person's own row wins (its address is the one the firm chose); otherwise the largest share. Never row order.
            var ordered = group.OrderBy(p => keptOwn.Contains(p) ? 0 : 1).ThenByDescending(p => p.Share).ThenBy(p => p.Id).ToList();
            var first = ordered[0];
            foreach (var other in ordered.Skip(1))
            {
                first.Absorb(other);
                _payors.Remove(other);
            }
        }

        return true;
    }

    private StatusChange Record(StatusChangeKind kind, string reason, string user, DateTimeOffset now, bool reasonRequired) =>
        StatusChange.ForMatter(Id, kind, reason, user, now, reasonRequired);
}

/// <summary>A Person paying a share of a Matter's invoices, at one of its addresses (glossary: Payor).</summary>
public sealed class MatterPayor(Guid id, Guid personId, Guid? addressId, decimal share)
{
    public Guid Id { get; private set; } = id;
    public Guid PersonId { get; private set; } = personId;
    public Guid? AddressId { get; private set; } = addressId;

    /// <summary>Percentage with two decimals; a Matter's shares add up to exactly 100.00.</summary>
    public decimal Share { get; private set; } = share;

    internal void MoveTo(Guid personId) => PersonId = personId;

    internal void Absorb(MatterPayor other)
    {
        Share += other.Share;
        AddressId ??= other.AddressId;
    }
}

public sealed record MatterData(
    string Title,
    string? Description,
    Guid? ParentMatterId,
    DateOnly OpenedOn,
    bool Confidential,
    IReadOnlyList<PayorData> Payors,
    JsonObject? CustomFields);

public sealed record PayorData(Guid PersonId, Guid? AddressId, decimal Share);
