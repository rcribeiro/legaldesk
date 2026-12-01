using System.Diagnostics.Metrics;
using LegalDesk.Modules.Legal.Contracts;
using LegalDesk.Modules.TimeExpense.Domain;
using LegalDesk.Modules.TimeExpense.Infrastructure;
using LegalDesk.Platform.Jobs.Contracts;
using LegalDesk.Platform.Migration.Contracts;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace LegalDesk.Modules.TimeExpense.Application;

/// <summary>
/// The Matter review route read model (ADR-0053 §3; docs/specs/time-review-by-matter.md §3.1, §4): rewritten per Matter when
/// Legal saves one (≤ 22 rows), and reconciled with Legal's Matters page by page (1,000 ids, keyset) by the nightly job and the
/// Pre-load. Never a source of truth: a stale row can only hide or show a line on Revisão por caso.
/// </summary>
internal sealed partial class MatterReviewRoutes(TimeExpenseDbContext db, IMatterDirectory matters, ILogger<MatterReviewRoutes> logger)
{
    private const int PageSize = 1_000;

    private static readonly Counter<long> Repaired =
        new Meter("LegalDesk.TimeExpense").CreateCounter<long>("time_review.route_repaired", description: "Matters whose review route the reconciliation rewrote");

    /// <summary>Replaces the route rows of these Matters with what Legal has now.</summary>
    public async Task RewriteAsync(IReadOnlyCollection<MatterReviewers> changed, CancellationToken ct)
    {
        foreach (var chunk in changed.Chunk(500)) // Oracle allows at most 1,000 values in an IN list
        {
            var ids = chunk.Select(m => m.MatterId).ToList();
            await using var transaction = await db.Database.BeginTransactionAsync(ct);
            await db.MatterReviewRoutes.Where(r => ids.Contains(r.MatterId)).ExecuteDeleteAsync(ct);
            db.MatterReviewRoutes.AddRange(chunk.SelectMany(MatterReviewRoute.Of));
            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
            db.ChangeTracker.Clear();
        }
    }

    /// <summary>
    /// Compares every Matter's route with its rows and rewrites the Matters that differ, a page of 1,000 Matters at a time (3,000
    /// pages at the largest Tenant: one query on Legal's side and one here per page). Returns the Matters repaired.
    /// </summary>
    public async Task<int> ReconcileAsync(CancellationToken ct, Action<int>? progress = null)
    {
        var repaired = 0;
        Guid? after = null;
        while (true)
        {
            var page = await matters.ReviewersAfterAsync(after, PageSize, ct);
            if (page.Count == 0)
            {
                break;
            }

            after = page[^1].MatterId;
            var ids = page.Select(m => m.MatterId).ToList();
            var rows = (await db.MatterReviewRoutes.AsNoTracking().Where(r => ids.Contains(r.MatterId)).ToListAsync(ct)).ToLookup(r => r.MatterId);
            var differ = page.Where(m => !Same(MatterReviewRoute.Of(m).ToList(), rows[m.MatterId].ToList())).ToList();
            if (differ.Count > 0)
            {
                await RewriteAsync(differ, ct);
                repaired += differ.Count;
            }

            progress?.Invoke(repaired);
        }

        if (repaired > 0)
        {
            Repaired.Add(repaired);
            LogRepaired(logger, repaired);
        }

        return repaired;
    }

    private static bool Same(List<MatterReviewRoute> expected, List<MatterReviewRoute> actual) =>
        expected.Count == actual.Count && expected.All(e => actual.Any(a => a.SameAs(e)));

    [LoggerMessage(Level = LogLevel.Warning, Message = "Matter review route: {Count} Matter(s) repaired by the reconciliation")]
    private static partial void LogRepaired(ILogger logger, int count);
}

/// <summary>Legal's Matter saves keep the route (ADR-0053 §3).</summary>
internal sealed class MatterReviewRouteHandler(MatterReviewRoutes routes) : IMatterReviewRouteHandler
{
    public Task OnMatterReviewersChangedAsync(IReadOnlyCollection<MatterReviewers> matters, CancellationToken ct) => routes.RewriteAsync(matters, ct);
}

/// <summary>The nightly reconciliation of the Matter review route, per Tenant on the worker (ADR-0047): &lt; 10 min at 3 million Matters.</summary>
internal sealed class MatterReviewRouteReconciliation(MatterReviewRoutes routes) : IPeriodicJob
{
    public string Name => "time-expense.matter-review-route";

    public TimeSpan Interval => TimeSpan.FromHours(24);

    public Task RunAsync(CancellationToken cancellationToken) => routes.ReconcileAsync(cancellationToken);
}

/// <summary>Pre-load: the route rebuilt from the migrated Matters after Legal's step 205 (docs/specs/time-review-by-matter.md §6).</summary>
internal sealed class MatterReviewRoutePreload(MatterReviewRoutes routes) : IPreloadStep
{
    public string Name => "time-expense.matter-review-route";

    public int Order => 206;

    public async Task RunAsync(PreloadContext context, CancellationToken ct)
    {
        if (context.DryRun)
        {
            return; // nothing of its own to check: a read model of the Matters
        }

        var report = context.Report.For("matter-review-route");
        report.RowForRow = false;
        report.AddUpdated(await routes.ReconcileAsync(ct));
    }
}
