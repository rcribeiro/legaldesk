using LegalDesk.Modules.Legal.Contracts;
using LegalDesk.Modules.TimeExpense.Infrastructure;
using LegalDesk.Platform.DataIssues.Contracts;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Modules.TimeExpense.Application;

/// <summary>
/// Persons were merged (ADR-0028): every Professional of a merged Person becomes a role of the kept one. If the kept Person
/// now holds more than one Professional, each gets a <c>shared-person</c> Data Issue: the Tenant deactivates the extra one or
/// accepts it (ADR-0033). Nothing is deleted.
/// </summary>
internal sealed class PersonsMergedHandler(TimeExpenseDbContext db, IDataIssues dataIssues, TimeExpenseClock clock) : IPersonsMergedHandler
{
    private const string Actor = "person-merge";

    public async Task OnPersonsMergedAsync(Guid keptPersonId, IReadOnlyCollection<Guid> mergedPersonIds, CancellationToken ct)
    {
        var ids = mergedPersonIds.ToList();
        var moved = await db.Professionals.Where(p => ids.Contains(p.PersonId)).ToListAsync(ct);
        if (moved.Count == 0)
        {
            return;
        }

        foreach (var professional in moved)
        {
            professional.MoveTo(keptPersonId, Actor, clock.Now);
        }

        await db.SaveChangesAsync(ct);
        await RaiseSharedPersonAsync(keptPersonId, ct);
    }

    private async Task RaiseSharedPersonAsync(Guid personId, CancellationToken ct)
    {
        var holders = await db.Professionals.AsNoTracking().Where(p => p.PersonId == personId)
            .OrderBy(p => p.Initials).Select(p => new { p.Id, p.Initials, p.LegacyId }).ToListAsync(ct);
        if (holders.Count < 2)
        {
            return;
        }

        foreach (var holder in holders)
        {
            var others = string.Join(", ", holders.Where(h => h.Id != holder.Id).Select(h => h.Initials));
            await dataIssues.RaiseMigrationIssueAsync(new DataIssueInput(TimeExpenseDataIssues.Professional, holder.Id, TimeExpenseDataIssues.SharedPerson, holder.LegacyId, others), ct);
        }
    }
}
