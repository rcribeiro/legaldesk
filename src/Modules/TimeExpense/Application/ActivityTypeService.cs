using LegalDesk.Modules.TimeExpense.Domain;
using LegalDesk.Modules.TimeExpense.Infrastructure;
using LegalDesk.Platform.Tenancy.Contracts.Lists;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Modules.TimeExpense.Application;

/// <summary>Activity Types (glossary: Activity Type; docs/specs/time-entries.md). Changed by Tenant Admins only.</summary>
internal sealed class ActivityTypeService(TimeExpenseDbContext db, TimeExpenseClock clock)
{
    /// <summary>The fields the Activity Types list may be sorted and filtered by (docs/ux/list-parity.md).</summary>
    public static readonly ListFields<ActivityType> Fields = new ListFields<ActivityType>()
        .Text("name", t => t.Name, key: t => t.NameSearch)
        .Boolean("active", t => t.Active)
        .Boolean("zeroesBillableTime", t => t.ZeroesBillableTime)
        .Boolean("protectedFromTotalEdit", t => t.ProtectedFromTotalEdit)
        .ThenBy(t => t.Id)
        .SortByDefault("name");

    public async Task<IReadOnlyList<ActivityType>> ListAsync(bool? active, ListCriteria<ActivityType> criteria, CancellationToken ct)
    {
        var query = db.ActivityTypes.AsNoTracking();
        if (active is { } a)
        {
            query = query.Where(t => t.Active == a);
        }

        return await criteria.Order(criteria.Filter(query), db.Database).ToListAsync(ct);
    }

    public async Task<ActivityType?> GetAsync(Guid id, CancellationToken ct) =>
        await db.ActivityTypes.AsNoTracking().FirstOrDefaultAsync(t => t.Id == id, ct);

    public async Task<Outcome<ActivityType>> CreateAsync(ActivityTypeData data, Actor actor, CancellationToken ct)
    {
        var problems = await ValidateAsync(data, exceptId: null, ct);
        if (problems.Count > 0)
        {
            return Outcome<ActivityType>.Invalid(problems);
        }

        var type = ActivityType.Create(data, actor.Login, clock.Now);
        db.ActivityTypes.Add(type);
        await db.SaveChangesAsync(ct);
        return Outcome<ActivityType>.Ok(type);
    }

    public async Task<Outcome<ActivityType>> UpdateAsync(Guid id, int version, ActivityTypeData data, Actor actor, CancellationToken ct)
    {
        var type = await db.ActivityTypes.FirstOrDefaultAsync(t => t.Id == id, ct);
        if (type is null)
        {
            return Outcome<ActivityType>.Missing();
        }

        if (type.Version != version)
        {
            return Outcome<ActivityType>.Conflict();
        }

        var problems = await ValidateAsync(data, id, ct);
        if (problems.Count > 0)
        {
            return Outcome<ActivityType>.Invalid(problems);
        }

        type.Update(data, actor.Login, clock.Now);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Outcome<ActivityType>.Conflict();
        }

        return Outcome<ActivityType>.Ok(type);
    }

    /// <summary>
    /// A name is required and unique ignoring case among new ones. LegalDesk 12 has no unique name, so migrated duplicates are
    /// kept (no database index) and only a new or renamed type is checked.
    /// </summary>
    private async Task<List<FieldProblem>> ValidateAsync(ActivityTypeData data, Guid? exceptId, CancellationToken ct)
    {
        var problems = new List<FieldProblem>();
        var name = data.Name?.Trim() ?? "";
        if (data.DefaultNarrative?.Trim().Length > ActivityType.DefaultNarrativeMaxLength)
        {
            problems.Add(new("defaultNarrative", "too-long", $"At most {ActivityType.DefaultNarrativeMaxLength} characters."));
        }

        if (name.Length == 0)
        {
            problems.Add(new("name", "required", "The name is required."));
        }
        else if (name.Length > ActivityType.NameMaxLength)
        {
            problems.Add(new("name", "too-long", $"At most {ActivityType.NameMaxLength} characters."));
        }
        else
        {
            var upper = name.ToUpperInvariant();
            var current = exceptId is { } id ? await db.ActivityTypes.AsNoTracking().Where(t => t.Id == id).Select(t => t.Name).FirstOrDefaultAsync(ct) : null;
            if (!string.Equals(current, name, StringComparison.OrdinalIgnoreCase)
                && await db.ActivityTypes.AnyAsync(t => t.Id != exceptId && t.Name.ToUpper() == upper, ct))
            {
                problems.Add(new("name", "duplicate-name", "Another Activity Type already has this name."));
            }
        }

        return problems;
    }
}
