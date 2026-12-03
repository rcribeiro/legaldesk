using LegalDesk.Modules.Legal.Contracts;
using LegalDesk.Modules.TimeExpense.Contracts;
using LegalDesk.Modules.TimeExpense.Domain;
using LegalDesk.Modules.TimeExpense.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Modules.TimeExpense.Application;

/// <summary>Time &amp; Expense's <see cref="IProfessionalDirectory"/>: Professionals for earlier modules, read-only (ADR-0051 §4).</summary>
internal sealed class ProfessionalDirectory(TimeExpenseDbContext db, IPersonDirectory persons) : IProfessionalDirectory
{
    public async Task<IReadOnlyDictionary<Guid, ProfessionalSummary>> GetAsync(IReadOnlyCollection<Guid> ids, DateOnly on, CancellationToken cancellationToken)
    {
        var found = new List<Professional>();
        foreach (var chunk in ids.Distinct().Chunk(500))
        {
            found.AddRange(await db.Professionals.AsNoTracking().Where(p => chunk.Contains(p.Id)).ToListAsync(cancellationToken));
        }

        var people = await persons.GetAsync(found.Select(p => p.PersonId).Distinct().ToList(), cancellationToken);
        return found.ToDictionary(p => p.Id, p =>
        {
            var period = p.PeriodFor(on);
            var active = p.StartedOn <= on && (p.Status == ProfessionalStatus.Active || p.LeftOn >= on); // works for the Tenant that day
            return new ProfessionalSummary(p.Id, p.Initials, p.DisplayName ?? people.GetValueOrDefault(p.PersonId)?.Name ?? p.Initials, active, period.Partner, p.Reviewer, p.Login);
        });
    }

    public async Task<IReadOnlyDictionary<string, Guid>> FindByLegacyIdsAsync(string legacySource, IReadOnlyCollection<string> legacyIds, CancellationToken cancellationToken)
    {
        var result = new Dictionary<string, Guid>(StringComparer.Ordinal);
        foreach (var chunk in legacyIds.Distinct().Chunk(500))
        {
            foreach (var p in await db.Professionals.AsNoTracking().Where(p => p.LegacySource == legacySource && chunk.Contains(p.LegacyId!))
                .Select(p => new { p.LegacyId, p.Id }).ToListAsync(cancellationToken))
            {
                result[p.LegacyId!] = p.Id;
            }
        }

        return result;
    }

    public Task<Guid?> OfLoginAsync(string login, CancellationToken cancellationToken) => TimeEntryScope.OwnProfessionalIdAsync(db, login, cancellationToken);
}
