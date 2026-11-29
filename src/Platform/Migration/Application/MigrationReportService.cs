using System.Text.Json;
using LegalDesk.Platform.Migration.Contracts;
using LegalDesk.Platform.Migration.Domain;
using LegalDesk.Platform.Migration.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Platform.Migration.Application;

/// <summary>
/// The Migration Report (ADR-0028): each run's reconciliation, Data Issues by code, Intentional Divergences and problems,
/// read from the stored runs, and the Tenant's sign-off of a Pre-load or Delta run.
/// </summary>
internal sealed class MigrationReportService(MigrationDbContext db, TimeProvider clock)
{
    public const int MaxNameLength = 200;
    public const int MaxNoteLength = 2000;

    public async Task<MigrationReportView> ReportAsync(CancellationToken ct)
    {
        var runs = await db.Runs.AsNoTracking().OrderByDescending(r => r.StartedAt).ToListAsync(ct);
        var acceptances = await db.Acceptances.AsNoTracking().ToDictionaryAsync(a => a.RunId, ct);
        var latest = runs.FirstOrDefault(r => r.FinishedAt is not null && r.Kind != MigrationRunKind.ArchiveOnly);
        return new MigrationReportView(
            latest is null ? null : View(latest, runs, acceptances.GetValueOrDefault(latest.Id)),
            runs.Select(r => new MigrationRunListItem(r.Id, r.Kind, r.StartedAt, r.FinishedAt, r.Ready, AcceptanceView.Of(acceptances.GetValueOrDefault(r.Id)))).ToList());
    }

    public async Task<MigrationRunView?> RunAsync(Guid id, CancellationToken ct)
    {
        var runs = await db.Runs.AsNoTracking().ToListAsync(ct);
        return runs.FirstOrDefault(r => r.Id == id) is { } run
            ? View(run, runs, await db.Acceptances.AsNoTracking().FirstOrDefaultAsync(a => a.RunId == id, ct))
            : null;
    }

    /// <summary>
    /// The legacy IDs of a run's rows left behind, as CSV for Excel (semicolons, BOM added by the endpoint): entity, problem
    /// code, legacy ID. Codes and legacy IDs only (ADR-0025); up to the 1,000 per code the run keeps.
    /// </summary>
    public async Task<string?> ProblemsCsvAsync(Guid id, CancellationToken ct)
    {
        if (await db.Runs.AsNoTracking().FirstOrDefaultAsync(r => r.Id == id, ct) is not { } run)
        {
            return null;
        }

        var csv = new System.Text.StringBuilder("entity;problem;legacy_id\r\n");
        foreach (var (entity, summary) in Read(run.Summary).Entities)
        {
            foreach (var (code, ids) in summary.ProblemIds.OrderBy(p => p.Key, StringComparer.Ordinal))
            {
                foreach (var legacyId in ids)
                {
                    csv.Append(entity).Append(';').Append(code).Append(";\"").Append(legacyId.Replace("\"", "\"\"", StringComparison.Ordinal)).Append("\"\r\n");
                }
            }
        }

        return csv.ToString();
    }

