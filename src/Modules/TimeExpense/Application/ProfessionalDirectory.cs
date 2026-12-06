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

    public async Task<IReadOnlyList<Guid>> IdsOfPersonsAsync(IReadOnlyCollection<Guid> personIds, CancellationToken cancellationToken)
    {
        var result = new List<Guid>();
        foreach (var chunk in personIds.Distinct().Chunk(500))
        {
            result.AddRange(await db.Professionals.AsNoTracking().Where(p => chunk.Contains(p.PersonId)).Select(p => p.Id).ToListAsync(cancellationToken));
        }

        return result;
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

    public async Task<IReadOnlyList<IReadOnlyList<ProfessionalSpan>>> PeriodSpansAsync(IReadOnlyList<PeriodCondition> conditions, CancellationToken cancellationToken)
    {
        if (conditions.Count == 0)
        {
            return [];
        }

        // Every Period of every Professional, in one query: ≤ 2,000 Professionals with a few Periods each (≈ 60 B a row).
        var periods = await db.Professionals.AsNoTracking()
            .SelectMany(p => p.Periods.Select(x => new { ProfessionalId = p.Id, x.StartsOn, x.OfficeId, x.PracticeGroupId }))
            .ToListAsync(cancellationToken);
        var byProfessional = periods.GroupBy(p => p.ProfessionalId).Select(g => g.OrderBy(p => p.StartsOn).ToList()).ToList();
        var answer = new List<IReadOnlyList<ProfessionalSpan>>(conditions.Count);
        foreach (var condition in conditions)
        {
            var values = condition.Values.ToHashSet();
            var spans = new List<ProfessionalSpan>();
            foreach (var list in byProfessional)
            {
                DateOnly? open = null;
                var opened = false;
                for (var i = 0; i < list.Count; i++)
                {
                    var place = condition.Place == PeriodPlace.Office ? list[i].OfficeId : list[i].PracticeGroupId;
                    var meets = (place is { } v && values.Contains(v)) != condition.Negate;
                    // The first Period also holds before it starts (Professional.PeriodFor): its span opens at "since always".
                    var from = i == 0 ? (DateOnly?)null : list[i].StartsOn;
                    if (meets && !opened)
                    {
                        open = from;
                        opened = true;
                    }
                    else if (!meets && opened)
                    {
                        spans.Add(new ProfessionalSpan(list[i].ProfessionalId, open, list[i].StartsOn));
                        opened = false;
                    }
                }

                if (opened)
                {
                    spans.Add(new ProfessionalSpan(list[0].ProfessionalId, open, null));
                }
            }

            answer.Add(spans);
        }

        return answer;
    }

    public Task<Guid?> OfLoginAsync(string login, CancellationToken cancellationToken) => TimeEntryScope.OwnProfessionalIdAsync(db, login, cancellationToken);
}
