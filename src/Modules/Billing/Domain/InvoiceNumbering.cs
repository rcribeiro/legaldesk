using LegalDesk.Platform.Tenancy.Contracts;

namespace LegalDesk.Modules.Billing.Domain;

/// <summary>Which documents a series numbers (docs/specs/invoices.md §3.3): Invoices, or Draft Invoices (their own series per office).</summary>
[System.Text.Json.Serialization.JsonConverter(typeof(System.Text.Json.Serialization.JsonStringEnumConverter<SeriesDocument>))]
public enum SeriesDocument
{
    Invoice,
    Draft,
}

/// <summary>
/// The Series Kinds of an office (invoices.md §3.3): <see cref="Standard"/> always; the others are SISJURI's separate bands
/// (<c>DIFNUMFATINTER</c>, <c>DIFNUMFATDESP</c>, <c>DIFNUMFATHON</c>, ATU:10562-10568), each optional. A Draft series is always standard.
/// </summary>
[System.Text.Json.Serialization.JsonConverter(typeof(System.Text.Json.Serialization.JsonStringEnumConverter<SeriesKind>))]
public enum SeriesKind
{
    Standard,
    ForeignCurrency,
    ExpensesOnly,
    /// <summary>Every Invoice with fees, expenses included (SISJURI's DIFNUMFATHON band); shown as "Com honorários".</summary>
    FeesOnly,
}

/// <summary>
/// An Invoice Numbering Series (glossary): the gapless sequence an Invoice's or a Draft Invoice's number is taken from, one per
/// billing office, document and Series Kind. <see cref="NextNumber"/> only moves up: by allocation (in the issue's last
/// transaction, invoices.md §3.3) or by a Tenant Admin, never below <see cref="HighestIssued"/> + 1.
/// <see cref="OfficeId"/> references Legal's Office (ADR-0031).
/// </summary>
public sealed class InvoiceNumberingSeries : IVersioned
{
    /// <summary>The pairs of one office's Invoice series whose <c>[first, last]</c> ranges overlap (no last = up to the maximum).</summary>
    public static IEnumerable<(InvoiceNumberingSeries A, InvoiceNumberingSeries B)> Overlapping(IReadOnlyCollection<InvoiceNumberingSeries> series)
    {
        foreach (var office in series.Where(s => s.Document == SeriesDocument.Invoice).GroupBy(s => s.OfficeId))
        {
            var sorted = office.OrderBy(s => s.FirstNumber).ThenBy(s => s.Kind).ToList();
            for (var i = 0; i < sorted.Count; i++)
            {
                for (var j = i + 1; j < sorted.Count; j++)
                {
                    if (sorted[j].FirstNumber <= (sorted[i].LastNumber ?? InvoiceNumberingSeries.MaxNumber))
                    {
                        yield return (sorted[i], sorted[j]);
                    }
                }
            }
        }
    }


    /// <summary>Numbers are positive and fit the 20 characters of LEDES INVOICE_NUMBER with a 10-character prefix.</summary>
    public const long MaxNumber = 9_999_999_999;
    public const int PrefixMaxLength = 10;

    private readonly List<InvoiceSeriesReservedRange> _reserved = [];

    private InvoiceNumberingSeries()
    {
        CreatedBy = UpdatedBy = "";
    }

    public Guid Id { get; private set; }
    public Guid OfficeId { get; private set; }
    public SeriesDocument Document { get; private set; }
    public SeriesKind Kind { get; private set; }

    /// <summary>The series' first number: where it started (the band's start in SISJURI); informative after the first issue.</summary>
    public long FirstNumber { get; private set; }

    /// <summary>The number the next document takes, unless it falls in a reserved range (then the first number after it).</summary>
    public long NextNumber { get; private set; }

    /// <summary>The ceiling (inclusive): a number above it is never taken (<c>series-exhausted</c>). Null: none.</summary>
    public long? LastNumber { get; private set; }

    /// <summary>A Tenant Admin set <see cref="LastNumber"/>: a Pre-load re-run keeps it (invoices.md §6.3).</summary>
    public bool LastNumberSetByUser { get; private set; }

    /// <summary>The highest number issued in this series (here or in the legacy system), null when none: the floor of <see cref="NextNumber"/>.</summary>
    public long? HighestIssued { get; private set; }

