using System.Text.Json;
using LegalDesk.Platform.Migration.Contracts;
using LegalDesk.Platform.Migration.Domain;
using LegalDesk.Platform.Migration.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Platform.Migration.Application;

/// <summary>Stores each run and its summary in the Tenant (ADR-0028), so the product can show the Migration Report.</summary>
internal sealed class MigrationRunLog(MigrationDbContext db, TimeProvider clock) : IMigrationRunLog
{
    internal static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public async Task<Guid> StartAsync(string kind, CancellationToken ct)
    {
        var run = new MigrationRun { Id = Guid.NewGuid(), Kind = kind, StartedAt = clock.GetUtcNow() };
        db.Runs.Add(run);
        await db.SaveChangesAsync(ct);
        db.ChangeTracker.Clear();
        return run.Id;
    }

    public async Task FinishAsync(Guid runId, PreloadReport report, IReadOnlyCollection<IntentionalDivergence> divergences, CancellationToken ct)
    {
        var run = await db.Runs.SingleAsync(r => r.Id == runId, ct);
        var summary = Summarize(report, divergences);
        run.Summary = JsonSerializer.Serialize(summary, Json);
        run.Ready = summary.Ready;
        run.FinishedAt = clock.GetUtcNow();
        await db.SaveChangesAsync(ct);
        db.ChangeTracker.Clear();
    }

    /// <summary>Counts and codes from the report; legacy IDs only for the rows left behind (ADR-0025).</summary>
    internal static RunSummary Summarize(PreloadReport report, IReadOnlyCollection<IntentionalDivergence> divergences)
    {
        var decided = divergences.GroupBy(d => d.Code, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.First().DecidedIn, StringComparer.Ordinal);
        static Dictionary<string, long> ByCode(IEnumerable<Finding> findings) =>
            findings.GroupBy(f => f.Code, StringComparer.Ordinal).OrderBy(g => g.Key, StringComparer.Ordinal).ToDictionary(g => g.Key, g => (long)g.Count(), StringComparer.Ordinal);

        var entities = report.Entities.OrderBy(e => e.Key, StringComparer.Ordinal).ToDictionary(e => e.Key, e => new EntitySummary
        {
            Read = e.Value.Read,
            Created = e.Value.Created,
            Updated = e.Value.Updated,
            Merged = e.Value.Merged,
            RowForRow = e.Value.RowForRow,
            Problems = ByCode(e.Value.Problems),
            ProblemIds = e.Value.Problems.GroupBy(p => p.Code, StringComparer.Ordinal).ToDictionary(
                g => g.Key,
                g => g.Select(p => p.LegacyId).Order(StringComparer.Ordinal).Take(EntitySummary.MaxProblemIds).ToList(),
                StringComparer.Ordinal),
            Issues = ByCode(e.Value.Issues),
            Warnings = ByCode(e.Value.Warnings),
            Totals = e.Value.Totals.OrderBy(t => t.Key, StringComparer.Ordinal).ToDictionary(t => t.Key, t => t.Value, StringComparer.Ordinal),
        }, StringComparer.Ordinal);

        return new RunSummary
        {
            Ready = report.Ready,
            Entities = entities,
            LegacyTables = report.LegacyTables.OrderBy(t => t.Key, StringComparer.Ordinal).ToDictionary(t => t.Key, t => new TableSummary
            {
                Rows = t.Value.Rows,
                Archived = t.Value.Archived,
                Updated = t.Value.Updated,
                Unchanged = t.Value.Unchanged,
                DeletedInSource = t.Value.DeletedInSource,
                MappedColumns = [.. t.Value.MappedColumns],
                ArchivedOnlyColumns = [.. t.Value.ArchivedOnlyColumns],
            }, StringComparer.Ordinal),
            Divergences = entities
                .SelectMany(e => e.Value.Warnings.Select(w => new DivergenceSummary(w.Key, e.Key, w.Value, decided.GetValueOrDefault(w.Key))))
                .OrderBy(d => d.Code, StringComparer.Ordinal).ThenBy(d => d.Entity, StringComparer.Ordinal)
                .ToList(),
        };
    }
}
