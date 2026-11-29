using LegalDesk.Modules.TimeExpense.Domain;
using LegalDesk.Modules.TimeExpense.Infrastructure;
using LegalDesk.Platform.Tenancy.Contracts.Lists;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Modules.TimeExpense.Application;

/// <summary>Categories of Professionals (glossary: Category; docs/specs/professionals.md). Changed by Tenant Admins only.</summary>
internal sealed class CategoryService(TimeExpenseDbContext db, TimeExpenseClock clock)
{
    /// <summary>The fields the Categories list may be sorted and filtered by (docs/ux/list-parity.md); a short list, done in memory.</summary>
    public static readonly ListFields<CategoryListItem> Fields = new ListFields<CategoryListItem>()
        .Code("code", c => c.Code)
        .Text("name", c => c.Name)
        .Boolean("active", c => c.Active)
        .Number("professionals", c => c.Professionals)
        .ThenBy(c => c.Id)
        .SortByDefault("name,code");

    public async Task<IReadOnlyList<CategoryListItem>> ListAsync(bool? active, ListCriteria<CategoryListItem> criteria, CancellationToken ct)
    {
        var query = db.Categories.AsNoTracking();
        if (active is { } a)
        {
            query = query.Where(c => c.Active == a);
        }

        var categories = await query.OrderBy(c => c.Name).ThenBy(c => c.Code).ToListAsync(ct);

        // How many Professionals each Category has this month, so an admin sees what a change affects.
        // Read in memory with their periods: Tenants have at most a few thousand Professionals (ADR-0033).
        var today = clock.Today;
        var working = await db.Professionals.AsNoTracking().Where(p => p.Status == ProfessionalStatus.Active).ToListAsync(ct);
        var counts = working.GroupBy(p => p.PeriodFor(today).CategoryId).ToDictionary(g => g.Key, g => g.Count());
        var items = categories.Select(c => new CategoryListItem(c.Id, c.Code, c.Name, c.Active, c.DailyLimitMinutes, c.Version, counts.GetValueOrDefault(c.Id)));
        return criteria.Order(criteria.Filter(items), ListText.Comparer).ToList();
    }

    public async Task<Category?> GetAsync(Guid id, CancellationToken ct) =>
        await db.Categories.AsNoTracking().FirstOrDefaultAsync(c => c.Id == id, ct);

    public async Task<Outcome<Category>> CreateAsync(CategoryData data, Actor actor, CancellationToken ct)
    {
        var problems = await ValidateAsync(data, exceptId: null, ct);
        if (problems.Count > 0)
        {
            return Outcome<Category>.Invalid(problems);
        }

        var category = Category.Create(data, actor.Login, clock.Now);
        db.Categories.Add(category);
        await db.SaveChangesAsync(ct);
        return Outcome<Category>.Ok(category);
    }

    public async Task<Outcome<Category>> UpdateAsync(Guid id, int version, CategoryData data, Actor actor, CancellationToken ct)
    {
        var category = await db.Categories.FirstOrDefaultAsync(c => c.Id == id, ct);
        if (category is null)
        {
            return Outcome<Category>.Missing();
        }

        if (category.Version != version)
        {
            return Outcome<Category>.Conflict();
        }

        var problems = await ValidateAsync(data, id, ct);
        if (problems.Count > 0)
        {
            return Outcome<Category>.Invalid(problems);
        }

        category.Update(data, actor.Login, clock.Now);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Outcome<Category>.Conflict();
        }

        return Outcome<Category>.Ok(category);
    }

    private async Task<List<FieldProblem>> ValidateAsync(CategoryData data, Guid? exceptId, CancellationToken ct)
    {
        var problems = new List<FieldProblem>();
        var code = data.Code?.Trim() ?? "";
        var name = data.Name?.Trim() ?? "";
        if (code.Length == 0)
        {
            problems.Add(new("code", "required", "The code is required."));
        }
        else if (code.Length > Category.CodeMaxLength)
        {
            problems.Add(new("code", "too-long", $"At most {Category.CodeMaxLength} characters."));
        }
        else
        {
            var upper = code.ToUpperInvariant();
            if (await db.Categories.AnyAsync(c => c.Id != exceptId && c.Code.ToUpper() == upper, ct))
            {
                problems.Add(new("code", "duplicate-code", "Another Category already has this code."));
            }
        }

        if (name.Length == 0)
        {
            problems.Add(new("name", "required", "The name is required."));
        }
        else if (name.Length > Category.NameMaxLength)
        {
            problems.Add(new("name", "too-long", $"At most {Category.NameMaxLength} characters."));
        }

        if (data.DailyLimitMinutes is { } limit && (limit < 1 || limit > TimeEntryRules.MinutesPerDay))
        {
            problems.Add(new("dailyLimitMinutes", "invalid-daily-limit", "The daily hour limit must be more than zero and at most 24 hours."));
        }

        return problems;
    }
}

public sealed record CategoryListItem(Guid Id, string Code, string Name, bool Active, int? DailyLimitMinutes, int Version, int Professionals);