    /// <summary>
    /// The latest issue date of a document numbered in this series by the platform, null before the first (invoices.md §3.4.3 item ii):
    /// written with the numbers, under the series lock. A unit dated earlier is re-dated to it, so along the series a higher number never
    /// has an earlier date, whatever each worker's clock says.
    /// </summary>
    public DateOnly? LastIssueDate { get; private set; }

    /// <summary>Raises <see cref="LastIssueDate"/> to <paramref name="issueDate"/> (never lowers it).</summary>
    internal void Dated(DateOnly issueDate)
    {
        if (LastIssueDate is not { } last || issueDate > last)
        {
            LastIssueDate = issueDate;
        }
    }

    /// <summary>Printed and exported before the number ("SP-"), never part of its uniqueness.</summary>
    public string? Prefix { get; private set; }

    public bool Active { get; private set; }

    /// <summary>The Pre-load's key (<c>rcr.fatura:&lt;orgncodig&gt;/&lt;band&gt;</c>), so a re-run finds the series again (ADR-0017).</summary>
    public string? LegacyKey { get; private set; }

    public IReadOnlyList<InvoiceSeriesReservedRange> Reserved => _reserved;

    public string CreatedBy { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public string UpdatedBy { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }
    public int Version { get; private set; }

    void IVersioned.IncrementVersion() => Version++;

    public static InvoiceNumberingSeries Create(
        Guid officeId, SeriesDocument document, SeriesKind kind, long firstNumber, long? lastNumber, string? prefix, string user, DateTimeOffset now, string? legacyKey = null) =>
        new()
        {
            Id = Guid.NewGuid(),
            OfficeId = officeId,
            Document = document,
            Kind = document == SeriesDocument.Draft ? SeriesKind.Standard : kind,
            FirstNumber = firstNumber,
            NextNumber = firstNumber,
            LastNumber = lastNumber,
            Prefix = Normalize(prefix),
            Active = true,
            LegacyKey = legacyKey,
            CreatedBy = user,
            CreatedAt = now,
            UpdatedBy = user,
            UpdatedAt = now,
        };

    /// <summary>The lowest next number a User may set: one above the highest issued, or the first number when none was issued.</summary>
    public long MinimumNext => HighestIssued is { } h ? h + 1 : FirstNumber;

    /// <summary>A Tenant Admin's change (invoices.md §3.3): next number upward only, ceiling, prefix, active. Returns what changed, for the history.</summary>
    public IReadOnlyList<string> Change(long nextNumber, long? lastNumber, string? prefix, bool active, string user, DateTimeOffset now)
    {
        var changes = new List<string>();
        if (nextNumber != NextNumber)
        {
            // Invariant: the integrity check reads this move back as numbers a Tenant Admin skipped (billing-integrity-check.md §2).
            changes.Add(string.Create(System.Globalization.CultureInfo.InvariantCulture, $"next {NextNumber} → {nextNumber}"));
            NextNumber = nextNumber;
        }

        if (lastNumber != LastNumber)
        {
            changes.Add($"last {Show(LastNumber)} → {Show(lastNumber)}");
            LastNumber = lastNumber;
            LastNumberSetByUser = true;
        }

        var newPrefix = Normalize(prefix);
        if (newPrefix != Prefix)
        {
            changes.Add($"prefix {Prefix ?? "—"} → {newPrefix ?? "—"}");
            Prefix = newPrefix;
        }

        if (active != Active)
        {
            changes.Add(active ? "activated" : "deactivated");
            Active = active;
        }

        if (changes.Count > 0)
        {
            UpdatedBy = user;
            UpdatedAt = now;
        }

        return changes;
    }

    public InvoiceSeriesReservedRange Reserve(long from, long to, string? reason, string user, DateTimeOffset now, string? legacyKey = null)
    {
        var range = InvoiceSeriesReservedRange.Create(Id, from, to, reason, user, now, legacyKey);
        _reserved.Add(range);
        UpdatedBy = user;
        UpdatedAt = now;
        return range;
    }

    public void Unreserve(InvoiceSeriesReservedRange range, string user, DateTimeOffset now)
    {
        _reserved.Remove(range);
        UpdatedBy = user;
        UpdatedAt = now;
    }

    /// <summary>
    /// Takes <paramref name="count"/> consecutive numbers (reserved ranges skipped) and moves the counter past them. Only inside the
    /// transaction that also writes the documents, with this row locked (invoices.md §3.3: a rollback undoes the counter too, so no gap).
    /// </summary>
    public SeriesAllocation Take(int count, string user, DateTimeOffset now)
    {
        var allocation = InvoiceSeries.Allocate(NextNumber, count, LastNumber, _reserved.Select(r => new NumberRange(r.From, r.To)).ToList());
        if (allocation.Numbers.Count == count)
        {
            NextNumber = allocation.Next;
            HighestIssued = allocation.Numbers.Count > 0 ? allocation.Numbers[^1] : HighestIssued;
            UpdatedBy = user;
            UpdatedAt = now;
        }

        return allocation;
    }

    /// <summary>
    /// The Pre-load's values (ADR-0017): the next number and highest issued move to the legacy's, <b>never down</b> (a re-run after
    /// platform documents exist keeps the higher, invoices.md §6.3). True when something changed.
    /// </summary>
    public bool ApplyLegacy(long firstNumber, long? lastNumber, long? highestIssued, long next, string user, DateTimeOffset now)
    {
        var changed = false;
        if (FirstNumber != firstNumber)
        {
            FirstNumber = firstNumber;
            changed = true;
        }

        if (LastNumber != lastNumber)
        {
            LastNumber = lastNumber;
            changed = true;
        }

        if (highestIssued is { } h && (HighestIssued is null || h > HighestIssued))
        {
            HighestIssued = h;
            changed = true;
        }

        if (next > NextNumber)
        {
            NextNumber = next;
            changed = true;
        }

        if (changed)
        {
            UpdatedBy = user;
            UpdatedAt = now;
        }

        return changed;
    }

    private static string? Normalize(string? prefix) => string.IsNullOrWhiteSpace(prefix) ? null : prefix.Trim();

    private static string Show(long? n) => n?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "—";
}

/// <summary>A range of numbers a series skips (SISJURI <c>SSJR.FAT_EXCESSAO_NUMFAT</c>, kept by the firm for numbers issued by hand).</summary>
public sealed class InvoiceSeriesReservedRange
{
    public const int ReasonMaxLength = 200;

