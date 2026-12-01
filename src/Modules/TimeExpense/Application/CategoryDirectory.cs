using LegalDesk.Modules.TimeExpense.Contracts;
using LegalDesk.Modules.TimeExpense.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Modules.TimeExpense.Application;

/// <summary>Time &amp; Expense's <see cref="ICategoryDirectory"/>: Categories for Billing's Rate Tables, read-only (a short Tenant list).</summary>
internal sealed class CategoryDirectory(TimeExpenseDbContext db) : ICategoryDirectory
{
    public async Task<IReadOnlyList<CategorySummary>> ListAsync(CancellationToken cancellationToken) =>
        await db.Categories.AsNoTracking().OrderBy(c => c.Code)
            .Select(c => new CategorySummary(c.Id, c.Code, c.Name, c.Active, c.LegacyId)).ToListAsync(cancellationToken);
}

/// <summary>Time &amp; Expense's <see cref="IProfessionalPeriods"/>: Professional Periods' Categories, read-only, 500 Professionals per query.</summary>
internal sealed class ProfessionalPeriods(TimeExpenseDbContext db) : IProfessionalPeriods
{
    public async Task<IReadOnlyDictionary<Guid, IReadOnlyList<PeriodCategory>>> CategoriesAsync(IReadOnlyCollection<Guid> professionalIds, CancellationToken cancellationToken)
    {
        var result = new Dictionary<Guid, IReadOnlyList<PeriodCategory>>();
        foreach (var chunk in professionalIds.Distinct().Chunk(500))
        {
            foreach (var p in await db.Professionals.AsNoTracking().Where(p => chunk.Contains(p.Id)).ToListAsync(cancellationToken))
            {
                result[p.Id] = [.. p.Periods.OrderBy(x => x.StartsOn).Select(x => new PeriodCategory(x.StartsOn, x.CategoryId))];
            }
        }

        return result;
    }
}
