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
}

/// <summary>Read access to the legacy database. Implementations never log row contents.</summary>
public interface ILegacySource
{
    /// <summary>The schema that owns the LegalDesk 12 tables, e.g. LDESK.</summary>
    string Schema { get; }

    /// <summary>Runs a read-only query; each row is a dictionary keyed by upper-case column name.</summary>
    IAsyncEnumerable<IReadOnlyDictionary<string, object?>> QueryAsync(string sql, CancellationToken cancellationToken);
}

public sealed class PreloadContext(ILegacySource source, bool dryRun, PreloadReport report)
{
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

    /// <summary>True when no row was skipped: the Readiness Scan is clean.</summary>
    public bool Ready => Entities.Values.All(e => e.Problems.IsEmpty);
}

public sealed class EntityReport
{
    private long _read;
    private long _created;
    private long _updated;

    public long Read => _read;
    public long Created => _created;
    public long Updated => _updated;

    /// <summary>Rows not migrated, as (problem code, legacy ID). Each needs a cleansing rule or a decision.</summary>
    public ConcurrentBag<Finding> Problems { get; } = [];

    /// <summary>Rows migrated with an Intentional Divergence or a dropped value, as (warning code, legacy ID).</summary>
    public ConcurrentBag<Finding> Warnings { get; } = [];

    /// <summary>Reconciliation totals in the new database, e.g. <c>status:Open</c> → 120.</summary>
    public ConcurrentDictionary<string, long> Totals { get; } = new(StringComparer.Ordinal);

    public void CountRead() => Interlocked.Increment(ref _read);
    public void CountCreated() => Interlocked.Increment(ref _created);
    public void CountUpdated() => Interlocked.Increment(ref _updated);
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
}

/// <summary>A problem or warning: a stable code and the legacy primary key. Never a name or a value.</summary>
public sealed record Finding(string Code, string LegacyId);
