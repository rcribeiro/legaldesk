using LegalDesk.Modules.TimeExpense.Domain;
using LegalDesk.Modules.TimeExpense.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Modules.TimeExpense.Application;

/// <summary>
/// Rejection Reasons (glossary; docs/specs/timesheet-policies.md, "Time Approval"): a Tenant Admin list, read by every User
/// (the reasons dialog) and changed with <c>configuration.manage</c>. No delete: an inactive reason stays on past rejections.
/// </summary>
internal sealed class RejectionReasonService(TimeExpenseDbContext db, TimeExpenseClock clock)
{
    /// <summary>At most this many reasons are listed (a Tenant has tens).</summary>
    public const int MaxListed = 500;

    public async Task<IReadOnlyList<RejectionReason>> ListAsync(bool? active, CancellationToken ct)
    {
        var query = db.RejectionReasons.AsNoTracking();
        if (active is { } a)
        {
            query = query.Where(r => r.Active == a);
        }

        return await query.OrderBy(r => r.NameSearch).ThenBy(r => r.Id).Take(MaxListed).ToListAsync(ct);
    }

    public async Task<RejectionReason?> GetAsync(Guid id, CancellationToken ct) => await db.RejectionReasons.AsNoTracking().FirstOrDefaultAsync(r => r.Id == id, ct);

    public async Task<Outcome<RejectionReason>> CreateAsync(string? name, bool? active, Actor actor, CancellationToken ct)
    {
        var problems = await ValidateAsync(name, null, ct);
        if (problems.Count > 0)
        {
            return Outcome<RejectionReason>.Invalid(problems);
        }

        var reason = RejectionReason.Create(name!, active ?? true, actor.Login, clock.Now);
        db.RejectionReasons.Add(reason);
        await db.SaveChangesAsync(ct);
        return Outcome<RejectionReason>.Ok(reason);
    }

    public async Task<Outcome<RejectionReason>> UpdateAsync(Guid id, int version, string? name, bool? active, Actor actor, CancellationToken ct)
    {
        var reason = await db.RejectionReasons.FirstOrDefaultAsync(r => r.Id == id, ct);
        if (reason is null)
        {
            return Outcome<RejectionReason>.Missing();
        }

        if (reason.Version != version)
        {
            return Outcome<RejectionReason>.Conflict();
        }

        var problems = await ValidateAsync(name, reason, ct);
        if (problems.Count > 0)
        {
            return Outcome<RejectionReason>.Invalid(problems);
        }

        reason.Update(name!, active ?? reason.Active, actor.Login, clock.Now);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Outcome<RejectionReason>.Conflict();
        }

        return Outcome<RejectionReason>.Ok(reason);
    }

    /// <summary>A name is required, at most 200 characters, and unique ignoring case and accents among new or renamed reasons.</summary>
    private async Task<List<FieldProblem>> ValidateAsync(string? name, RejectionReason? current, CancellationToken ct)
    {
        var problems = new List<FieldProblem>();
        var trimmed = name?.Trim() ?? "";
        if (trimmed.Length == 0)
        {
            problems.Add(new("name", "required", "The name is required."));
        }
        else if (trimmed.Length > RejectionReason.NameMaxLength)
        {
            problems.Add(new("name", "too-long", $"At most {RejectionReason.NameMaxLength} characters."));
        }
        else
        {
            var key = LegalDesk.Platform.Tenancy.Contracts.Lists.ListText.SearchKey(trimmed);
            var exceptId = current?.Id ?? Guid.Empty;
            if (current?.NameSearch != key && await db.RejectionReasons.AnyAsync(r => r.Id != exceptId && r.NameSearch == key, ct))
            {
                problems.Add(new("name", "duplicate-name", "Another rejection reason already has this name."));
            }
        }

        return problems;
    }
}
