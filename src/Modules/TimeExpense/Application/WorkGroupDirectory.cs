using System.Linq.Expressions;
using LegalDesk.Modules.TimeExpense.Contracts;
using LegalDesk.Modules.TimeExpense.Domain;
using LegalDesk.Modules.TimeExpense.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Modules.TimeExpense.Application;

/// <summary>
/// The days one Leader may act for one Professional through one group, with what they may do: the overlap of the Leader's
/// and the other's memberships (ADR-0043 amendment). <see cref="To"/> is the first day no longer covered; null while open.
/// </summary>
internal sealed record TeamPeriod(DateOnly From, DateOnly? To, IReadOnlySet<WorkGroupRight> Rights, bool LeadsAsMember)
{
    public bool Covers(DateOnly day) => From <= day && (To is null || day < To);

    /// <summary>Whether the period covers every day from <paramref name="first"/> to <paramref name="last"/>.</summary>
    public bool CoversAll(DateOnly first, DateOnly last) => From <= first && (To is null || last < To);

    /// <summary>
    /// Whether the Leader may approve the other's time in this period (ADR-0043 amendment "Leader and Member at once"): always
    /// when the other is a Member (approving is not recording); a fellow Leader only when the group lets Leaders see each other
    /// and change each other's time, as LegalDesk 12's review needed (the list, then the change right).
    /// </summary>
    public bool MayApprove => LeadsAsMember || Rights.Contains(WorkGroupRight.Change);
}

/// <summary>A User's Work Group authority for one purpose: their Professional, and the periods per Professional they lead.</summary>
internal sealed record TeamAuthority(Guid? Own, IReadOnlyDictionary<Guid, IReadOnlyList<TeamPeriod>> Periods)
{
    public static readonly TeamAuthority None = new(null, new Dictionary<Guid, IReadOnlyList<TeamPeriod>>());

    /// <summary>The rights over <paramref name="professionalId"/> on <paramref name="day"/> (none when no period covers it).</summary>
    public WorkGroupAuthority? On(Guid professionalId, DateOnly day)
    {
        var covering = Periods.GetValueOrDefault(professionalId)?.Where(p => p.Covers(day)).ToList();
        return covering is { Count: > 0 }
            ? new WorkGroupAuthority(covering.SelectMany(p => p.Rights).ToHashSet(), covering.Any(p => p.LeadsAsMember))
            : null;
    }

    /// <summary>Whether a period on <paramref name="day"/> lets the User approve <paramref name="professionalId"/>'s time (<see cref="TeamPeriod.MayApprove"/>).</summary>
    public bool MayApprove(Guid professionalId, DateOnly day) =>
        Periods.GetValueOrDefault(professionalId)?.Any(p => p.Covers(day) && p.MayApprove) == true;

    /// <summary>
    /// True when, on every day from <paramref name="first"/> to <paramref name="last"/>, the User leads
    /// <paramref name="professionalId"/> as a Member with <paramref name="right"/> (one period must cover the whole range).
    /// </summary>
    public bool LeadsMemberThroughout(Guid professionalId, DateOnly first, DateOnly last, WorkGroupRight right) =>
        Periods.GetValueOrDefault(professionalId)?.Any(p => p.LeadsAsMember && p.Rights.Contains(right) && p.CoversAll(first, last)) == true;
}

/// <summary>
/// <see cref="IWorkGroupDirectory"/> over this module's Work Groups (docs/specs/work-groups.md, "Rights"). Scoped to the
/// request: the actor's Professional is read once, and the active groups they ever led for a purpose once, with every
/// membership (two indexed queries), from which it works out, in memory, the periods in which they lead each Professional.
/// An inactive Professional leads no one.
/// </summary>
internal sealed class WorkGroupDirectory(TimeExpenseDbContext db, TimeExpenseClock clock) : IWorkGroupDirectory
{
    private readonly Dictionary<string, (Guid Id, bool Active)?> _own = new(StringComparer.Ordinal);
    private readonly Dictionary<(string, WorkGroupPurpose), TeamAuthority> _authority = [];

    public async Task<bool> CanAsync(string login, WorkGroupRight right, Guid professionalId, WorkGroupPurpose purpose, DateOnly? on, CancellationToken cancellationToken)
    {
        var authority = await AuthorityAsync(login, purpose, cancellationToken);
        if (authority.Own is null && await OwnAsync(login, cancellationToken) is { } own)
        {
            return own.Id == professionalId; // an inactive Professional acts on their own records only
        }

        return authority.Own == professionalId || authority.On(professionalId, on ?? clock.Today)?.Rights.Contains(right) == true;
    }

    public async Task<IReadOnlyDictionary<Guid, WorkGroupAuthority>> ManagedAsync(string login, WorkGroupPurpose purpose, DateOnly? on, CancellationToken cancellationToken)
    {
        var authority = await AuthorityAsync(login, purpose, cancellationToken);
        var day = on ?? clock.Today;
        var result = new Dictionary<Guid, WorkGroupAuthority>();
        foreach (var professionalId in authority.Periods.Keys)
        {
            if (authority.On(professionalId, day) is { } found)
            {
                result[professionalId] = found;
            }
        }

        return result;
    }

    /// <summary>The User's Professional (null when they have none or it is inactive) and every period in which they lead someone.</summary>
    public async Task<TeamAuthority> AuthorityAsync(string login, WorkGroupPurpose purpose, CancellationToken ct)
    {
        if (_authority.TryGetValue((login, purpose), out var cached))
        {
            return cached;
        }

        var authority = TeamAuthority.None;
        if (await OwnAsync(login, ct) is { Active: true } own)
        {
            var id = own.Id;
            // Active groups with the purpose where the actor ever led (LegalDesk 12 skipped the purpose for members; ADR-0043 §4).
            var groups = await db.WorkGroups.AsNoTracking().Where(Serves(purpose)).Where(g => g.Active)
                .Where(g => g.Memberships.Any(m => m.ProfessionalId == id && m.Role == WorkGroupRole.Leader))
                .ToListAsync(ct);
            authority = new TeamAuthority(id, Periods(groups, id));
        }

        _authority[(login, purpose)] = authority;
        return authority;
    }

    /// <summary>For each Professional, the overlaps of the Leader's and their memberships, with the rights each one gives.</summary>
    internal static Dictionary<Guid, IReadOnlyList<TeamPeriod>> Periods(IEnumerable<WorkGroup> groups, Guid leaderId)
    {
        var periods = new Dictionary<Guid, List<TeamPeriod>>();
        foreach (var group in groups)
        {
            foreach (var leading in group.Memberships.Where(m => m.ProfessionalId == leaderId && m.Role == WorkGroupRole.Leader))
            {
                foreach (var other in group.Memberships.Where(m => m.ProfessionalId != leaderId))
                {
                    var rights = group.RightsOver(other.Role);
                    var from = leading.JoinedOn > other.JoinedOn ? leading.JoinedOn : other.JoinedOn;
                    var to = leading.LeftOn is null ? other.LeftOn : other.LeftOn is null ? leading.LeftOn : leading.LeftOn < other.LeftOn ? leading.LeftOn : other.LeftOn;
                    if (rights.Count == 0 || (to is { } end && end <= from))
                    {
                        continue;
                    }

                    if (!periods.TryGetValue(other.ProfessionalId, out var list))
                    {
                        periods[other.ProfessionalId] = list = [];
                    }

                    list.Add(new TeamPeriod(from, to, rights, other.Role == WorkGroupRole.Member));
                }
            }
        }

        return periods.ToDictionary(p => p.Key, p => (IReadOnlyList<TeamPeriod>)p.Value);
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
