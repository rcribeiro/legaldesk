using LegalDesk.Modules.Billing.Contracts;
using LegalDesk.Modules.Billing.Domain;
using LegalDesk.Modules.Billing.Infrastructure;
using LegalDesk.Modules.Legal.Contracts;
using LegalDesk.Modules.TimeExpense.Contracts;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace LegalDesk.Modules.Billing.Application;

/// <summary>
/// The Coverage Check (ADR-0045 §2, owner decision 2026-11-30: the firm must never lose billing because a Matter isn't
/// covered): every Matter, kind and month with unbilled billable work that no Billing Arrangement covers gets an open
/// <see cref="BillingIssue.NotCovered"/>; one whose work is now covered, or no longer unbilled, is resolved. The full check (all
/// Matters) also gives a Matter that never had coverage its own arrangement, with an issue saying so. Runs nightly in the Worker
/// and on request (queued for the Worker), and for one Matter whenever work is recorded on it or leaves it.
/// </summary>
internal sealed partial class CoverageCheck(
    BillingDbContext db, IUnbilledWork work, IMatterDirectory matters, MatterBillingSetup setup, BillingClock clock, ILogger<CoverageCheck> logger)
{
    public const string SystemUser = "coverage-check";

    /// <summary>Checks these Matters (all when null); returns the open issues found. Safe to run twice at once.</summary>
    public async Task<CoverageCheckResult> CheckAsync(IReadOnlyCollection<Guid>? matterIds, string user, CancellationToken ct)
    {
        if (matterIds is null)
        {
            await RepairMattersWithoutCoverageAsync(ct);
            await RepairChildrenAsync(user, ct);

            // The month turned: the stored statuses become this month's (the list only reads them).
            var month = Months.Start(clock.Today);
            if (await db.Arrangements.AnyAsync(a => a.StatusMonth != month, ct))
            {
                await db.RefreshStatusAsync(db.Arrangements, month, force: false, ct);
            }
        }

        var unbilled = await work.UnbilledMonthsAsync(matterIds, ct);
        var uncovered = await UncoveredAsync(unbilled, ct);
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                return await RecordAsync(matterIds, uncovered, user, ct);
            }
            catch (DbUpdateException) when (attempt < 3)
            {
                // Another check (a save on the same Matter and month) inserted the same issue first: read again and update it.
                db.ChangeTracker.Clear();
            }
        }
    }

    private async Task<CoverageCheckResult> RecordAsync(
        IReadOnlyCollection<Guid>? matterIds, IReadOnlyList<(Guid MatterId, ItemKind Kind, DateOnly Month, int Items, DateTimeOffset? ChangedAt)> uncovered, string user, CancellationToken ct)
    {
        var now = clock.Now;

        // Only the issues that matter here: the open and dismissed ones in scope (either is resolved when its gap closes), and
        // those (of any state) for the months found uncovered.
        var existing = new Dictionary<(Guid, ItemKind, DateOnly), BillingIssue>();
        var open = db.Issues.Where(i => i.Code == BillingIssue.NotCovered && (i.State == BillingIssueState.Open || i.State == BillingIssueState.Dismissed));
        foreach (var chunk in (matterIds ?? []).Chunk(500))
        {
            Add(await open.Where(i => chunk.Contains(i.MatterId)).ToListAsync(ct));
        }

        if (matterIds is null)
        {
            Add(await open.ToListAsync(ct));
        }

        foreach (var chunk in uncovered.Select(u => u.MatterId).Distinct().Chunk(500))
        {
            Add(await db.Issues.Where(i => i.Code == BillingIssue.NotCovered && chunk.Contains(i.MatterId)).ToListAsync(ct));
        }

        // Each Matter's Client, copied on the issue so the list filters by Client without asking Legal (spec §13a).
        var clientOf = new Dictionary<Guid, Guid>();
        foreach (var chunk in uncovered.Select(u => u.MatterId).Distinct().Chunk(500))
        {
            foreach (var (id, matter) in await matters.GetAsync(chunk, ct))
            {
                clientOf[id] = matter.ClientId;
            }
        }

        var found = new List<BillingIssue>();
        foreach (var gap in uncovered)
        {
            var clientId = clientOf.TryGetValue(gap.MatterId, out var c) ? c : (Guid?)null;
            if (existing.Remove((gap.MatterId, gap.Kind, gap.Month), out var issue))
            {
                if (issue.StillOpen(gap.Items, gap.ChangedAt, clientId, now))
                {
                    db.IssueEvents.Add(BillingIssueEvent.Record(issue.Id, BillingIssueEventKind.Recurred, user, now, items: gap.Items));
                }
            }
            else
            {
                issue = BillingIssue.OpenNotCovered(gap.MatterId, clientId, gap.Kind, gap.Month, gap.Items, gap.ChangedAt, user, now, clock.Today);
                db.Issues.Add(issue);
                db.IssueEvents.Add(BillingIssueEvent.Record(issue.Id, BillingIssueEventKind.Raised, user, now, items: gap.Items));
            }

            if (issue.State == BillingIssueState.Open)
            {
                found.Add(issue);
            }
        }

        // Covered since, or billed: resolved, dismissed ones too (never lose billing: a closed gap is Resolved, and the dismissal
        // stays in the history). One conditional update, so a User's change saved meanwhile is not overwritten.
        // After the new and still-open ones are saved, so a retry after a concurrent insert never loses a resolution's history.
        var gone = existing.Values.Where(i => i.State is BillingIssueState.Open or BillingIssueState.Dismissed).Select(i => i.Id).ToList();
        await db.SaveChangesAsync(ct);
        db.ChangeTracker.Clear();
        if (gone.Count > 0 && await BillingIssueResolution.ResolveAsync(db, gone, alsoDismissed: true, user, now, ct) > 0)
        {
            await db.SaveChangesAsync(ct);
            db.ChangeTracker.Clear();
        }
        return new CoverageCheckResult(found.Count, found.Select(i => i.MatterId).Distinct().Count());

        void Add(IEnumerable<BillingIssue> issues)
        {
            foreach (var i in issues)
            {
                existing.TryAdd((i.MatterId, i.ItemKind, i.Month), i);
            }
        }
    }

    /// <summary>
    /// A Matter that never had coverage (its creation saved the Matter but not its arrangement) gets its own arrangement, and an
    /// issue <see cref="BillingIssue.ArrangementRepaired"/> tells the billing team. Removing a Matter's last coverage row is
    /// refused, so "no coverage at all" can only mean that.
    /// </summary>
    private async Task RepairMattersWithoutCoverageAsync(CancellationToken ct)
    {
        var all = await matters.AllIdsAsync(ct);
        var covered = (await db.Coverage.AsNoTracking().Select(c => c.MatterId).Distinct().ToListAsync(ct)).ToHashSet();
        foreach (var matterId in all.Where(id => !covered.Contains(id)))
        {
            try
            {
                if (await setup.EnsureOwnArrangementAsync(matterId, ct) is not null)
                {
                    LogRepaired(logger, matterId);
                }
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                // Nothing was kept (one transaction); the next check tries this Matter again.
                db.ChangeTracker.Clear();
                LogRepairFailed(logger, matterId, e);
            }
        }
    }

    /// <summary>
    /// Rule 16's repair: every child Matter (keyset pages of 500) whose coverage from the current month differs, month by month, from its
    /// parent's is made to follow again (as after a re-parenting whose follow failed after Legal's commit). What still differs (a month on
    /// a Pre-bill, a failure) opens Billing Issue <c>child-not-on-parent</c> per kind; an open one whose child rides its parent again is
    /// resolved. Per page: one query for the links, one for the coverage of the page's children and parents.
    /// </summary>
    private async Task RepairChildrenAsync(string user, CancellationToken ct)
    {
        var current = Months.Start(clock.Today);
        Guid? after = null;
        while (await matters.ParentLinksAfterAsync(after, 500, ct) is { Count: > 0 } links)
        {
            after = links[^1].MatterId;
            var differing = await DifferingAsync(links, current, ct);
            foreach (var (child, parent) in links.Where(l => differing.ContainsKey(l.MatterId)))
            {
                try
                {
                    await setup.OnParentSetAsync(child, parent, user, ct);
                }
                catch (Exception e) when (e is not OperationCanceledException)
                {
                    db.ChangeTracker.Clear();
                    LogChildRepairFailed(logger, child, e);
                }
            }

            var left = differing.Count == 0 ? differing : await DifferingAsync(links.Where(l => differing.ContainsKey(l.MatterId)).ToList(), current, ct);
            await RecordChildIssuesAsync(links.Select(l => l.MatterId).ToList(), left, current, user, ct);
        }

        // A Matter that is no longer a child has nothing to ride: its open issues are resolved (they are few; one directory call).
        var open = await db.Issues.AsNoTracking().Where(i => i.Code == BillingIssue.ChildNotOnParent && i.State == BillingIssueState.Open)
            .Select(i => new { i.Id, i.MatterId }).ToListAsync(ct);
        if (open.Count > 0)
        {
            var summaries = await matters.GetAsync(open.Select(i => i.MatterId).Distinct().ToList(), ct);
            var orphans = open.Where(i => summaries.GetValueOrDefault(i.MatterId)?.ParentMatterId is null).Select(i => i.Id).ToList();
            if (orphans.Count > 0)
            {
                await BillingIssueResolution.ResolveAsync(db, orphans, alsoDismissed: false, user, clock.Now, ct);
                await db.SaveChangesAsync(ct);
                db.ChangeTracker.Clear();
            }
        }
    }

    private async Task<Dictionary<Guid, List<ItemKind>>> DifferingAsync(IReadOnlyList<(Guid MatterId, Guid ParentMatterId)> links, DateOnly current, CancellationToken ct)
    {
        var ids = links.SelectMany(l => new[] { l.MatterId, l.ParentMatterId }).Distinct().ToList();
        var rows = new List<ChildCoverage.Row>();
        foreach (var chunk in ids.Chunk(500))
        {
            var list = chunk.ToList();
            rows.AddRange(await db.Coverage.AsNoTracking().Where(c => list.Contains(c.MatterId) && (c.ToMonth == null || c.ToMonth >= current))
                .Select(c => new ChildCoverage.Row(c.MatterId, c.ItemKind, c.FromMonth, c.ToMonth, c.ArrangementId)).ToListAsync(ct));
        }

        var byMatter = rows.ToLookup(r => r.MatterId);
        var result = new Dictionary<Guid, List<ItemKind>>();
        foreach (var (child, parent) in links)
        {
            if (ChildCoverage.Differences([.. byMatter[child]], [.. byMatter[parent]], current) is { Count: > 0 } kinds)
            {
                result[child] = kinds;
            }
        }

        return result;
    }

    /// <summary>Opens <c>child-not-on-parent</c> for what still differs and resolves the page's open ones that don't any more.</summary>
    private async Task RecordChildIssuesAsync(List<Guid> page, Dictionary<Guid, List<ItemKind>> left, DateOnly current, string user, CancellationToken ct)
    {
        var open = await db.Issues.Where(i => i.Code == BillingIssue.ChildNotOnParent && page.Contains(i.MatterId) && i.State == BillingIssueState.Open).ToListAsync(ct);
        var now = clock.Now;
        var fixedIds = open.Where(i => !(left.TryGetValue(i.MatterId, out var kinds) && kinds.Contains(i.ItemKind))).Select(i => i.Id).ToList();
        var summaries = left.Count == 0 ? new Dictionary<Guid, MatterSummary>() : (await matters.GetAsync(left.Keys.ToList(), ct)).ToDictionary();
        foreach (var (child, kinds) in left)
        {
            foreach (var kind in kinds.Where(k => !open.Any(i => i.MatterId == child && i.ItemKind == k)))
            {
                var existing = await db.Issues.FirstOrDefaultAsync(i => i.Code == BillingIssue.ChildNotOnParent && i.MatterId == child && i.ItemKind == kind && i.Month == current, ct);
                if (existing is not null)
                {
                    existing.Reopen(summaries.GetValueOrDefault(child)?.ClientId);
                    db.IssueEvents.Add(BillingIssueEvent.Record(existing.Id, BillingIssueEventKind.Recurred, user, now));
                    continue;
                }

                var issue = BillingIssue.Open(BillingIssue.ChildNotOnParent, child, summaries.GetValueOrDefault(child)?.ClientId, kind, current, user, now, clock.Today);
                db.Issues.Add(issue);
                db.IssueEvents.Add(BillingIssueEvent.Record(issue.Id, BillingIssueEventKind.Raised, user, now));
            }
        }

        await db.SaveChangesAsync(ct);
        if (fixedIds.Count > 0)
        {
            db.ChangeTracker.Clear();
            await BillingIssueResolution.ResolveAsync(db, fixedIds, alsoDismissed: false, user, now, ct);
            await db.SaveChangesAsync(ct);
        }

        db.ChangeTracker.Clear();
    }

    /// <summary>The months of unbilled work no coverage row includes.</summary>
    internal async Task<IReadOnlyList<(Guid MatterId, ItemKind Kind, DateOnly Month, int Items, DateTimeOffset? ChangedAt)>> UncoveredAsync(
        IReadOnlyList<UnbilledMonth> unbilled, CancellationToken ct)
    {
        var rows = await CoverageOfAsync(unbilled.Select(u => u.MatterId).Distinct().ToList(), ct);
        var result = new List<(Guid, ItemKind, DateOnly, int, DateTimeOffset?)>();
        foreach (var u in unbilled)
        {
            if (!Enum.TryParse<ItemKind>(u.Kind, out var kind))
            {
                continue;
            }

            if (!rows.TryGetValue((u.MatterId, kind), out var list) || !list.Any(r => r.Covers(u.Month)))
            {
                result.Add((u.MatterId, kind, Months.Start(u.Month), u.Items, u.LastChangedAt == default ? null : u.LastChangedAt));
            }
        }

        return result;
    }

    /// <summary>Every coverage row of these Matters, by Matter and kind, in one query per 500 Matters.</summary>
    internal async Task<Dictionary<(Guid MatterId, ItemKind Kind), List<BillingCoverage>>> CoverageOfAsync(IReadOnlyCollection<Guid> matterIds, CancellationToken ct)
    {
        var rows = new List<BillingCoverage>();
        foreach (var chunk in matterIds.Chunk(500))
        {
            rows.AddRange(await db.Coverage.AsNoTracking().Where(c => chunk.Contains(c.MatterId)).ToListAsync(ct));
        }

        return rows.GroupBy(r => (r.MatterId, r.ItemKind)).ToDictionary(g => g.Key, g => g.ToList());
    }

    /// <summary>Runs the checks Users asked for (queued by <c>POST /api/billing-issues/coverage-check</c>), oldest first.</summary>
    public async Task<int> RunRequestedAsync(CancellationToken ct)
    {
        var pending = await db.CoverageCheckRequests.Where(r => r.FinishedAt == null).OrderBy(r => r.RequestedAt).ToListAsync(ct);
        if (pending.Count == 0)
        {
            return 0;
        }

        foreach (var request in pending)
        {
            request.Start(clock.Now);
        }

        await db.SaveChangesAsync(ct);
        var ids = pending.Select(p => p.Id).ToList();
        try
        {
            var result = await CheckAsync(null, pending[0].RequestedBy, ct);
            await db.CoverageCheckRequests.Where(r => ids.Contains(r.Id)).ExecuteUpdateAsync(s => s
                .SetProperty(r => r.OpenIssues, result.OpenIssues).SetProperty(r => r.FinishedAt, clock.Now), ct);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            LogRequestFailed(logger, e);
            var failure = e.GetType().Name;
            await db.CoverageCheckRequests.Where(r => ids.Contains(r.Id)).ExecuteUpdateAsync(s => s
                .SetProperty(r => r.Failure, failure).SetProperty(r => r.FinishedAt, clock.Now), ct);
        }

        return pending.Count;
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Matter {MatterId} had no Billing Arrangement; its own one was created by the Coverage Check")]
    private static partial void LogRepaired(ILogger logger, Guid matterId);

    [LoggerMessage(Level = LogLevel.Error, Message = "Matter {MatterId} has no Billing Arrangement and repairing it failed; the next Coverage Check tries again")]
    private static partial void LogRepairFailed(ILogger logger, Guid matterId, Exception exception);

    [LoggerMessage(Level = LogLevel.Error, Message = "Child Matter {MatterId} couldn't follow its parent's arrangements; the issue stays open and the next Coverage Check tries again")]
    private static partial void LogChildRepairFailed(ILogger logger, Guid matterId, Exception exception);

    [LoggerMessage(Level = LogLevel.Error, Message = "A requested Coverage Check failed")]
    private static partial void LogRequestFailed(ILogger logger, Exception exception);
}

