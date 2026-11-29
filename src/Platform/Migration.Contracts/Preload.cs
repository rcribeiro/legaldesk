using System.Collections.Concurrent;

namespace LegalDesk.Platform.Migration.Contracts;

/// <summary>
/// One module's part of the Pre-load (ADR-0017): reads its legacy tables and writes its new tables, following its
/// Legacy → New Mapping Spec (ADR-0016). Must be re-runnable: rows are matched by legacy key and updated, never duplicated.
/// </summary>
public interface IPreloadStep
{
    /// <summary>Short name used in reports, e.g. <c>legal.clients-matters</c>.</summary>
    string Name { get; }

    /// <summary>Steps run in ascending order (a step may depend on rows an earlier one wrote).</summary>
    int Order { get; }

    /// <summary>Runs inside a scope for the target Tenant. In a dry run it reads and checks everything but writes nothing.</summary>
    Task RunAsync(PreloadContext context, CancellationToken cancellationToken);

    /// <summary>
    /// The legacy columns this step maps into the new model, as <c>SCHEMA.TABLE.COLUMN</c> (upper case). Every other column
    /// is "archived only" in the coverage report (ADR-0029).
    /// </summary>
    IReadOnlyCollection<string> MappedColumns => [];

    /// <summary>
    /// The legacy tables this module takes over, archived with every column (ADR-0030): the ones it maps, its entities'
    /// child tables (even not mapped yet) and their SISJURI v11 counterparts. <c>TABLE</c> means the LegalDesk 12 schema;
    /// <c>SCHEMA.TABLE</c> any other (e.g. <c>RCR.CLIENTE</c>). Tables of <see cref="MappedColumns"/> are included anyway.
    /// </summary>
    IReadOnlyCollection<string> ArchivedTables => [];

    /// <summary>
    /// The Intentional Divergences behind every warning code this step reports (glossary; ADR-0028): the Migration Report
    /// explains each one that occurred. A warning code no step declares fails <c>IntentionalDivergenceCatalogueTests</c>.
    /// </summary>
    IReadOnlyCollection<IntentionalDivergence> Divergences => [];
}

/// <summary>Read access to the legacy database. Implementations never log row contents.</summary>
public interface ILegacySource
{
    /// <summary>The schema that owns the LegalDesk 12 tables, e.g. LDESK.</summary>
    string Schema { get; }

    /// <summary>Runs a read-only query; each row is a dictionary keyed by upper-case column name.</summary>
    IAsyncEnumerable<IReadOnlyDictionary<string, object?>> QueryAsync(string sql, CancellationToken cancellationToken);

    /// <summary>
    /// Every table the login can read in the legacy schemas, with its columns and primary key (ADR-0029). When
    /// <paramref name="schemas"/> is empty, every schema except the database's own.
    /// </summary>
    Task<IReadOnlyList<LegacyTable>> ListTablesAsync(IReadOnlyCollection<string> schemas, CancellationToken cancellationToken);

    /// <summary>The exact number of rows in a table.</summary>
    Task<long> CountAsync(LegacyTable table, CancellationToken cancellationToken);

    /// <summary>
    /// Every row of a table, with every column as exact text (see <see cref="LegacyRow"/>). Rows are streamed, never held
    /// together in memory.
    /// </summary>
    IAsyncEnumerable<LegacyRow> ReadTableAsync(LegacyTable table, CancellationToken cancellationToken);
}

/// <summary>A legacy table: its columns in order, its primary key (empty when it has none) and the database's estimates.</summary>
public sealed record LegacyTable(
    string Schema, string Name, IReadOnlyList<LegacyColumn> Columns, IReadOnlyList<string> PrimaryKey, long? EstimatedRows, long? EstimatedBytes)
{
    public string FullName => $"{Schema}.{Name}";

    /// <summary>Columns whose type the archive cannot read (reported as problems, so nothing is lost silently).</summary>
    public IEnumerable<LegacyColumn> Unsupported => Columns.Where(c => c.Kind == LegacyColumnKind.Unsupported);
}

public sealed record LegacyColumn(string Name, string DatabaseType, LegacyColumnKind Kind);

public enum LegacyColumnKind
{
    /// <summary>Kept as text: numbers as exact decimals, dates and timestamps as ISO 8601, strings and CLOBs as they are.</summary>
    Text,
    /// <summary>Bytes (BLOB, LONG RAW, RAW): stored in object storage, referenced from the row.</summary>
    Binary,
    /// <summary>A type the archive cannot read yet.</summary>
    Unsupported,
}

/// <summary>One legacy row: every text column (null when NULL) and every non-null binary column.</summary>
public sealed record LegacyRow(IReadOnlyDictionary<string, string?> Values, IReadOnlyDictionary<string, byte[]> Binaries);

