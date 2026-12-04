using LegalDesk.Modules.Legal.Contracts;
using LegalDesk.Modules.TimeExpense.Contracts;
using LegalDesk.Modules.TimeExpense.Domain;
using LegalDesk.Modules.TimeExpense.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Modules.TimeExpense.Application;

/// <summary>
/// Time &amp; Expense's <see cref="IReviewEditChoices"/>: one query for the active Activity Types, one for the active Professionals with
/// their periods, and their Persons' names 500 at a time (Oracle's IN limit) for those without a display name.
/// </summary>
internal sealed class ReviewEditChoicesReader(TimeExpenseDbContext db, IPersonDirectory persons) : IReviewEditChoices
{
    public async Task<ReviewEditChoices> ListAsync(DateOnly month, CancellationToken cancellationToken)
    {
        var types = await db.ActivityTypes.AsNoTracking().Where(t => t.Active).OrderBy(t => t.Name)
            .Select(t => new ActivityTypeChoice(t.Id, t.Name, t.ZeroesBillableTime)).ToListAsync(cancellationToken);
        var professionals = await db.Professionals.AsNoTracking().Where(p => p.Status == ProfessionalStatus.Active)
            .OrderBy(p => p.Initials).ToListAsync(cancellationToken);
        var unnamed = professionals.Where(p => p.DisplayName is null).Select(p => p.PersonId).Distinct().ToList();
        var people = unnamed.Count == 0 ? new Dictionary<Guid, PersonSummary>() : await persons.GetAsync(unnamed, cancellationToken);
        var choices = professionals.Select(p => new BilledAsChoice(
            p.Id, p.Initials, p.DisplayName ?? people.GetValueOrDefault(p.PersonId)?.Name ?? p.Initials,
            p.PeriodFor(month).CategoryId)).ToList();
        return new ReviewEditChoices(types, choices);
    }

    public async Task<string> StampAsync(CancellationToken cancellationToken)
    {
        // Both tables are short (≤ 200 types, ≤ 2,000 Professionals) and their rows are never deleted: the latest change over both,
        // in one query. Creating, renaming, deactivating or a new period sets UpdatedAt.
        var latest = await db.ActivityTypes.AsNoTracking().Select(t => (DateTimeOffset?)t.UpdatedAt)
            .Concat(db.Professionals.AsNoTracking().Select(p => (DateTimeOffset?)p.UpdatedAt))
            .MaxAsync(cancellationToken);
        return latest is { } at ? at.UtcTicks.ToString(System.Globalization.CultureInfo.InvariantCulture) : "none";
    }
}
