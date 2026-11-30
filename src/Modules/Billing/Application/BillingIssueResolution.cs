using LegalDesk.Modules.Billing.Domain;
using LegalDesk.Modules.Billing.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Modules.Billing.Application;

/// <summary>
/// Resolves Billing Issues whose cause is gone, in one conditional update per 500 issues (spec §13a): only rows still in a state
/// that may be resolved are changed, so a User's dismissal or reopening saved meanwhile is never overwritten by a stale read,
/// and each issue actually resolved gets its history row. The dismiss reason stays on a dismissed issue that resolves.
/// </summary>
internal static class BillingIssueResolution
{
    public static async Task<int> ResolveAsync(
        BillingDbContext db, IReadOnlyCollection<Guid> ids, bool alsoDismissed, string user, DateTimeOffset now, CancellationToken ct)
    {
        // Microseconds: PostgreSQL keeps no more, and the moment is read back to find the rows this call resolved.
        var at = new DateTimeOffset(now.UtcTicks - (now.UtcTicks % 10), TimeSpan.Zero);
        var resolved = 0;
        foreach (var chunk in ids.Distinct().Chunk(500))
        {
            var changed = await db.Issues
                .Where(i => chunk.Contains(i.Id) && (i.State == BillingIssueState.Open || (alsoDismissed && i.State == BillingIssueState.Dismissed)))
                .ExecuteUpdateAsync(s => s
                    .SetProperty(i => i.State, BillingIssueState.Resolved)
                    .SetProperty(i => i.ClosedAt, at)
                    .SetProperty(i => i.ClosedBy, user)
                    .SetProperty(i => i.CheckedAt, at), ct);
            if (changed == 0)
            {
                continue;
            }

            var done = await db.Issues.AsNoTracking()
                .Where(i => chunk.Contains(i.Id) && i.State == BillingIssueState.Resolved && i.ClosedAt == at && i.ClosedBy == user)
                .Select(i => i.Id).ToListAsync(ct);
            db.IssueEvents.AddRange(done.Select(id => BillingIssueEvent.Record(id, BillingIssueEventKind.Resolved, user, at)));
            resolved += done.Count;
        }

        return resolved;
    }
}
