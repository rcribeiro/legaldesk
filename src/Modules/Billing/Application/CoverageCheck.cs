using LegalDesk.Modules.Billing.Contracts;
using LegalDesk.Modules.Billing.Domain;
using LegalDesk.Modules.Billing.Infrastructure;
using LegalDesk.Modules.TimeExpense.Contracts;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Modules.Billing.Application;

/// <summary>
/// The Coverage Check (ADR-0045 §2, owner decision 2026-11-30: the firm must never lose billing because a Matter isn't
/// covered): every Matter, kind and month with unbilled billable work that no Billing Arrangement covers gets an open
/// <see cref="BillingIssue.NotCovered"/>; one whose work is now covered, or no longer unbilled, is resolved. Runs nightly in the
/// Worker, on demand, and for one Matter whenever work is recorded on it.
/// </summary>
internal sealed class CoverageCheck(BillingDbContext db, IUnbilledWork work, BillingClock clock)
{
    public const string SystemUser = "coverage-check";

    /// <summary>Checks these Matters (all when null); returns the open issues found.</summary>
    public async Task<CoverageCheckResult> CheckAsync(IReadOnlyCollection<Guid>? matterIds, string user, CancellationToken ct)
    {
        var unbilled = await work.UnbilledMonthsAsync(matterIds, ct);
        var uncovered = await UncoveredAsync(unbilled, ct);
        var now = clock.Now;

        var open = new List<BillingIssue>();
        IQueryable<BillingIssue> scope = db.Issues.Where(i => i.Code == BillingIssue.NotCovered);
        var existing = new List<BillingIssue>();
        if (matterIds is null)
        {
            existing.AddRange(await scope.ToListAsync(ct));
        }
        else
        {
            foreach (var chunk in matterIds.Distinct().Chunk(500))
            {
                existing.AddRange(await scope.Where(i => chunk.Contains(i.MatterId)).ToListAsync(ct));
            }
        }

        var byKey = existing.ToDictionary(i => (i.MatterId, i.ItemKind, i.Month));
        foreach (var gap in uncovered)
        {
            if (byKey.Remove((gap.MatterId, gap.Kind, gap.Month), out var issue))
            {
                issue.StillOpen(gap.Items, now);
            }
            else
            {
                issue = BillingIssue.OpenNotCovered(gap.MatterId, gap.Kind, gap.Month, gap.Items, user, now);
                db.Issues.Add(issue);
            }

            open.Add(issue);
        }

        // Covered since, or billed: resolved (a dismissed one stays dismissed unless it comes back).
        foreach (var gone in byKey.Values.Where(i => i.State == BillingIssueState.Open))
        {
            gone.Resolve(user, now);
        }

        await db.SaveChangesAsync(ct);
        return new CoverageCheckResult(open.Count, open.Select(i => i.MatterId).Distinct().Count());
    }

    /// <summary>The months of unbilled work no coverage row includes.</summary>
    internal async Task<IReadOnlyList<(Guid MatterId, ItemKind Kind, DateOnly Month, int Items)>> UncoveredAsync(
        IReadOnlyList<UnbilledMonth> unbilled, CancellationToken ct)
    {
        var rows = await CoverageOfAsync(unbilled.Select(u => u.MatterId).Distinct().ToList(), ct);
        var result = new List<(Guid, ItemKind, DateOnly, int)>();
        foreach (var u in unbilled)
        {
            if (!Enum.TryParse<ItemKind>(u.Kind, out var kind))
            {
                continue;
            }

            if (!rows.TryGetValue((u.MatterId, kind), out var list) || !list.Any(r => r.Covers(u.Month)))
            {
                result.Add((u.MatterId, kind, Months.Start(u.Month), u.Items));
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
}

public sealed record CoverageCheckResult(int OpenIssues, int Matters);

/// <summary>
/// Work was recorded (a Time Entry saved): if no arrangement covers its Matter, kind and month, the User is warned and the
/// Matter's Coverage Check runs at once, opening the Billing Issue. Recording is never refused for it.
/// </summary>
internal sealed class WorkRecordedHandler(BillingDbContext db, CoverageCheck check) : IWorkRecordedHandler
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
        // Opens the issue, or closes one this save settled (e.g. the entry moved to a covered month).
        if (!covered || await db.Issues.AnyAsync(i => i.MatterId == matterId && i.Code == BillingIssue.NotCovered && i.State == BillingIssueState.Open, ct))
        {
            await check.CheckAsync([matterId], user, ct);
        }

        return covered ? [] : [NotCoveredWarning];
    }
}
