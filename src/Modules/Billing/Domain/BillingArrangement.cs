using LegalDesk.Modules.Billing.Contracts;
using LegalDesk.Platform.Tenancy.Contracts;
using LegalDesk.Platform.Tenancy.Contracts.Lists;

namespace LegalDesk.Modules.Billing.Domain;

/// <summary>
/// How some of one Client's work is billed and who pays (glossary: Billing Arrangement; ADR-0045, docs/specs/billing-arrangements.md).
/// Its <see cref="Coverage"/> says which kinds of items of which Matters it bills, from which month. Values are copied from the
/// Client when it is created, never inherited live.
/// </summary>
public sealed class BillingArrangement : IVersioned
{
    public const int NameMaxLength = 200;
    public const int TextMaxLength = 4000;
    public const string DefaultCurrency = "BRL";
    public const string DefaultLanguage = "pt-BR";

    /// <summary>The invoice languages the platform prints (ADR-0008).</summary>
    public static readonly IReadOnlyList<string> Languages = ["pt-BR", "en", "es"];

    private readonly List<ArrangementPayor> _payors = [];
    private readonly List<BillingCoverage> _coverage = [];

    private BillingArrangement()
    {
        Code = Name = NameKey = Currency = InvoiceLanguage = CreatedBy = UpdatedBy = "";
    }

    public Guid Id { get; private set; }

    /// <summary>Sequential per Tenant; migrated rows keep their legacy code (ADR-0016).</summary>
    public string Code { get; private set; }

    /// <summary>Unique per Client, ignoring case and extra spaces. A Matter's own arrangement is named after the Matter.</summary>
    public string Name { get; private set; }

    /// <summary>The name in lower case with single spaces: unique per Client.</summary>
    public string NameKey { get; private set; }

    /// <summary>The name's search key (ListText.SearchKey): lists find and sort by it ignoring case and accents.</summary>
    public string? NameSearch { get; private set; }

    /// <summary>The Client it bills; can't change after creation.</summary>
    public Guid ClientId { get; private set; }

    /// <summary>Null only on arrangements created without one (a Tenant with no active hourly Fee Type): not ready to bill.</summary>
    public Guid? FeeTypeId { get; private set; }

    /// <summary>Billing Currency, ISO 4217 (BRL, USD, EUR...).</summary>
    public string Currency { get; private set; }

    public string InvoiceLanguage { get; private set; }
    public string? CoverLetterLanguage { get; private set; }

    /// <summary>Printed on Invoices.</summary>
    public string? Narrative { get; private set; }

    /// <summary>Internal notes, never printed.</summary>
    public string? Notes { get; private set; }

    public bool Active { get; private set; }
    public string? InactiveReason { get; private set; }

    /// <summary>
    /// Ready to bill, incomplete or inactive (spec §2 rule 7), as of <see cref="StatusMonth"/>. Computed by the application after
    /// every save and when the month turns (BillingDbContext.RefreshStatusAsync), never typed; stored so lists count it cheaply.
    /// </summary>
    public ArrangementStatus Status { get; private set; }

    /// <summary>The month <see cref="Status"/> was computed for: coverage in force changes only when the month turns.</summary>
    public DateOnly StatusMonth { get; private set; }

    /// <summary>
    /// A User changed the Payors on this arrangement: the Pre-load, run again, no longer replaces them with the legacy Payor
    /// (ADR-0017: the Tenant's edits made in the platform win).
    /// </summary>
    public bool PayorsChangedByUser { get; private set; }

    /// <summary>Where a migrated row came from (ADR-0016), e.g. <c>ldesk.cad_caso</c> for a migrated Matter's own arrangement.</summary>
    public string? LegacySource { get; private set; }

    public string? LegacyId { get; private set; }

    public IReadOnlyList<ArrangementPayor> Payors => _payors;
    public IReadOnlyList<BillingCoverage> Coverage => _coverage;