    public async Task<(AcceptOutcome Outcome, MigrationRunView? Run)> AcceptAsync(Guid id, AcceptReport request, string user, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.Name))
        {
            return (AcceptOutcome.NameRequired, null);
        }

        if (request.Name.Trim().Length > MaxNameLength || request.Role?.Trim().Length > MaxNameLength || request.Note?.Trim().Length > MaxNoteLength)
        {
            return (AcceptOutcome.TooLong, null);
        }

        var runs = await db.Runs.AsNoTracking().ToListAsync(ct);
        if (runs.FirstOrDefault(r => r.Id == id) is not { } run)
        {
            return (AcceptOutcome.NotFound, null);
        }

        var existing = await db.Acceptances.AsNoTracking().FirstOrDefaultAsync(a => a.RunId == id, ct);
        if (BlockedBy(run, runs, existing) is not null)
        {
            return (AcceptOutcome.NotAcceptable, View(run, runs, existing));
        }

        var acceptance = new MigrationReportAcceptance
        {
            Id = Guid.NewGuid(),
            RunId = id,
            AcceptedBy = user,
            SignerName = request.Name.Trim(),
            SignerRole = string.IsNullOrWhiteSpace(request.Role) ? null : request.Role.Trim(),
            Note = string.IsNullOrWhiteSpace(request.Note) ? null : request.Note.Trim(),
            AcceptedAt = clock.GetUtcNow(),
        };
        db.Acceptances.Add(acceptance);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            // Someone accepted the same run a moment earlier: theirs stands (one sign-off per run).
            db.ChangeTracker.Clear();
            var winner = await db.Acceptances.AsNoTracking().FirstOrDefaultAsync(a => a.RunId == id, ct);
            return winner is null ? throw new InvalidOperationException("The acceptance could not be saved.") : (AcceptOutcome.NotAcceptable, View(run, runs, winner));
        }

        return (AcceptOutcome.Accepted, View(run, runs, acceptance));
    }

    /// <summary>
    /// Why a run can't be signed, or null when it can. Only the latest Pre-load or Delta, finished with no row left behind,
    /// and once: a Readiness Scan is a check before the Cutover, not the report of a migration. A newer Pre-load or Delta
    /// blocks it even while running or after it stopped part-way, because it has already rewritten data.
    /// </summary>
    internal static string? BlockedBy(MigrationRun run, IReadOnlyCollection<MigrationRun> runs, MigrationReportAcceptance? acceptance)
    {
        static bool Migrates(MigrationRun r) => r.Kind is MigrationRunKind.PreLoad or MigrationRunKind.Delta;
        if (acceptance is not null)
        {
            return "already-accepted";
        }

        if (!Migrates(run))
        {
            return run.Kind == MigrationRunKind.ReadinessScan ? "readiness-scan" : "not-a-migration";
        }

        if (run.FinishedAt is null)
        {
            return "unfinished";
        }

        if (run.Ready != true)
        {
            return "not-ready";
        }

        var newer = runs.Where(r => Migrates(r) && r.Id != run.Id && r.StartedAt > run.StartedAt).ToList();
        return newer.Any(r => r.FinishedAt is not null) ? "newer-run"
            : newer.Count > 0 ? "run-in-progress"
            : null;
    }

    private static MigrationRunView View(MigrationRun run, IReadOnlyCollection<MigrationRun> runs, MigrationReportAcceptance? acceptance)
    {
        var summary = Read(run.Summary);
        var archives = run.Kind != MigrationRunKind.ReadinessScan; // a Readiness Scan counts the tables without copying them
        return new MigrationRunView(
            run.Id, run.Kind, run.StartedAt, run.FinishedAt, run.Ready,
            summary.Entities.Where(e => e.Key != ArchiveEntity).Select(e => new EntityReconciliation(
                e.Key, e.Value.Read, e.Value.Created, e.Value.Updated, e.Value.Merged, e.Value.Problems.Values.Sum(),
                e.Value.RowForRow ? e.Value.Read == e.Value.Created + e.Value.Updated + e.Value.Merged + e.Value.Problems.Values.Sum() : null,
                e.Value.Totals)).ToList(),
            summary.LegacyTables.Select(t => new TableReconciliation(
                t.Key, t.Value.Rows, t.Value.Archived, t.Value.Updated, t.Value.Unchanged, t.Value.DeletedInSource,
                archives ? t.Value.Archived + t.Value.Updated + t.Value.Unchanged == t.Value.Rows : null,
                t.Value.MappedColumns, t.Value.ArchivedOnlyColumns)).ToList(),
            summary.Entities.SelectMany(e => e.Value.Problems.Select(p => new FindingCount(
                e.Key, p.Key, p.Value, e.Value.ProblemIds.GetValueOrDefault(p.Key) ?? []))).ToList(),
            summary.Entities.SelectMany(e => e.Value.Issues.Select(i => new FindingCount(e.Key, i.Key, i.Value, []))).ToList(),
            summary.Divergences,
            AcceptanceView.Of(acceptance),
            BlockedBy(run, runs, acceptance));
    }

    /// <summary>The archive step's own counts are per legacy table, so it has no line in the entity reconciliation.</summary>
    private const string ArchiveEntity = "archive";

    private static RunSummary Read(string json)
    {
        try
        {
            return JsonSerializer.Deserialize<RunSummary>(json, MigrationRunLog.Json) ?? new RunSummary();
        }
        catch (JsonException)
        {
            return new RunSummary();
        }
    }
}

internal sealed record AcceptReport(string? Name, string? Role, string? Note);

internal enum AcceptOutcome
{
    Accepted,
    NotFound,
    NotAcceptable,
    NameRequired,
    TooLong,
}

public sealed record MigrationReportView(MigrationRunView? Latest, IReadOnlyList<MigrationRunListItem> Runs);

public sealed record MigrationRunListItem(Guid Id, string Kind, DateTimeOffset StartedAt, DateTimeOffset? FinishedAt, bool? Ready, AcceptanceView? Acceptance);

/// <summary>
/// One run as the report shows it. <paramref name="AcceptBlockedBy"/> says why it can't be signed (<c>already-accepted</c>,
/// <c>readiness-scan</c>, <c>not-a-migration</c>, <c>unfinished</c>, <c>not-ready</c>, <c>newer-run</c>,
/// <c>run-in-progress</c>), or is null.
/// </summary>
public sealed record MigrationRunView(
    Guid Id, string Kind, DateTimeOffset StartedAt, DateTimeOffset? FinishedAt, bool? Ready,
    IReadOnlyList<EntityReconciliation> Reconciliation,
    IReadOnlyList<TableReconciliation> LegacyTables,
    IReadOnlyList<FindingCount> Problems,
    IReadOnlyList<FindingCount> DataIssues,
    IReadOnlyList<DivergenceSummary> Divergences,
    AcceptanceView? Acceptance,
    string? AcceptBlockedBy);

/// <summary>
/// Rows read = created + updated + merged + not migrated (rows with a problem); <paramref name="Balanced"/> when they add up,
/// null for records rebuilt from the legacy rows rather than one per row (see <c>EntityReport.RowForRow</c>).
/// </summary>
public sealed record EntityReconciliation(
    string Entity, long Read, long Created, long Updated, long Merged, long NotMigrated, bool? Balanced, IReadOnlyDictionary<string, long> Totals);

/// <summary>Rows read = archived + updated + unchanged. <paramref name="Balanced"/> is null for a Readiness Scan, which copies nothing.</summary>
public sealed record TableReconciliation(
    string Table, long Rows, long Archived, long Updated, long Unchanged, long DeletedInSource, bool? Balanced,
    IReadOnlyList<string> MappedColumns, IReadOnlyList<string> ArchivedOnlyColumns);

public sealed record FindingCount(string Entity, string Code, long Count, IReadOnlyList<string> LegacyIds);

public sealed record AcceptanceView(string AcceptedBy, string SignerName, string? SignerRole, string? Note, DateTimeOffset AcceptedAt)
{
    internal static AcceptanceView? Of(MigrationReportAcceptance? a) =>
        a is null ? null : new AcceptanceView(a.AcceptedBy, a.SignerName, a.SignerRole, a.Note, a.AcceptedAt);
}