public sealed class PreloadContext(
    ILegacySource source, bool dryRun, PreloadReport report, IReadOnlyCollection<string>? archiveTables = null, Action<string>? progress = null,
    Guid? runId = null)
{
    /// <summary>The Migration Run this step is part of (stored in the Tenant, ADR-0028); rows a step writes can point to it.</summary>
    public Guid RunId { get; } = runId ?? Guid.NewGuid();

    /// <summary>Reports progress to the operator (table names and counts only, never values).</summary>
    public void Progress(string message) => progress?.Invoke(message);

    /// <summary>The legacy tables to archive, as <c>SCHEMA.TABLE</c> (ADR-0030): what every step declares.</summary>
    public IReadOnlyCollection<string> ArchiveTables { get; } = archiveTables ?? [];

    public ILegacySource Source { get; } = source;
    public bool DryRun { get; } = dryRun;
    public PreloadReport Report { get; } = report;
}

/// <summary>
/// What a Pre-load did, per entity: counts, problem and warning codes, and the legacy IDs involved. It must never contain
/// personal data (names, tax IDs, addresses, free text): it is shared with engineering and AI agents (ADR-0025).
/// </summary>
public sealed class PreloadReport
{
    public ConcurrentDictionary<string, EntityReport> Entities { get; } = new(StringComparer.Ordinal);

    public EntityReport For(string entity) => Entities.GetOrAdd(entity, _ => new EntityReport());

    /// <summary>Per legacy table (<c>SCHEMA.TABLE</c>): volume, archive counts and column coverage (ADR-0029).</summary>
    public ConcurrentDictionary<string, LegacyTableReport> LegacyTables { get; } = new(StringComparer.Ordinal);

    /// <summary>True when no row was skipped: the Readiness Scan is clean.</summary>
    public bool Ready => Entities.Values.All(e => e.Problems.IsEmpty);
}

/// <summary>What happened to one legacy table. Names and counts only, never values (ADR-0025).</summary>
public sealed class LegacyTableReport
{
    public long Rows { get; set; }
    public long? EstimatedBytes { get; set; }
    public long Archived { get; set; }
    public long Unchanged { get; set; }
    public long Updated { get; set; }
    public long DeletedInSource { get; set; }
    public IReadOnlyList<string> Columns { get; set; } = [];
    public IReadOnlyList<string> MappedColumns { get; set; } = [];
    public IReadOnlyList<string> ArchivedOnlyColumns => Columns.Except(MappedColumns, StringComparer.Ordinal).ToList();
}

public sealed class EntityReport
{
    private long _read;
    private long _created;
    private long _updated;
    private long _merged;

    public long Read => _read;
    public long Created => _created;
    public long Updated => _updated;

    /// <summary>
    /// Rows read that resolve to a record the Tenant merged into another (ADR-0028): migrated before, now part of the kept
    /// record. They are accounted for in the reconciliation, neither created nor updated.
    /// </summary>
    public long Merged => _merged;

    /// <summary>
    /// False when the new records are rebuilt from the legacy rows rather than written one per row (e.g. a Professional's
    /// periods, rebuilt from its monthly history): the Migration Report then shows the counts without the row-for-row check.
    /// The legacy rows themselves are still accounted for in the Legacy Archive.
    /// </summary>
    public bool RowForRow { get; set; } = true;

    /// <summary>Rows not migrated, as (problem code, legacy ID). They block the Cutover: fix them in the source first.</summary>
    public ConcurrentBag<Finding> Problems { get; } = [];

    /// <summary>Rows migrated with an Intentional Divergence, as (warning code, legacy ID).</summary>
    public ConcurrentBag<Finding> Warnings { get; } = [];

    /// <summary>
    /// Rows migrated with imperfect legacy data, each raised as a Data Issue the Tenant owns (ADR-0028), as (code, legacy ID).
    /// They do not block the Cutover.
    /// </summary>
    public ConcurrentBag<Finding> Issues { get; } = [];

    /// <summary>Reconciliation totals in the new database, e.g. <c>status:Open</c> → 120.</summary>
    public ConcurrentDictionary<string, long> Totals { get; } = new(StringComparer.Ordinal);

    public void CountRead() => Interlocked.Increment(ref _read);
    public void AddRead(long rows) => Interlocked.Add(ref _read, rows);
    public void AddCreated(long rows) => Interlocked.Add(ref _created, rows);
    public void AddUpdated(long rows) => Interlocked.Add(ref _updated, rows);
    public void CountCreated() => Interlocked.Increment(ref _created);
    public void CountUpdated() => Interlocked.Increment(ref _updated);
    public void CountMerged() => Interlocked.Increment(ref _merged);
    /// <summary>
    /// Identifying text for rows with problems (e.g. name and tax ID), so the person who holds the copy can find and fix them
    /// in the source. Personal data: written only to the local details file, never to the report or the console (ADR-0025).
    /// </summary>
    public ConcurrentDictionary<Finding, string> LocalDetails { get; } = new();

    public void Problem(string code, string legacyId, string? localDetail = null)
    {
        var finding = new Finding(code, legacyId);
        Problems.Add(finding);
        if (localDetail is not null)
        {
            LocalDetails[finding] = localDetail;
        }
    }

    public void Count(string total) => Totals.AddOrUpdate(total, 1, (_, n) => n + 1);
    public void Warning(string code, string legacyId) => Warnings.Add(new(code, legacyId));
    public void Issue(string code, string legacyId) => Issues.Add(new(code, legacyId));
}

/// <summary>A problem or warning: a stable code and the legacy primary key. Never a name or a value.</summary>
public sealed record Finding(string Code, string LegacyId);
