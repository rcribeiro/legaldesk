using LegalDesk.Modules.TimeExpense.Contracts;
using LegalDesk.Modules.TimeExpense.Domain;
using LegalDesk.Modules.TimeExpense.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Modules.TimeExpense.Application;

/// <summary>
/// Billable, unbilled Time Entries by Matter and month (ADR-0045 §2, Coverage Check). Grouped by Matter and day in SQL (days
/// are stored as text on Oracle, so no date functions), then by month here: at most one row per Matter and day.
/// </summary>
internal sealed class UnbilledWork(TimeExpenseDbContext db) : IUnbilledWork
{
    public async Task<IReadOnlyList<UnbilledMonth>> UnbilledMonthsAsync(IReadOnlyCollection<Guid>? matterIds, CancellationToken ct)
    {
        var days = new List<(Guid MatterId, DateOnly Day, int Items, DateTimeOffset LastChangedAt)>();
        IEnumerable<Guid[]?> chunks = matterIds is null ? new Guid[]?[] { null } : matterIds.Distinct().Chunk(500).Select(c => (Guid[]?)c);
        foreach (var chunk in chunks)
        {
            var query = db.TimeEntries.AsNoTracking().Where(e => e.Billable && e.BillingStatus == BillingStatus.Unbilled);
            if (chunk is not null)
            {
                query = query.Where(e => chunk.Contains(e.MatterId));
            }

            await foreach (var row in query.GroupBy(e => new { e.MatterId, e.WorkedOn }).Select(g => new { g.Key.MatterId, g.Key.WorkedOn, Items = g.Count(), LastChangedAt = g.Max(e => e.UpdatedAt) })
                .AsAsyncEnumerable().WithCancellation(ct))
            {
                days.Add((row.MatterId, row.WorkedOn, row.Items, row.LastChangedAt));
            }
        }

        return days.GroupBy(d => (d.MatterId, Month: new DateOnly(d.Day.Year, d.Day.Month, 1)))
            .Select(g => new UnbilledMonth(g.Key.MatterId, WorkKinds.Fees, g.Key.Month, g.Sum(x => x.Items), g.Max(x => x.LastChangedAt)))
            .OrderBy(m => m.MatterId).ThenBy(m => m.Month).ToList();
    }
}
