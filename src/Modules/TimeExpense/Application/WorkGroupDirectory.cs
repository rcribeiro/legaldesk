using System.Linq.Expressions;
using LegalDesk.Modules.TimeExpense.Contracts;
using LegalDesk.Modules.TimeExpense.Domain;
using LegalDesk.Modules.TimeExpense.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Modules.TimeExpense.Application;

/// <summary>
/// <see cref="IWorkGroupDirectory"/> over this module's Work Groups (docs/specs/work-groups.md, "Rights"). Scoped to the
/// request: the actor's Professional is read once, and the groups they lead once per purpose (one query with their members,
/// served by <c>work_group_member (professional_id)</c> and the members' primary key), so a list asking for 200 entries reads
/// the database at most twice.
/// </summary>
internal sealed class WorkGroupDirectory(TimeExpenseDbContext db) : IWorkGroupDirectory
{
    private readonly Dictionary<string, Guid?> _own = new(StringComparer.Ordinal);
    private readonly Dictionary<(Guid, WorkGroupPurpose), IReadOnlyDictionary<Guid, WorkGroupAuthority>> _managed = [];

    public async Task<bool> CanAsync(string login, WorkGroupRight right, Guid professionalId, WorkGroupPurpose purpose, CancellationToken cancellationToken)
    {
        var own = await OwnAsync(login, cancellationToken);
        if (own is null)
        {
            return false;
        }

        if (own == professionalId)
        {
            return true;
        }

        return (await ManagedAsync(login, purpose, cancellationToken)).TryGetValue(professionalId, out var authority) && authority.Rights.Contains(right);
    }

    public async Task<IReadOnlyDictionary<Guid, WorkGroupAuthority>> ManagedAsync(string login, WorkGroupPurpose purpose, CancellationToken cancellationToken)
    {
        if (await OwnAsync(login, cancellationToken) is not { } own)
        {
            return new Dictionary<Guid, WorkGroupAuthority>();
        }

        if (_managed.TryGetValue((own, purpose), out var cached))
        {
            return cached;
        }

        // Active groups with the purpose where the actor leads (LegalDesk 12 skipped the purpose for members; ADR-0043 §4).
        var groups = await db.WorkGroups.AsNoTracking().Where(Serves(purpose)).Where(g => g.Active)
            .Where(g => g.Members.Any(m => m.ProfessionalId == own && m.Role == WorkGroupRole.Leader))
            .ToListAsync(cancellationToken);
        var rights = new Dictionary<Guid, (HashSet<WorkGroupRight> Rights, bool Leads)>();
        foreach (var group in groups)
        {
            foreach (var member in group.Members.Where(m => m.ProfessionalId != own))
            {
                var over = group.RightsOver(member.Role);
                if (over.Count == 0)
                {
                    continue;
                }

                if (!rights.TryGetValue(member.ProfessionalId, out var current))
                {
                    current = ([], false);
                }

                current.Rights.UnionWith(over);
                rights[member.ProfessionalId] = (current.Rights, current.Leads || member.Role == WorkGroupRole.Member);
            }
        }

        IReadOnlyDictionary<Guid, WorkGroupAuthority> result = rights.ToDictionary(r => r.Key, r => new WorkGroupAuthority(r.Value.Rights, r.Value.Leads));
        _managed[(own, purpose)] = result;
        return result;
    }

    private async Task<Guid?> OwnAsync(string login, CancellationToken ct)
    {
        if (!_own.TryGetValue(login, out var id))
        {
            id = await TimeEntryScope.OwnProfessionalIdAsync(db, login, ct);
            _own[login] = id;
        }

        return id;
    }

    /// <summary>The group's column for the purpose, as a filter the database runs.</summary>
    private static Expression<Func<WorkGroup, bool>> Serves(WorkGroupPurpose purpose) => purpose switch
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
