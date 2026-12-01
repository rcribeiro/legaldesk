using LegalDesk.Modules.TimeExpense.Contracts;
using LegalDesk.Modules.TimeExpense.Domain;
using LegalDesk.Modules.TimeExpense.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Modules.TimeExpense.Application;

/// <summary>Time &amp; Expense's <see cref="ITimeBillingReview"/>: served by the index (matter, billing_review_status, worked_on, …).</summary>
internal sealed class TimeBillingReview(TimeExpenseDbContext db) : ITimeBillingReview
{
    public async Task<IReadOnlyList<UnreviewedTime>> UnreviewedAsync(IReadOnlyCollection<Guid> matterIds, DateOnly from, DateOnly to, CancellationToken ct)
    {
        var result = new List<UnreviewedTime>();
        foreach (var chunk in matterIds.Distinct().Chunk(500)) // Oracle allows at most 1,000 values in an IN list
        {
            result.AddRange(await db.TimeEntries.AsNoTracking()
                .Where(e => chunk.Contains(e.MatterId) && e.BillingReviewStatus == BillingReviewStatus.Pending && e.WorkedOn >= from && e.WorkedOn <= to
                    && e.Billable && e.BillingStatus == BillingStatus.Unbilled && !e.OnPreBill && !e.FixedFeeReviewed)
                .GroupBy(e => e.MatterId).Select(g => new UnreviewedTime(g.Key, g.Count())).ToListAsync(ct));
        }

        return result.OrderBy(r => r.MatterId).ToList();
    }
}