    public string CreatedBy { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public string UpdatedBy { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }

    /// <summary>Optimistic concurrency (ADR-0026): checked on update, incremented on every save.</summary>
    public int Version { get; private set; }

    void IVersioned.IncrementVersion() => Version++;

    public static string Normalize(string name) => string.Join(' ', name.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    public static BillingArrangement Create(Guid clientId, string code, ArrangementData data, IReadOnlyList<PayorData> payors, string user, DateTimeOffset now, Guid? id = null)
    {
        var arrangement = new BillingArrangement
        {
            Id = id ?? Guid.CreateVersion7(now),
            ClientId = clientId,
            Code = code,
            Active = true,
            Status = ArrangementStatus.Incomplete,
            StatusMonth = DateOnly.MinValue,
            CreatedBy = user,
            CreatedAt = now,
        };
        arrangement.Update(data, payors, user, now);
        return arrangement;
    }

    /// <summary>Applies already-validated settings and Payors (see BillingArrangementService). Payors keep their id per Person.</summary>
    public void Update(ArrangementData data, IReadOnlyList<PayorData> payors, string user, DateTimeOffset now)
    {
        Name = Normalize(data.Name);
        NameKey = Name.ToLowerInvariant();
        NameSearch = ListText.SearchKey(Name);
        FeeTypeId = data.FeeTypeId;
        Currency = data.Currency.Trim().ToUpperInvariant();
        InvoiceLanguage = data.InvoiceLanguage;
        CoverLetterLanguage = data.CoverLetterLanguage;
        Narrative = string.IsNullOrWhiteSpace(data.Narrative) ? null : data.Narrative.Trim();
        Notes = string.IsNullOrWhiteSpace(data.Notes) ? null : data.Notes.Trim();
        SetPayors(payors, now);
        Touch(user, now);
    }

    internal void MarkPayorsChangedByUser() => PayorsChangedByUser = true;

    /// <summary>Replaces the Payors, keeping the row (and its id) of a Person that stays.</summary>
    public void SetPayors(IReadOnlyList<PayorData> payors, DateTimeOffset now)
    {
        // A migrated duplicate (same Person twice) keeps its first row; the save that removes the other fixes it.
        var existing = _payors.GroupBy(p => p.PersonId).ToDictionary(g => g.Key, g => g.OrderBy(p => p.Id).First());
        _payors.Clear();
        foreach (var p in payors)
        {
            if (existing.TryGetValue(p.PersonId, out var row))
            {
                row.Set(p);
                _payors.Add(row);
            }
            else
            {
                _payors.Add(new ArrangementPayor(Guid.CreateVersion7(now), p.PersonId, p.AddressId, p.Share, p.PoNumber));
            }
        }
    }

    public void Touch(string user, DateTimeOffset now)
    {
        UpdatedBy = user;
        UpdatedAt = now;
    }

    public void AddCoverage(BillingCoverage row) => _coverage.Add(row);

    public void RemoveCoverage(BillingCoverage row) => _coverage.Remove(row);

    public void Deactivate(string reason, string user, DateTimeOffset now)
    {
        Active = false;
        InactiveReason = reason;
        Touch(user, now);
    }

    public void Activate(string user, DateTimeOffset now)
    {
        Active = true;
        InactiveReason = null;
        Touch(user, now);
    }

    internal void SetLegacyKey(string source, string id)
    {
        LegacySource = source;
        LegacyId = id;
    }

    /// <summary>
    /// Merged Persons' shares move to the kept Person (ADR-0028 §5, spec rule 13). If both paid, they become one Payor with the
    /// shares added, at the kept Person's own row's address, so each Person still appears once and the shares still add up.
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
}

/// <summary>A Person paying a share of a Billing Arrangement's Invoices, at a billing address of its own (glossary: Payor).</summary>
public sealed class ArrangementPayor(Guid id, Guid personId, Guid? addressId, decimal share, string? poNumber)
{
    public const int PoNumberMaxLength = 50;

    public Guid Id { get; private set; } = id;
    public Guid PersonId { get; private set; } = personId;

    /// <summary>Its billing address: the invoice and the NFS-e go there by default (ADR-0045 §4).</summary>
    public Guid? AddressId { get; private set; } = addressId;

    /// <summary>Percentage with two decimals; an arrangement's shares add up to exactly 100.00.</summary>
    public decimal Share { get; private set; } = share;

    /// <summary>The client's purchase order number for this Payor's invoices (LegalDesk 12 <c>PO_NUMBER</c>).</summary>
    public string? PoNumber { get; private set; } = poNumber;

    internal void Set(PayorData data)
    {
        AddressId = data.AddressId;
        Share = data.Share;
        PoNumber = data.PoNumber;
    }

    internal void MoveTo(Guid personId) => PersonId = personId;

    internal void Absorb(ArrangementPayor other)
    {
        Share += other.Share;
        AddressId ??= other.AddressId;
        PoNumber ??= other.PoNumber;
    }
}

/// <summary>
/// One row of an arrangement's Billing Coverage (glossary: Billing Coverage): it bills one kind of item of one Matter from
/// <see cref="FromMonth"/> until <see cref="ToMonth"/> (open-ended when null). Months are stored as their first day. For one
/// Matter, kind and month, at most one row of any arrangement applies (ADR-0045 §2; checked by the application, see
/// BillingArrangementService).
/// </summary>
public sealed class BillingCoverage
{
    private BillingCoverage()
    {
        CreatedBy = "";
    }

    public Guid Id { get; private set; }
    public Guid ArrangementId { get; private set; }
    public Guid MatterId { get; private set; }
    public ItemKind ItemKind { get; private set; }
    public DateOnly FromMonth { get; private set; }
    public DateOnly? ToMonth { get; private set; }
    public string CreatedBy { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }

    public static BillingCoverage Create(Guid arrangementId, Guid matterId, ItemKind kind, DateOnly from, DateOnly? to, string user, DateTimeOffset now) => new()
    {
        Id = Guid.CreateVersion7(now),
        ArrangementId = arrangementId,
        MatterId = matterId,
        ItemKind = kind,
        FromMonth = Months.Start(from),
        ToMonth = to is { } t ? Months.Start(t) : null,
        CreatedBy = user,
        CreatedAt = now,
    };

    /// <summary>Whether this row bills its kind of item of its Matter in the month of <paramref name="day"/>.</summary>
    public bool Covers(DateOnly day) => FromMonth <= Months.Start(day) && (ToMonth is not { } to || Months.Start(day) <= to);

    /// <summary>Whether this row and the months [from, to] share a month (to null: open-ended).</summary>
    public bool Overlaps(DateOnly from, DateOnly? to) => Months.Overlap(FromMonth, ToMonth, from, to);

    internal void EndAt(DateOnly month) => ToMonth = Months.Start(month);

    internal void Set(DateOnly from, DateOnly? to)
    {
        FromMonth = Months.Start(from);
        ToMonth = to is { } t ? Months.Start(t) : null;
    }
}

/// <summary>Months as their first day (Billing Coverage, Matter Rate Terms: ADR-0045 §2, ADR-0039).</summary>
public static class Months
{
    public static DateOnly Start(DateOnly day) => new(day.Year, day.Month, 1);

    public static DateOnly Previous(DateOnly month) => Start(month).AddMonths(-1);

    /// <summary>Whether [aFrom, aTo] and [bFrom, bTo] share a month; a null end is open-ended.</summary>
    public static bool Overlap(DateOnly aFrom, DateOnly? aTo, DateOnly bFrom, DateOnly? bTo) =>
        Start(aFrom) <= (bTo is { } bt ? Start(bt) : DateOnly.MaxValue) && Start(bFrom) <= (aTo is { } at ? Start(at) : DateOnly.MaxValue);

    /// <summary>yyyy-MM, as the API and history show a month.</summary>
    public static string Text(DateOnly month) => month.ToString("yyyy-MM", System.Globalization.CultureInfo.InvariantCulture);
}

/// <summary>An arrangement's settings as sent (Payors and Coverage apart).</summary>
public sealed record ArrangementData(
    string Name, Guid? FeeTypeId, string Currency, string InvoiceLanguage, string? CoverLetterLanguage, string? Narrative, string? Notes);

/// <summary>A Payor as sent: <see cref="AddressId"/> null means the Person's main address.</summary>
public sealed record PayorData(Guid PersonId, Guid? AddressId, decimal Share, string? PoNumber = null);

/// <summary>Whether an arrangement can bill (spec §2 rule 7). Declared in the order the list's tabs show them.</summary>
[System.Text.Json.Serialization.JsonConverter(typeof(System.Text.Json.Serialization.JsonStringEnumConverter<ArrangementStatus>))]
public enum ArrangementStatus
{
    Ready,
    Incomplete,
    Inactive,
}

/// <summary>What happened to an arrangement, for its history (spec §2 rule 11).</summary>
[System.Text.Json.Serialization.JsonConverter(typeof(System.Text.Json.Serialization.JsonStringEnumConverter<ArrangementChangeKind>))]
public enum ArrangementChangeKind
{
    Created,
    Updated,
    CoverageChanged,
    CoverageMovedIn,
    CoverageMovedOut,
    Deactivated,
    Activated,
    PayorsMerged,
}

/// <summary>
/// One change to a Billing Arrangement: who, when, the reason when asked, and the values before and after, in words
/// ("Moeda: BRL → USD"). Append-only.
/// </summary>
public sealed class ArrangementChange
{
    private ArrangementChange()
    {
        ChangedBy = "";
    }

    public Guid Id { get; private set; }
    public Guid ArrangementId { get; private set; }
    public ArrangementChangeKind Kind { get; private set; }
    public string? Reason { get; private set; }

    /// <summary>Field changes, one per line, as <c>field: before → after</c> with field keys the screen translates.</summary>
    public string? Detail { get; private set; }

    public string ChangedBy { get; private set; }
    public DateTimeOffset ChangedAt { get; private set; }

    public static ArrangementChange Record(Guid arrangementId, ArrangementChangeKind kind, string? reason, string? detail, string user, DateTimeOffset now) => new()
    {
        Id = Guid.CreateVersion7(now),
        ArrangementId = arrangementId,
        Kind = kind,
        Reason = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim(),
        Detail = string.IsNullOrWhiteSpace(detail) ? null : detail.Length > BillingArrangement.TextMaxLength ? detail[..BillingArrangement.TextMaxLength] : detail,
        ChangedBy = user,
        ChangedAt = now,
    };
}
