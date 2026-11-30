using System.Linq.Expressions;
using LegalDesk.Modules.TimeExpense.Contracts;
using LegalDesk.Modules.TimeExpense.Domain;
using LegalDesk.Modules.TimeExpense.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Modules.TimeExpense.Application;

/// <summary>
/// <see cref="IWorkGroupDirectory"/> over this module's Work Groups (docs/specs/work-groups.md, "Rights"). Scoped to the
/// request: the actor's Professional is read once, and the active groups they ever led for a purpose once, with every
/// membership (two indexed queries: <c>work_group_member (professional_id)</c> and the group's memberships), so a list asking
/// for 200 entries reads the database at most twice. A right on a day needs the Leader's and the other's memberships to
/// cover that day (ADR-0043 amendment); an inactive Professional leads no one.
/// </summary>
internal sealed class WorkGroupDirectory(TimeExpenseDbContext db, TimeExpenseClock clock) : IWorkGroupDirectory
{
    private readonly Dictionary<string, (Guid Id, bool Active)?> _own = new(StringComparer.Ordinal);
    private readonly Dictionary<(Guid, WorkGroupPurpose), IReadOnlyList<WorkGroup>> _led = [];

    public async Task<bool> CanAsync(string login, WorkGroupRight right, Guid professionalId, WorkGroupPurpose purpose, DateOnly? on, CancellationToken cancellationToken)
    {
        if (await OwnAsync(login, cancellationToken) is not { } own)
        {
            return false;
        }

        if (own.Id == professionalId)
        {
            return true;
        }

        return (await ManagedAsync(login, purpose, on, cancellationToken)).TryGetValue(professionalId, out var authority) && authority.Rights.Contains(right);
    }

    public async Task<IReadOnlyDictionary<Guid, WorkGroupAuthority>> ManagedAsync(string login, WorkGroupPurpose purpose, DateOnly? on, CancellationToken cancellationToken)
    {
        var day = on ?? clock.Today;
        if (await OwnAsync(login, cancellationToken) is not { Active: true } own)
        {
            return new Dictionary<Guid, WorkGroupAuthority>();
        }

        var rights = new Dictionary<Guid, (HashSet<WorkGroupRight> Rights, bool Leads)>();
        foreach (var group in await LedAsync(own.Id, purpose, cancellationToken))
        {
            if (!group.Memberships.Any(m => m.ProfessionalId == own.Id && m.Role == WorkGroupRole.Leader && m.Covers(day)))
            {
                continue;
            }

            foreach (var member in group.Memberships.Where(m => m.ProfessionalId != own.Id && m.Covers(day)))
            {
                var over = group.RightsOver(member.Role);
                if (over.Count == 0)
                {
                    continue;
                }

                var current = rights.TryGetValue(member.ProfessionalId, out var found) ? found : ([], false);
                current.Rights.UnionWith(over);
                rights[member.ProfessionalId] = (current.Rights, current.Leads || member.Role == WorkGroupRole.Member);
            }
        }

        return rights.ToDictionary(r => r.Key, r => new WorkGroupAuthority(r.Value.Rights, r.Value.Leads));
    }

    /// <summary>The active groups with the purpose where the Professional ever led, with every membership (one query, cached).</summary>
    private async Task<IReadOnlyList<WorkGroup>> LedAsync(Guid own, WorkGroupPurpose purpose, CancellationToken ct)
    {
        if (!_led.TryGetValue((own, purpose), out var groups))
        {
            // Active groups with the purpose (LegalDesk 12 skipped the purpose for members; ADR-0043 §4).
            groups = await db.WorkGroups.AsNoTracking().Where(Serves(purpose)).Where(g => g.Active)
                .Where(g => g.Memberships.Any(m => m.ProfessionalId == own && m.Role == WorkGroupRole.Leader))
                .ToListAsync(ct);
            _led[(own, purpose)] = groups;
        }

        return groups;
    }

    private async Task<(Guid Id, bool Active)?> OwnAsync(string login, CancellationToken ct)
    {
        if (!_own.TryGetValue(login, out var own))
        {
            var normalized = Professional.NormalizeLogin(login);
            var row = normalized is null
                ? null
                : await db.Professionals.AsNoTracking().Where(p => p.Login == normalized).Select(p => new { p.Id, p.Status }).FirstOrDefaultAsync(ct);
            own = row is null ? null : (row.Id, row.Status == ProfessionalStatus.Active);
            _own[login] = own;
        }

        return own;
    }

    /// <summary>The group's column for the purpose, as a filter the database runs.</summary>
    internal static Expression<Func<WorkGroup, bool>> Serves(WorkGroupPurpose purpose) => purpose switch
    {
        WorkGroupPurpose.TimeEntries => g => g.ForTimeEntries,
        WorkGroupPurpose.Expenses => g => g.ForExpenses,
        WorkGroupPurpose.Agenda => g => g.ForAgenda,
        WorkGroupPurpose.Deadlines => g => g.ForDeadlines,
        WorkGroupPurpose.Vacation => g => g.ForVacation,
        WorkGroupPurpose.Hr => g => g.ForHr,
        WorkGroupPurpose.LegalTeam => g => g.ForLegalTeam,
        _ => g => false,
    };
}
