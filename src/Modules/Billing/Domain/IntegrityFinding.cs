namespace LegalDesk.Modules.Billing.Domain;

/// <summary>
/// An Integrity Finding (docs/specs/billing-integrity-check.md §2): two stored copies of one billing fact that disagree, found by the
/// nightly integrity check. A platform fault, not a User's work: no User caused it and none can fix it from a screen. It carries codes,
/// ids, numbers and amounts only, never names or Narratives (ADR-0025). Seen once it is <i>pending</i> (a write committing between two
/// reads can make a copy look wrong for one night); seen on the next run too it is open and alerts; checked again and holding, resolved.
/// </summary>
public sealed class IntegrityFinding
{
    public const int CodeMaxLength = 60;
    public const int KindMaxLength = 20;
    public const int DetailMaxLength = 4_000;

    private IntegrityFinding()
    {
        CheckCode = "";
        SubjectKind = "";
        Detail = "{}";
    }

    public Guid Id { get; private set; }

    /// <summary>The check that found it (<see cref="IntegrityChecks"/>).</summary>
    public string CheckCode { get; private set; }

    /// <summary>What it is about: <c>prebill</c>, <c>series</c>, <c>invoice</c>, <c>draft-invoice</c>.</summary>
    public string SubjectKind { get; private set; }

    public Guid SubjectId { get; private set; }

    /// <summary>What disagrees, as JSON of ids, numbers and amounts (≤ 4,000 characters).</summary>
    public string Detail { get; private set; }

    public DateTimeOffset FirstSeenAt { get; private set; }

    public DateTimeOffset LastSeenAt { get; private set; }

    /// <summary>The runs in a row that found it; 1 is pending, 2 or more open.</summary>
    public int Occurrences { get; private set; }

    public DateTimeOffset? ResolvedAt { get; private set; }

    /// <summary>Seen on two runs in a row: it counts, and alerts.</summary>
    public bool Confirmed => Occurrences >= 2;

    public static IntegrityFinding Found(string code, string kind, Guid subject, string detail, DateTimeOffset now) => new()
    {
        Id = Guid.CreateVersion7(),
        CheckCode = code,
        SubjectKind = kind,
        SubjectId = subject,
        Detail = Clip(detail),
        FirstSeenAt = now,
        LastSeenAt = now,
        Occurrences = 1,
    };

    /// <summary>Found again: returns true when this sighting confirms it (the second in a row), the moment to alert.</summary>
    public bool SeenAgain(string detail, DateTimeOffset now)
    {
        Detail = Clip(detail);
        LastSeenAt = now;
        Occurrences++;
        return Occurrences == 2;
    }

    public void Resolve(DateTimeOffset now) => ResolvedAt = now;

    /// <summary>
    /// A detail over the limit is replaced, never cut: a cut document would no longer parse, and the page and the next run read it.
    /// The check caps its own lists well below the limit, so this only guards a future detail.
    /// </summary>
    private static string Clip(string detail) =>
        detail.Length <= DetailMaxLength ? detail : $"{{\"truncated\":true,\"length\":{detail.Length.ToString(System.Globalization.CultureInfo.InvariantCulture)}}}";
}

/// <summary>One run of the integrity check: when, what it read and found, and where each series' gap check got to.</summary>
public sealed class IntegrityCheckRun
{
    private IntegrityCheckRun()
    {
        Marks = "{}";
        Carry = "[]";
    }

    public Guid Id { get; private set; }

    public DateTimeOffset StartedAt { get; private set; }

    public DateTimeOffset? EndedAt { get; private set; }

    /// <summary>Issuances ended and Invoices cancelled from here on were read (the previous run's start, minus a margin).</summary>
    public DateTimeOffset WindowFrom { get; private set; }

    /// <summary>Subjects read: Pre-bills, series and documents.</summary>
    public int Checked { get; private set; }

    /// <summary>Findings seen this run (new or again).</summary>
    public int Found { get; private set; }

    public int Resolved { get; private set; }

    /// <summary>Pre-bills left for the next run because their Time Entries were still being marked.</summary>
    public int Skipped { get; private set; }

    /// <summary>Findings not stored because their check reached its cap of new or open findings (§4 "Bounds").</summary>
    public int Dropped { get; private set; }

    /// <summary>
    /// The Pre-bills this run skipped while their entries were being marked, with the generation being marked, as JSON
    /// (<c>[{"prebillId":…,"generation":…}]</c>): the next run reads them again whatever its window, and reports a generation that
    /// is still not done (<see cref="IntegrityChecks.EntriesStillMarking"/>).
    /// </summary>
    public string Carry { get; private set; }

    public IReadOnlyList<CarriedPrebill> ReadCarry() =>
        System.Text.Json.JsonSerializer.Deserialize<List<CarriedPrebill>>(Carry, CarryJson) ?? [];

    /// <summary>Per series, the highest number whose gaps were checked, as JSON (series id → number); the next run starts above it.</summary>
    public string Marks { get; private set; }

    public IReadOnlyDictionary<Guid, long> ReadMarks() =>
        System.Text.Json.JsonSerializer.Deserialize<Dictionary<Guid, long>>(Marks) ?? [];

    public static IntegrityCheckRun Start(DateTimeOffset windowFrom, IReadOnlyDictionary<Guid, long> marks, DateTimeOffset now) => new()
    {
        Id = Guid.CreateVersion7(),
        StartedAt = now,
        WindowFrom = windowFrom,
        Marks = System.Text.Json.JsonSerializer.Serialize(marks),
    };

    public void End(int @checked, int found, int resolved, int dropped, IReadOnlyList<CarriedPrebill> carry, IReadOnlyDictionary<Guid, long> marks, DateTimeOffset now)
    {
        (Checked, Found, Resolved, Dropped, Skipped, EndedAt) = (@checked, found, resolved, dropped, carry.Count, now);
        Carry = System.Text.Json.JsonSerializer.Serialize(carry, CarryJson);
        Marks = System.Text.Json.JsonSerializer.Serialize(marks);
    }

    private static readonly System.Text.Json.JsonSerializerOptions CarryJson = new(System.Text.Json.JsonSerializerDefaults.Web);
}

/// <summary>A Pre-bill a run skipped while the item-status <see cref="Generation"/> was being applied to its entries.</summary>
public sealed record CarriedPrebill(Guid PrebillId, int Generation);

/// <summary>The checks' codes (docs/specs/billing-integrity-check.md §2), as findings, the API and the screen name them.</summary>
public static class IntegrityChecks
{
    public const string PrebillTotalsSections = "prebill-totals-sections";
    public const string PrebillTotalsPayors = "prebill-totals-payors";
    public const string InvoiceNumberGap = "invoice-number-gap";
    public const string InvoiceHighestIssued = "invoice-highest-issued";
    public const string InvoiceLiveDuplicate = "invoice-live-duplicate";
    public const string IssuanceAmounts = "issuance-amounts";
    public const string DraftInvoiceMismatch = "draft-invoice-mismatch";
    public const string EntriesNotBilled = "entries-not-billed";
    public const string EntriesBilledByCanceled = "entries-billed-by-canceled";
    public const string EntriesStillMarking = "entries-still-marking";

    public static readonly IReadOnlyList<string> All =
    [
        PrebillTotalsSections, PrebillTotalsPayors, InvoiceNumberGap, InvoiceHighestIssued, InvoiceLiveDuplicate, IssuanceAmounts,
        DraftInvoiceMismatch, EntriesNotBilled, EntriesBilledByCanceled, EntriesStillMarking,
    ];
}
