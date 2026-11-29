namespace LegalDesk.Platform.Migration.Domain;

/// <summary>
/// One Readiness Scan, Pre-load or Delta run of the Tenant (ADR-0028): when it ran, whether it left rows behind, and its
/// summary (<see cref="RunSummary"/> as JSON), which the Migration Report shows. Never deleted. Legacy Archive rows point
/// to the run that last wrote them.
/// </summary>
public sealed class MigrationRun
{
    public Guid Id { get; init; }

    /// <summary>A <see cref="Contracts.MigrationRunKind"/> value.</summary>
    public required string Kind { get; init; }

    public DateTimeOffset StartedAt { get; init; }

    /// <summary>Null while the run is going, or when it stopped before the end (it then has no summary).</summary>
    public DateTimeOffset? FinishedAt { get; set; }

    /// <summary>True when no row was left behind: nothing blocks the Cutover. Null until the run finishes.</summary>
    public bool? Ready { get; set; }

    public string Summary { get; set; } = "{}";
}

/// <summary>
/// The Tenant's sign-off of a Migration Report (ADR-0028): who was signed in, the name they typed, when, and which run.
/// Immutable: there is no update or delete.
/// </summary>
public sealed class MigrationReportAcceptance
{
    public Guid Id { get; init; }
    public Guid RunId { get; init; }

    /// <summary>The signed-in User (their user name).</summary>
    public required string AcceptedBy { get; init; }

    /// <summary>The name the User typed to sign.</summary>
    public required string SignerName { get; init; }

    public string? SignerRole { get; init; }
    public string? Note { get; init; }
    public DateTimeOffset AcceptedAt { get; init; }
}

/// <summary>
/// What a run did, stored with it (ADR-0028). Counts, codes and the legacy IDs of rows left behind only (ADR-0025): the
/// Data Issues list holds the details.
/// </summary>
public sealed record RunSummary
{
    public bool Ready { get; init; }

    /// <summary>Per entity (<c>person</c>, <c>client</c>, <c>matter</c>, <c>archive</c>…).</summary>
    public Dictionary<string, EntitySummary> Entities { get; init; } = [];

    /// <summary>Per legacy table, <c>SCHEMA.TABLE</c>.</summary>
    public Dictionary<string, TableSummary> LegacyTables { get; init; } = [];

    /// <summary>The warnings that occurred, each with the decision behind it (null when no step declares the code).</summary>
    public List<DivergenceSummary> Divergences { get; init; } = [];
}

public sealed record EntitySummary
{
    public long Read { get; init; }
    public long Created { get; init; }
    public long Updated { get; init; }
    public long Merged { get; init; }

    /// <summary>False when the new records are rebuilt from the legacy rows, not one per row: no row-for-row check.</summary>
    public bool RowForRow { get; init; } = true;

    /// <summary>Rows left behind, by problem code.</summary>
    public Dictionary<string, long> Problems { get; init; } = [];

    /// <summary>Their legacy IDs, by problem code (the first <see cref="MaxProblemIds"/> of each), to fix them in the legacy system.</summary>
    public Dictionary<string, List<string>> ProblemIds { get; init; } = [];

    /// <summary>Data Issues raised, by code.</summary>
    public Dictionary<string, long> Issues { get; init; } = [];

    /// <summary>Intentional Divergences applied, by warning code.</summary>
    public Dictionary<string, long> Warnings { get; init; } = [];

    /// <summary>Control totals read back from the new database, e.g. <c>status:Open</c>.</summary>
    public Dictionary<string, long> Totals { get; init; } = [];

    public const int MaxProblemIds = 1_000;
}

public sealed record TableSummary
{
    public long Rows { get; init; }
    public long Archived { get; init; }
    public long Updated { get; init; }
    public long Unchanged { get; init; }
    public long DeletedInSource { get; init; }
    public List<string> MappedColumns { get; init; } = [];
    public List<string> ArchivedOnlyColumns { get; init; } = [];
}

public sealed record DivergenceSummary(string Code, string Entity, long Count, string? DecidedIn);