public sealed record CoverageCheckResult(int OpenIssues, int Matters);

/// <summary>
/// Work was recorded (a Time Entry saved): if no arrangement covers its Matter, kind and month, the User is warned and the
/// Matter's Coverage Check runs at once, opening the Billing Issue. The warning never depends on the issue being saved.
/// </summary>
internal sealed partial class WorkRecordedHandler(BillingDbContext db, CoverageCheck check, ILogger<WorkRecordedHandler> logger) : IWorkRecordedHandler
{
    public const string NotCoveredWarning = "not-covered";

    public async Task<IReadOnlyList<string>> OnWorkRecordedAsync(Guid matterId, string kind, DateOnly day, string user, CancellationToken ct)
    {
        if (!Enum.TryParse<ItemKind>(kind, out var itemKind))
        {
            return [];
        }

        var month = Months.Start(day);
        var covered = await db.Coverage.AsNoTracking()
            .AnyAsync(c => c.MatterId == matterId && c.ItemKind == itemKind && c.FromMonth <= month && (c.ToMonth == null || c.ToMonth >= month), ct);
        if (!covered || await HasOpenIssuesAsync(matterId, ct))
        {
            await CheckQuietlyAsync(matterId, user, ct);
        }

        return covered ? [] : [NotCoveredWarning];
    }

    public async Task OnWorkRemovedAsync(Guid matterId, string kind, DateOnly day, string user, CancellationToken ct)
    {
        if (await HasOpenIssuesAsync(matterId, ct))
        {
            await CheckQuietlyAsync(matterId, user, ct);
        }
    }

    private Task<bool> HasOpenIssuesAsync(Guid matterId, CancellationToken ct) =>
        db.Issues.AnyAsync(i => i.MatterId == matterId && i.Code == BillingIssue.NotCovered
            && (i.State == BillingIssueState.Open || i.State == BillingIssueState.Dismissed), ct); // a dismissed one resolves too

    /// <summary>The Matter's check; a failure is logged, never raised (the work is saved; the nightly check finds it again).</summary>
    private async Task CheckQuietlyAsync(Guid matterId, string user, CancellationToken ct)
    {
        try
        {
            await check.CheckAsync([matterId], user, ct);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            LogCheckFailed(logger, matterId, e);
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "The Coverage Check of Matter {MatterId} failed after work was saved")]
    private static partial void LogCheckFailed(ILogger logger, Guid matterId, Exception exception);
}
