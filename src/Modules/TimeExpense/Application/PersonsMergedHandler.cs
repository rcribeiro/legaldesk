using LegalDesk.Modules.Legal.Contracts;
using LegalDesk.Modules.TimeExpense.Contracts;
using LegalDesk.Modules.TimeExpense.Domain;
using LegalDesk.Modules.TimeExpense.Infrastructure;
using LegalDesk.Platform.DataIssues.Contracts;
using LegalDesk.Platform.Messaging.Contracts;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Modules.TimeExpense.Application;

/// <summary>
/// Persons were merged (ADR-0028): every Professional of a merged Person becomes a role of the kept one. Legal calls this
/// after its merge commits, so it must never leave work half done: the move is one idempotent SQL update (no concurrency
/// token to trip over), and <see cref="MergedPersonRepair"/> repeats it whenever a Professional is read with a merged Person.
/// </summary>
internal sealed class PersonsMergedHandler(MergedPersonRepair repair) : IPersonsMergedHandler
{
    public Task OnPersonsMergedAsync(Guid keptPersonId, IReadOnlyCollection<Guid> mergedPersonIds, CancellationToken ct) =>
        repair.MoveAsync(keptPersonId, mergedPersonIds, ct);
}

/// <summary>
/// Moves Professionals off merged Persons (tombstones) onto the surviving Person, and flags a Person left with more than one
/// active Professional (Data Issue <c>shared-person</c>; the Tenant deactivates the extra one or accepts it). Self-repairing:
/// the merge handler calls it, and so do reads that meet a merged Person, so a failed handler never strands a Professional.
/// </summary>
internal sealed class MergedPersonRepair(TimeExpenseDbContext db, IPersonDirectory persons, IDataIssues dataIssues, TimeExpenseClock clock)
{
    private const string Actor = "person-merge";

    public async Task MoveAsync(Guid keptPersonId, IReadOnlyCollection<Guid> mergedPersonIds, CancellationToken ct)
    {
        var ids = mergedPersonIds.Where(id => id != keptPersonId).Distinct().ToList();
        if (ids.Count == 0)
        {
            return;
        }

        var now = clock.Now;
        // The Professionals moved now show the kept Person's name: modules that mirror names by record (Billing's Pre-bill sections)
        // hear it through the outbox, in the same transaction as the move.
        await using var transaction = db.Database.CurrentTransaction is null ? await db.Database.BeginTransactionAsync(ct) : null;
        var movedIds = await db.Professionals.Where(p => ids.Contains(p.PersonId)).Select(p => p.Id).ToListAsync(ct);
        var moved = await db.Professionals.Where(p => ids.Contains(p.PersonId)).ExecuteUpdateAsync(s => s
            .SetProperty(p => p.PersonId, keptPersonId)
            .SetProperty(p => p.UpdatedBy, Actor)
            .SetProperty(p => p.UpdatedAt, now)
            .SetProperty(p => p.Version, p => p.Version + 1), ct);
        if (moved > 0)
        {
            foreach (var scope in OutboxIds.Scopes(ProfessionalRenamed.Professionals, movedIds))
            {
                db.Outbox.Add(OutboxMessage.Create(ProfessionalRenamed.Kind, scope, now));
            }

            await db.SaveChangesAsync(ct);
            await db.BumpChoicesGenerationAsync(ct); // the review choices show the kept Person's name now
        }

        if (transaction is not null)
        {
            await transaction.CommitAsync(ct);
        }

        if (moved > 0)
        {
            await RaiseSharedPersonAsync(keptPersonId, ct);
        }
    }

    /// <summary>
    /// Repairs the Professionals whose Person (in <paramref name="people"/>) was merged: true when something moved, so the
    /// caller reads again.
    /// </summary>
    public async Task<bool> RepairAsync(IReadOnlyDictionary<Guid, PersonSummary> people, CancellationToken ct)
    {
        var merged = people.Values.Where(p => p.MergedIntoId is not null).ToList();
        foreach (var person in merged)
        {
            await MoveAsync(await SurvivorAsync(person, ct), [person.Id], ct);
        }

        return merged.Count > 0;
    }

    /// <summary>The Person a merged one finally lives on (merges can chain).</summary>
    public async Task<Guid> SurvivorAsync(PersonSummary person, CancellationToken ct)
    {
        var current = person;
        for (var hops = 0; current.MergedIntoId is { } next && hops < 100; hops++)
        {
            current = (await persons.GetAsync([next], ct)).GetValueOrDefault(next) ?? current with { Id = next, MergedIntoId = null };
        }

        return current.Id;
    }

    /// <summary>Two or more active Professionals on one Person: each gets a <c>shared-person</c> Data Issue.</summary>
    private async Task RaiseSharedPersonAsync(Guid personId, CancellationToken ct)
    {
        var active = await db.Professionals.AsNoTracking().Where(p => p.PersonId == personId && p.Status == ProfessionalStatus.Active)
            .OrderBy(p => p.Initials).Select(p => new { p.Id, p.Initials, p.LegacyId }).ToListAsync(ct);
        if (active.Count < 2)
        {
            return;
        }

        foreach (var holder in active)
        {
            var others = string.Join(", ", active.Where(h => h.Id != holder.Id).Select(h => h.Initials));
            await dataIssues.RaiseMigrationIssueAsync(
                new DataIssueInput(TimeExpenseDataIssues.Professional, holder.Id, TimeExpenseDataIssues.SharedPerson, holder.LegacyId, others), ct);
        }
    }
}
