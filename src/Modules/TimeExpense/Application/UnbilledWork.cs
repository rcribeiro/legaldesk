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

/// <summary>Time &amp; Expense's <see cref="ITimeEntryFacts"/>: one keyset page per call, read-only.</summary>
internal sealed class TimeEntryFacts(LegalDesk.Modules.TimeExpense.Infrastructure.TimeExpenseDbContext db) : ITimeEntryFacts
{
    public async Task<IReadOnlyList<TimeEntryFact>> PageAsync(Guid? after, int size, string? legacySource, CancellationToken cancellationToken)
    {
        var query = db.TimeEntries.AsNoTracking();
        if (after is { } a)
        {
            query = query.Where(e => e.Id.CompareTo(a) > 0);
        }

        if (legacySource is not null)
        {
            query = query.Where(e => e.LegacySource == legacySource);
        }

        return await Facts(query, size, cancellationToken);
    }

    public async Task<IReadOnlyList<TimeEntryFact>> FilteredPageAsync(TimeEntryFilter filter, Guid? after, int size, CancellationToken cancellationToken)
    {
        var query = db.TimeEntries.AsNoTracking();
        if (after is { } a)
        {
            query = query.Where(e => e.Id.CompareTo(a) > 0);
        }

        if (filter.EntryIds is { } entries)
        {
            var ids = entries.Take(1000).ToList();
            query = query.Where(e => ids.Contains(e.Id));
        }

        if (filter.MatterIds is { } matters)
        {
            var ids = matters.Take(500).ToList();
            query = query.Where(e => ids.Contains(e.MatterId));
        }

        if (filter.ProfessionalIds is { } professionals)
        {
            var ids = professionals.Take(500).ToList();
            query = query.Where(e => ids.Contains(e.BilledAsProfessionalId));
        }

        if (filter.UnbilledOnly)
        {
            query = query.Where(e => e.BillingStatus == BillingStatus.Unbilled);
        }

        return await Facts(query, size, cancellationToken);
    }

    private static async Task<IReadOnlyList<TimeEntryFact>> Facts(IQueryable<TimeEntry> query, int size, CancellationToken cancellationToken) =>
        [.. (await query.OrderBy(e => e.Id).Take(Math.Clamp(size, 1, 1000))
            .Select(e => new { e.Id, e.MatterId, e.BilledAsProfessionalId, e.WorkedOn, Minutes = e.BillableMinutesSet ?? e.WorkedMinutes, e.Billable, e.BillingStatus, e.LegacyId })
            .ToListAsync(cancellationToken))
            .Select(e => new TimeEntryFact(e.Id, e.MatterId, e.BilledAsProfessionalId, e.WorkedOn, e.Minutes, e.Billable, e.BillingStatus.ToString(), e.LegacyId))];
}

/// <summary>Time &amp; Expense's <see cref="ITimeEntryVisibility"/>: the Time Entry detail's own check.</summary>
internal sealed class TimeEntryVisibility(LegalDesk.Modules.TimeExpense.Infrastructure.TimeExpenseDbContext db, TimeEntryService entries) : ITimeEntryVisibility
{
    public async Task<bool?> MaySeeAsync(Guid entryId, string login, IReadOnlyList<string> roles, IReadOnlySet<string> permissions, CancellationToken cancellationToken)
    {
        if (!await db.TimeEntries.AsNoTracking().AnyAsync(e => e.Id == entryId, cancellationToken))
        {
            return null;
        }

        return await entries.GetAsync(entryId, new Actor(login, roles, permissions), cancellationToken) is not null;
    }
}