    private InvoiceSeriesReservedRange()
    {
        CreatedBy = "";
    }

    public Guid Id { get; private set; }
    public Guid SeriesId { get; private set; }
    public long From { get; private set; }
    public long To { get; private set; }
    public string? Reason { get; private set; }
    public string? LegacyKey { get; private set; }
    public string CreatedBy { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }

    internal static InvoiceSeriesReservedRange Create(Guid seriesId, long from, long to, string? reason, string user, DateTimeOffset now, string? legacyKey) =>
        new()
        {
            Id = Guid.NewGuid(),
            SeriesId = seriesId,
            From = from,
            To = to,
            Reason = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim(),
            LegacyKey = legacyKey,
            CreatedBy = user,
            CreatedAt = now,
        };
}

/// <summary>One change of a series, kept for good (invoices.md §3.16 "Series history").</summary>
public sealed class InvoiceSeriesChange
{
    private InvoiceSeriesChange()
    {
        ChangedBy = Action = "";
    }

    public Guid Id { get; private set; }
    public Guid SeriesId { get; private set; }
    public DateTimeOffset OccurredAt { get; private set; }
    public string ChangedBy { get; private set; }

    /// <summary><c>created</c>, <c>changed</c>, <c>reserved</c>, <c>unreserved</c>, <c>preloaded</c>.</summary>
    public string Action { get; private set; }

    /// <summary>What changed, in the platform's neutral notation ("next 18345 → 18400"); numbers and codes only, never personal data.</summary>
    public string? Detail { get; private set; }

