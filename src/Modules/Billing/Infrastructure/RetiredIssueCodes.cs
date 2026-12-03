using LegalDesk.Modules.Billing.Domain;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Modules.Billing.Infrastructure;

/// <summary>
/// Billing Issue codes emission no longer raises: their open issues are resolved after the Tenant's migrations, with an event naming
/// why, so nobody chases a cause that is gone. <c>billing-method-not-available</c> (billing-methods-m3b.md §3.3): every method and the
/// correction are billed since step 5. The code stays known (and explained in the guide) for the issues raised before. A few rows per
/// Tenant, once; afterwards the query finds nothing.
/// </summary>
internal static class RetiredIssueCodes
{
    public static readonly IReadOnlyList<string> Codes = ["billing-method-not-available"];

    public static async Task RunAsync(BillingDbContext db, CancellationToken ct)
    {
        var open = await db.Issues.Where(i => Codes.Contains(i.Code) && i.State == BillingIssueState.Open).ToListAsync(ct);
        if (open.Count == 0)
        {
            return;
        }

        var now = DateTimeOffset.UtcNow;
        foreach (var issue in open)
        {
            issue.Resolve("system", now);
            db.IssueEvents.Add(BillingIssueEvent.Record(issue.Id, BillingIssueEventKind.Resolved, "system", now, reason: "billing method available"));
        }

        await db.SaveChangesAsync(ct);
    }
}
