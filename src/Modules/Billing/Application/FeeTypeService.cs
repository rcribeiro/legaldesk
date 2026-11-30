using LegalDesk.Modules.Billing.Domain;
using LegalDesk.Modules.Billing.Infrastructure;
using LegalDesk.Platform.Tenancy.Contracts.Lists;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Modules.Billing.Application;

/// <summary>Fee Types (glossary: Fee Type; ADR-0045 §8, docs/specs/billing-arrangements.md §4). Changed by Users with <c>billing-arrangements.fee-types</c>.</summary>
internal sealed class FeeTypeService(BillingDbContext db, BillingClock clock)
{
    /// <summary>The fields the Fee Types list may be sorted and filtered by (docs/ux/list-parity.md).</summary>
    public static readonly ListFields<FeeType> Fields = new ListFields<FeeType>()
        .Code("code", t => t.Code)
        .Text("name", t => t.Name, key: t => t.NameSearch)
        .Enum("method", t => t.Method)
        .Boolean("active", t => t.Active)
        .ThenBy(t => t.Id)
        .SortByDefault("name,code");

    public async Task<IReadOnlyList<FeeType>> ListAsync(bool? active, ListCriteria<FeeType> criteria, CancellationToken ct)
    {
        var query = db.FeeTypes.AsNoTracking();
        if (active is { } a)
        {
            query = query.Where(t => t.Active == a);
        }

        return await criteria.Order(criteria.Filter(query), db.Database).ToListAsync(ct);
    }

    /// <summary>Every Fee Type the list shows with these filters, in its order, as a CSV export.</summary>
    public async Task<ListExport> ExportAsync(bool? active, ListCriteria<FeeType> criteria, CancellationToken ct)
    {
        var rows = await ListAsync(active, criteria, ct);
        return ListExport.Of(rows.Count, () => rows.ToAsyncEnumerable(), [
            ("code", t => t.Code), ("name", t => t.Name), ("name_en", t => t.NameEn), ("name_es", t => t.NameEs),
            ("method", t => t.Method.ToString()), ("active", t => t.Active)]);
    }

    public async Task<FeeType?> GetAsync(Guid id, CancellationToken ct) =>
        await db.FeeTypes.AsNoTracking().FirstOrDefaultAsync(t => t.Id == id, ct);

    public async Task<Outcome<FeeType>> CreateAsync(FeeTypeData data, Actor actor, CancellationToken ct)
    {
        var problems = await ValidateAsync(data, existing: null, ct);
        if (problems.Count > 0)
        {
            return Outcome<FeeType>.Invalid(problems);
        }

        var type = FeeType.Create(data, actor.Login, clock.Now);
        db.FeeTypes.Add(type);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            if (await CodeTakenAsync(type, ct))
            {
                return DuplicateCode();
            }

            throw;
        }

        return Outcome<FeeType>.Ok(type);
    }

    public async Task<Outcome<FeeType>> UpdateAsync(Guid id, int version, FeeTypeData data, Actor actor, CancellationToken ct)
    {
        var type = await db.FeeTypes.FirstOrDefaultAsync(t => t.Id == id, ct);
        if (type is null)
        {
            return Outcome<FeeType>.Missing();
        }

        if (type.Version != version)
        {
            return Outcome<FeeType>.Conflict();
        }

        var problems = await ValidateAsync(data, type, ct);
        if (problems.Count > 0)
        {
            return Outcome<FeeType>.Invalid(problems);
        }

        type.Update(data, actor.Login, clock.Now);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Outcome<FeeType>.Conflict();
        }
        catch (DbUpdateException)
        {
            if (await CodeTakenAsync(type, ct))
            {
                return DuplicateCode();
            }

            throw;
        }

        return Outcome<FeeType>.Ok(type);
    }

    /// <summary>
    /// Two saves with the same code at once both pass the check above; the unique index on UPPER(code) refuses the second, and
    /// it gets the same answer as if it had come later.
    /// </summary>
    private async Task<bool> CodeTakenAsync(FeeType type, CancellationToken ct)
    {
        var upper = type.Code.ToUpperInvariant();
        var id = type.Id;
        db.ChangeTracker.Clear();
        return await db.FeeTypes.AsNoTracking().AnyAsync(t => t.Id != id && t.Code.ToUpper() == upper, ct);
    }

    private static Outcome<FeeType> DuplicateCode() => Outcome<FeeType>.Invalid("code", "duplicate-code", "Another Fee Type already has this code.");

    private async Task<List<FieldProblem>> ValidateAsync(FeeTypeData data, FeeType? existing, CancellationToken ct)
    {
        var problems = new List<FieldProblem>();
        var code = data.Code?.Trim() ?? "";
        if (code.Length == 0)
        {
            problems.Add(new("code", "required", "The code is required."));
        }
        else if (code.Length > FeeType.CodeMaxLength)
        {
            problems.Add(new("code", "too-long", $"At most {FeeType.CodeMaxLength} characters."));
        }
        else
        {
            var upper = code.ToUpperInvariant();
            var exceptId = existing?.Id;
            if (await db.FeeTypes.AnyAsync(t => t.Id != exceptId && t.Code.ToUpper() == upper, ct))
            {
                problems.Add(new("code", "duplicate-code", "Another Fee Type already has this code."));
            }
        }

        if (string.IsNullOrWhiteSpace(data.Name))
        {
            problems.Add(new("name", "required", "The name is required."));
        }

        foreach (var (path, name) in new[] { ("name", data.Name), ("nameEn", data.NameEn), ("nameEs", data.NameEs) })
        {
            if (name is not null && name.Trim().Length > FeeType.NameMaxLength)
            {
                problems.Add(new(path, "too-long", $"At most {FeeType.NameMaxLength} characters."));
            }
        }

        if (!Enum.IsDefined(data.Method))
        {
            problems.Add(new("method", "invalid-method", "Choose one of the billing methods."));
        }
        else if (existing is not null && existing.Method != data.Method)
        {
            // Arrangements are validated and billed by their Fee Type's method: changing it would change how they bill.
            problems.Add(new("method", "method-locked", "The billing method can't change; add another Fee Type instead."));
        }

        return problems;
    }
}
