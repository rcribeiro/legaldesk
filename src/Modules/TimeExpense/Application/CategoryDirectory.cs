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
