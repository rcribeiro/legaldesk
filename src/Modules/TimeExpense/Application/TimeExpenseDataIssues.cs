using LegalDesk.Modules.Legal.Contracts;
using LegalDesk.Modules.TimeExpense.Infrastructure;
using LegalDesk.Platform.DataIssues.Contracts;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Modules.TimeExpense.Application;

/// <summary>
/// The TimeExpense module's Data Issue codes (ADR-0028; docs/specs/migration-professionals.md) and which save resolves them.
/// </summary>
internal static class TimeExpenseDataIssues
{
    public const string Professional = "professional";

    /// <summary>Another Professional has the same Person (two legacy rows for one person, or a Person merge).</summary>
    public const string SharedPerson = "shared-person";

    /// <summary>The Person is a company or foreign entity, not an individual.</summary>
    public const string PersonNotIndividual = "person-not-individual";

    /// <summary>Months between two legacy history rows with no row: the earlier period was extended over them.</summary>
    public const string HistoryGap = "history-gap";

    /// <summary>Legacy history rows that overlap: the later start wins.</summary>
    public const string HistoryOverlap = "history-overlap";

    /// <summary>The legacy current record differs from its latest history row: the current values start a new period.</summary>
    public const string HistoryCurrentMismatch = "history-current-mismatch";

    /// <summary>A legacy history row whose start month can't be read (not <c>YYYY-MM</c>): the row was left out.</summary>
    public const string HistoryInvalidMonth = "history-invalid-month";

    /// <summary>A legacy history row without a Category: the Professional's current Category was used.</summary>
    public const string HistoryCategoryMissing = "history-category-missing";

    /// <summary>Expected hours per day outside 0–24: limited to that range.</summary>
    public const string InvalidDailyHours = "invalid-daily-hours";

    /// <summary>The legacy end date is before the start date: the start date was used.</summary>
    public const string EndDateBeforeStartDate = "end-date-before-start-date";

    /// <summary>A legacy end date in the future: the Professional is Inactive, as LegalDesk 12 treats any end date.</summary>
    public const string EndDateInFuture = "end-date-in-future";

    /// <summary>A legacy placeholder Professional (<c>VIRTUAL = 'S'</c>) used by managerial allocation.</summary>
    public const string VirtualProfessional = "virtual-professional";

    /// <summary>
    /// Saving a Professional validly settles the issues about its own fields and history (the User has seen and confirmed
    /// them). A shared Person is settled when at most one active Professional keeps it; a non-individual Person when the
    /// Person is an individual again.
    /// </summary>
    public static async Task ResolveAfterSaveAsync(
        IDataIssues issues, TimeExpenseDbContext db, Domain.Professional professional, PersonSummary? person, string user, CancellationToken ct)
    {
        await issues.ResolveAsync(Professional, professional.Id,
            [HistoryGap, HistoryOverlap, HistoryCurrentMismatch, HistoryInvalidMonth, HistoryCategoryMissing, InvalidDailyHours, VirtualProfessional], user, ct);
        if (person?.Kind == PersonKinds.Individual)
        {
            await issues.ResolveAsync(Professional, professional.Id, [PersonNotIndividual], user, ct);
        }

        await ResolveSharedPersonAsync(issues, db, professional.PersonId, user, ct);
    }

    /// <summary>A status change sets the end date explicitly, so the legacy end-date issues no longer stand.</summary>
    public static Task ResolveAfterStatusChangeAsync(IDataIssues issues, Guid professionalId, string user, CancellationToken ct) =>
        issues.ResolveAsync(Professional, professionalId, [EndDateBeforeStartDate, EndDateInFuture], user, ct);

    /// <summary>When at most one active Professional holds the Person, none of its Professionals is a duplicate any more.</summary>
    public static async Task ResolveSharedPersonAsync(IDataIssues issues, TimeExpenseDbContext db, Guid personId, string user, CancellationToken ct)
    {
        var holders = await db.Professionals.AsNoTracking().Where(p => p.PersonId == personId)
            .Select(p => new { p.Id, p.Status }).ToListAsync(ct);
        if (holders.Count(h => h.Status == Domain.ProfessionalStatus.Active) <= 1)
        {
            foreach (var holder in holders)
            {
                await issues.ResolveAsync(Professional, holder.Id, [SharedPerson], user, ct);
            }
        }
    }
}

/// <summary>Labels and screen links of Professionals in the Data Issues list (glossary: Data Issue).</summary>
internal sealed class TimeExpenseDataIssueRecords(TimeExpenseDbContext db, IPersonDirectory persons) : IDataIssueRecords
{
    public IReadOnlyCollection<string> Entities { get; } = [TimeExpenseDataIssues.Professional];

    public async Task<IReadOnlyDictionary<Guid, DataIssueRecord>> DescribeAsync(string entity, IReadOnlyCollection<Guid> recordIds, CancellationToken ct)
    {
        var result = new Dictionary<Guid, DataIssueRecord>();
        if (entity != TimeExpenseDataIssues.Professional)
        {
            return result;
        }

        foreach (var chunk in recordIds.Chunk(500)) // Oracle allows at most 1,000 values in an IN list
        {
            var rows = await db.Professionals.AsNoTracking().Where(p => chunk.Contains(p.Id))
                .Select(p => new { p.Id, p.Initials, p.PersonId }).ToListAsync(ct);
            var names = await persons.GetAsync(rows.Select(r => r.PersonId).ToList(), ct);
            foreach (var p in rows)
            {
                var name = names.TryGetValue(p.PersonId, out var person) ? person.Name : "";
                result[p.Id] = new($"{p.Initials} · {name}", $"/professionals/{p.Id}");
            }
        }

        return result;
    }

    public async Task OpenIssuesChangedAsync(string entity, IReadOnlyDictionary<Guid, int> openIssues, CancellationToken ct)
    {
        if (entity != TimeExpenseDataIssues.Professional)
        {
            return;
        }

        foreach (var group in openIssues.GroupBy(r => r.Value))
        {
            foreach (var chunk in group.Select(r => r.Key).Chunk(500))
            {
                var count = group.Key;
                await db.Professionals.Where(p => chunk.Contains(p.Id)).ExecuteUpdateAsync(s => s.SetProperty(p => p.OpenDataIssues, count), ct);
            }
        }
    }
}