    public static InvoiceSeriesChange Of(Guid seriesId, string action, string? detail, string user, DateTimeOffset now) =>
        new() { Id = Guid.NewGuid(), SeriesId = seriesId, OccurredAt = now, ChangedBy = user, Action = action, Detail = detail };
}

/// <summary>An inclusive range of numbers.</summary>
public readonly record struct NumberRange(long From, long To)
{
    public bool Contains(long n) => n >= From && n <= To;
}

/// <summary>
/// The numbers an allocation took and the series' next number after them. <see cref="Numbers"/> is shorter than asked when the
/// ceiling was reached (<c>series-exhausted</c>); then nothing may be written.
/// </summary>
public sealed record SeriesAllocation(IReadOnlyList<long> Numbers, long Next)
{
    public bool Exhausted(int asked) => Numbers.Count < asked;
}

/// <summary>What decides an Invoice's series (invoices.md §3.3 "Which series").</summary>
public sealed record SeriesChoiceInput(
    SeriesDocument Document, string Currency, string FunctionalCurrency, bool HasFees, bool HasExpenses, IReadOnlyCollection<SeriesKind> ActiveKinds);

/// <summary>
/// The pure rules of invoice numbering (invoices.md §3.3), written once and run by the conformance cases in
/// <c>tests/conformance/invoice-series.json</c>.
/// </summary>
public static class InvoiceSeries
{
    /// <summary>
    /// The Series Kind an Invoice takes in its billing office, or null when the office has no fitting active series (<c>no-series</c>):
    /// a Draft Invoice its office's draft series; an Invoice <see cref="SeriesKind.ForeignCurrency"/> when its currency is not the
    /// Functional Currency and the office has that series; then <see cref="SeriesKind.ExpensesOnly"/> when it bills only expenses, or
    /// <see cref="SeriesKind.FeesOnly"/> when it bills fees (expenses included), and the office has that series; otherwise
    /// <see cref="SeriesKind.Standard"/>.
    /// </summary>
    public static SeriesKind? Choose(SeriesChoiceInput input)
    {
        var kinds = input.ActiveKinds;
        if (input.Document == SeriesDocument.Draft)
        {
            return kinds.Contains(SeriesKind.Standard) ? SeriesKind.Standard : null;
        }

        if (!string.Equals(input.Currency, input.FunctionalCurrency, StringComparison.OrdinalIgnoreCase) && kinds.Contains(SeriesKind.ForeignCurrency))
        {
            return SeriesKind.ForeignCurrency;
        }

        if (input.HasExpenses && !input.HasFees && kinds.Contains(SeriesKind.ExpensesOnly))
        {
            return SeriesKind.ExpensesOnly;
        }

        // Every Invoice with fees, expenses included, takes the fees series (owner decision 2026-12-03, as SISJURI's DIFNUMFATHON band,
        // ATU:10625-10640, 10668-10681).
        if (input.HasFees && kinds.Contains(SeriesKind.FeesOnly))
        {
            return SeriesKind.FeesOnly;
        }

        return kinds.Contains(SeriesKind.Standard) ? SeriesKind.Standard : null;
    }

    /// <summary>
    /// <paramref name="count"/> consecutive numbers from <paramref name="next"/>, skipping every reserved range (ranges may touch or
    /// chain), never above <paramref name="last"/> nor <see cref="InvoiceNumberingSeries.MaxNumber"/>. Pure: the caller stores
    /// <see cref="SeriesAllocation.Next"/> only when every number was taken.
    /// </summary>
    public static SeriesAllocation Allocate(long next, int count, long? last, IReadOnlyList<NumberRange> reserved)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        var ceiling = Math.Min(last ?? InvoiceNumberingSeries.MaxNumber, InvoiceNumberingSeries.MaxNumber);
        var ordered = reserved.OrderBy(r => r.From).ToList();
        var numbers = new List<long>(count);
        var candidate = next;
        while (numbers.Count < count)
        {
            candidate = Skip(candidate, ordered);
            if (candidate > ceiling)
            {
                return new(numbers, next);
            }

            numbers.Add(candidate);
            candidate++;
        }

        return new(numbers, Skip(candidate, ordered));
    }

    /// <summary>The first number at or after <paramref name="n"/> outside every range.</summary>
    public static long Skip(long n, IReadOnlyList<NumberRange> orderedRanges)
    {
        var moved = true;
        while (moved)
        {
            moved = false;
            foreach (var r in orderedRanges)
            {
                if (r.Contains(n))
                {
                    n = r.To + 1;
                    moved = true;
                }
            }
        }

        return n;
    }
}
