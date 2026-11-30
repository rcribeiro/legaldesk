using LegalDesk.Modules.TimeExpense.Contracts;
using LegalDesk.Platform.Tenancy.Contracts;
using LegalDesk.Platform.Tenancy.Contracts.Lists;

namespace LegalDesk.Modules.TimeExpense.Domain;

/// <summary>
/// A Work Group (glossary; ADR-0043; LegalDesk 12 <c>CAD_GRUPOTS</c>): Professionals, each a Leader or a Member, with purposes
/// that decide what its Leaders may see and do for its Members and for each other. Flat: a hierarchy is several groups.
/// Purposes and rights are one boolean column each, so the directory reads them with plain indexed queries on both databases.
/// </summary>
public sealed class WorkGroup : IVersioned
{
    public const int NameMaxLength = 100;

    private readonly List<WorkGroupMember> _members = [];

    private WorkGroup()
    {
        Name = CreatedBy = UpdatedBy = "";
    }

    public Guid Id { get; private set; }
    public string Name { get; private set; }

    /// <summary>The name's search key (ListText.SearchKey): the list finds and sorts by it ignoring case and accents.</summary>
    public string? NameSearch { get; private set; }

    /// <summary>An inactive group grants nothing (new: LegalDesk 12 could only delete).</summary>
    public bool Active { get; private set; }

    // Purposes (LegalDesk 12 GRUPO_TIMESHEET, GRUPO_DESPESA, GRUPO_AGENDA, CONTROLE_PRAZO, GRUPO_AGEND_FERIAS, RH, EQUIPE_JURIDICA).
    public bool ForTimeEntries { get; private set; }
    public bool ForExpenses { get; private set; }
    public bool ForAgenda { get; private set; }
    public bool ForDeadlines { get; private set; }
    public bool ForVacation { get; private set; }
    public bool ForHr { get; private set; }
    public bool ForLegalTeam { get; private set; }

    // Leaders over Members (GRUPO_INCLUI, GRUPO_ALTERA, GRUPO_EXCLUI).
    public bool MembersRecord { get; private set; }
    public bool MembersChange { get; private set; }
    public bool MembersDelete { get; private set; }

    // Leaders over fellow Leaders (RESP_VISUAL, RESP_INCLUI, RESP_ALTERA, RESP_EXCLUI).
    public bool LeadersSeeLeaders { get; private set; }
    public bool LeadersRecord { get; private set; }
    public bool LeadersChange { get; private set; }
    public bool LeadersDelete { get; private set; }

    /// <summary>Every membership, current and ended: a Leader's rights over a day need both memberships on that day (ADR-0043 amendment).</summary>
    public IReadOnlyList<WorkGroupMember> Memberships => _members;

    /// <summary>The current members (memberships not ended).</summary>
    public IReadOnlyList<WorkGroupMember> Members => _members.Where(m => m.LeftOn is null).ToList();

    /// <summary>Where a migrated row came from (ADR-0016), <c>ldesk.cad_grupots</c>; null for groups created here.</summary>
    public string? LegacySource { get; private set; }

    public string? LegacyId { get; private set; }

    public string CreatedBy { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public string UpdatedBy { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }

    public int Version { get; private set; }

    void IVersioned.IncrementVersion() => Version++;

    public IReadOnlySet<WorkGroupPurpose> Purposes =>
        new[]
        {
            (ForTimeEntries, WorkGroupPurpose.TimeEntries), (ForExpenses, WorkGroupPurpose.Expenses), (ForAgenda, WorkGroupPurpose.Agenda),
            (ForDeadlines, WorkGroupPurpose.Deadlines), (ForVacation, WorkGroupPurpose.Vacation), (ForHr, WorkGroupPurpose.Hr),
            (ForLegalTeam, WorkGroupPurpose.LegalTeam),
        }.Where(p => p.Item1).Select(p => p.Item2).ToHashSet();

    /// <summary>Record, change, delete: what Leaders may do with Members' records (they always see them).</summary>
    public IReadOnlySet<WorkGroupRight> LeadersOverMembers => Rights(MembersRecord, MembersChange, MembersDelete);

    /// <summary>Record, change, delete over fellow Leaders; only with <see cref="LeadersSeeLeaders"/>.</summary>
    public IReadOnlySet<WorkGroupRight> LeadersOverLeaders => Rights(LeadersRecord, LeadersChange, LeadersDelete);

    public bool Serves(WorkGroupPurpose purpose) => Purposes.Contains(purpose);

    public static WorkGroup Create(WorkGroupData data, string user, DateTimeOffset now)
    {
        var group = new WorkGroup { Id = Guid.CreateVersion7(now), CreatedBy = user, CreatedAt = now };
        group.Update(data, user, now);
        return group;
    }

    public void Update(WorkGroupData data, string user, DateTimeOffset now)
    {
        Name = data.Name.Trim();
        NameSearch = ListText.SearchKey(Name);
        Active = data.Active;
        ForTimeEntries = data.Purposes.Contains(WorkGroupPurpose.TimeEntries);
        ForExpenses = data.Purposes.Contains(WorkGroupPurpose.Expenses);
        ForAgenda = data.Purposes.Contains(WorkGroupPurpose.Agenda);
        ForDeadlines = data.Purposes.Contains(WorkGroupPurpose.Deadlines);
        ForVacation = data.Purposes.Contains(WorkGroupPurpose.Vacation);
        ForHr = data.Purposes.Contains(WorkGroupPurpose.Hr);
        ForLegalTeam = data.Purposes.Contains(WorkGroupPurpose.LegalTeam);
        MembersRecord = data.LeadersOverMembers.Contains(WorkGroupRight.Record);
        MembersChange = data.LeadersOverMembers.Contains(WorkGroupRight.Change);
        MembersDelete = data.LeadersOverMembers.Contains(WorkGroupRight.Delete);
        LeadersSeeLeaders = data.LeadersSeeLeaders;
        LeadersRecord = data.LeadersSeeLeaders && data.LeadersOverLeaders.Contains(WorkGroupRight.Record);
        LeadersChange = data.LeadersSeeLeaders && data.LeadersOverLeaders.Contains(WorkGroupRight.Change);
        LeadersDelete = data.LeadersSeeLeaders && data.LeadersOverLeaders.Contains(WorkGroupRight.Delete);
        Touch(user, now);
    }

    /// <summary>
    /// Makes these the current members, from <paramref name="today"/> (the Pre-load: LegalDesk 12 has no dates). See
    /// <see cref="ApplyMembers"/>. True when anything changed.
    /// </summary>
    public bool SetMembers(IEnumerable<(Guid ProfessionalId, WorkGroupRole Role)> members, DateOnly today, string user, DateTimeOffset now) =>
        ApplyMembers(members.Select(m => new WantedMember(m.ProfessionalId, m.Role, null, null)), today, user, now).Count > 0;

    /// <summary>
    /// Applies the member list the editor sends (ADR-0043 amendments). A membership is a Professional in one role, so a
    /// Professional may be a Leader and a Member of the same group at once (two memberships, as LegalDesk 12 allowed): they
    /// lead the Members, and the other Leaders lead them. A current membership not in the list ends today; a new one starts on
    /// its <see cref="WantedMember.JoinedOn"/> (today when not given; it may be in the past, so a new Leader takes over open
    /// months); when a Professional's only role is swapped for the other, the old membership ends the day the new one starts;
    /// a current membership's first day may move; and a <see cref="WantedMember.LeftOn"/> ends it that day. Nothing is
    /// deleted, so the history of who led whom stays. The caller validates first
    /// (<see cref="MemberProblem(IReadOnlyList{WantedMember}, WantedMember, DateOnly)"/>). Returns what changed, for the history.
    /// </summary>
    public IReadOnlyList<MembershipChange> ApplyMembers(IEnumerable<WantedMember> members, DateOnly today, string user, DateTimeOffset now)
    {
        var wanted = members.ToList();
        var changes = new List<MembershipChange>();
        var dropped = _members.Where(m => m.LeftOn is null && !wanted.Any(w => w.ProfessionalId == m.ProfessionalId && w.Role == m.Role)).ToList();
        foreach (var w in wanted)
        {
            var current = _members.FirstOrDefault(m => m.LeftOn is null && m.ProfessionalId == w.ProfessionalId && m.Role == w.Role);
            if (current is not null)
            {
                if (w.JoinedOn is { } joined && joined != current.JoinedOn)
                {
                    changes.Add(new(w.ProfessionalId, MembershipChangeKind.StartMoved, w.Role, null, joined, current.JoinedOn, null));
                    current.SetJoinedOn(joined);
                }

                if (w.LeftOn is { } left)
                {
                    current.LeftOn = left;
                    changes.Add(new(w.ProfessionalId, MembershipChangeKind.Ended, w.Role, null, left, null, null));
                }

                continue;
            }

            var start = w.JoinedOn ?? today;
            // A role swapped for the other (the Professional's only current role leaves, this one comes): the old one ends as this starts.
            var swapped = wanted.Count(x => x.ProfessionalId == w.ProfessionalId) == 1
                ? dropped.SingleOrDefault(m => m.ProfessionalId == w.ProfessionalId)
                : null;
            if (swapped is not null && swapped.JoinedOn == start)
            {
                // The new role starts the day the old one did: the same membership with the other role, never an ended
                // membership that covers no day.
                dropped.Remove(swapped);
                changes.Add(new(w.ProfessionalId, MembershipChangeKind.RoleChanged, w.Role, swapped.Role, start, null, w.LeftOn));
                swapped.ChangeRole(w.Role);
                swapped.LeftOn = w.LeftOn;
                continue;
            }

            if (swapped is not null)
            {
                swapped.LeftOn = start;
                dropped.Remove(swapped);
            }

            _members.Add(new WorkGroupMember(Guid.CreateVersion7(now), w.ProfessionalId, w.Role, start) { LeftOn = w.LeftOn });
            changes.Add(new(w.ProfessionalId, swapped is null ? MembershipChangeKind.Added : MembershipChangeKind.RoleChanged, w.Role, swapped?.Role, start,
                null, w.LeftOn));
        }

        foreach (var gone in dropped)
        {
            gone.LeftOn = today;
            changes.Add(new(gone.ProfessionalId, MembershipChangeKind.Removed, gone.Role, null, today, null, null));
        }

        if (changes.Count > 0)
        {
            Touch(user, now);
        }

        return changes;
    }

    /// <summary>
    /// What is wrong with one wanted membership, or null (codes for the editor's fields): a first day after
    /// <paramref name="today"/> (<c>joined-in-future</c>), an end after it (<c>left-in-future</c>) or not after the first day
    /// (<c>left-before-joined</c>), a role swapped for the other starting before the old one did (<c>role-change-before-start</c>),
    /// or days that another membership of the same Professional in the same role already covers (<c>overlapping-membership</c>).
    /// </summary>
    public (string Field, string Code)? MemberProblem(IReadOnlyList<WantedMember> wanted, WantedMember w, DateOnly today) =>
        MemberProblem(_members, wanted, w, today);

    /// <summary>The same for a group not created yet (no memberships).</summary>
    public static (string Field, string Code)? MemberProblem(IReadOnlyList<WorkGroupMember> memberships, IReadOnlyList<WantedMember> wanted, WantedMember w, DateOnly today)
    {
        var current = memberships.FirstOrDefault(m => m.LeftOn is null && m.ProfessionalId == w.ProfessionalId && m.Role == w.Role);
        var start = current is not null ? w.JoinedOn ?? current.JoinedOn : w.JoinedOn ?? today;
        if (w.JoinedOn > today)
        {
            return ("joinedOn", "joined-in-future");
        }

        if (w.LeftOn > today)
        {
            return ("leftOn", "left-in-future");
        }

        if (w.LeftOn <= start)
        {
            return ("leftOn", "left-before-joined");
        }

        var swapped = current is null && wanted.Count(x => x.ProfessionalId == w.ProfessionalId) == 1
            ? memberships.FirstOrDefault(m => m.LeftOn is null && m.ProfessionalId == w.ProfessionalId && m.Role != w.Role)
            : null;
        if (swapped is not null && start < swapped.JoinedOn)
        {
            return ("joinedOn", "role-change-before-start");
        }

        var end = w.LeftOn ?? DateOnly.MaxValue;
        var others = memberships.Where(m => m.ProfessionalId == w.ProfessionalId && m.Role == w.Role && m != current && m.LeftOn is { } left && left > m.JoinedOn);
        return others.Any(o => o.JoinedOn < end && start < o.LeftOn) ? ("joinedOn", "overlapping-membership") : null;
    }

    /// <summary>The ended memberships, latest first (the editor's "past members").</summary>
    public IReadOnlyList<WorkGroupMember> PastMembers => _members.Where(m => m.LeftOn is not null).OrderByDescending(m => m.LeftOn).ThenBy(m => m.JoinedOn).ToList();

    /// <summary>A membership that already ended (tests, and data set up outside the screens).</summary>
    internal void AddEndedMembership(Guid professionalId, WorkGroupRole role, DateOnly joinedOn, DateOnly leftOn, DateTimeOffset now) =>
        _members.Add(new WorkGroupMember(Guid.CreateVersion7(now), professionalId, role, joinedOn) { LeftOn = leftOn });

    /// <summary>What a Leader may do with a fellow member of the given role.</summary>
    public IReadOnlySet<WorkGroupRight> RightsOver(WorkGroupRole role)
    {
        if (role == WorkGroupRole.Member)
        {
            var rights = new HashSet<WorkGroupRight>(LeadersOverMembers) { WorkGroupRight.See };
            return rights;
        }

        if (!LeadersSeeLeaders)
        {
            return new HashSet<WorkGroupRight>();
        }

        return new HashSet<WorkGroupRight>(LeadersOverLeaders) { WorkGroupRight.See };
    }

    internal void SetLegacyKey(string source, string id)
    {
        LegacySource = source;
        LegacyId = id;
    }

    private void Touch(string user, DateTimeOffset now)
    {
        UpdatedBy = user;
        UpdatedAt = now;
    }

    private static HashSet<WorkGroupRight> Rights(bool record, bool change, bool delete)
    {
        var rights = new HashSet<WorkGroupRight>();
        if (record)
        {
            rights.Add(WorkGroupRight.Record);
        }

        if (change)
        {
            rights.Add(WorkGroupRight.Change);
        }

        if (delete)
        {
            rights.Add(WorkGroupRight.Delete);
        }

        return rights;
    }
}

/// <summary>One Professional in a Work Group (LegalDesk 12 <c>CAD_GRUPOTSPROFISSIONAL</c>, TIPO R = Leader, I = Member).</summary>
public sealed class WorkGroupMember
{
    private WorkGroupMember()
    {
    }

    internal WorkGroupMember(Guid id, Guid professionalId, WorkGroupRole role, DateOnly joinedOn)
    {
        Id = id;
        ProfessionalId = professionalId;
        Role = role;
        JoinedOn = joinedOn;
    }

    public Guid Id { get; private set; }
    public Guid ProfessionalId { get; private set; }
    public WorkGroupRole Role { get; private set; }

    /// <summary>The first day of the membership.</summary>
    public DateOnly JoinedOn { get; private set; }

    /// <summary>The day it ended (removed, or the role changed): it covers the days before it; null while current.</summary>
    public DateOnly? LeftOn { get; internal set; }

    /// <summary>Whether the membership covers <paramref name="day"/>.</summary>
    public bool Covers(DateOnly day) => JoinedOn <= day && (LeftOn is null || day < LeftOn);

    /// <summary>Pre-load: the first day LegalDesk 12 knew of the membership.</summary>
    internal void SetJoinedOn(DateOnly day) => JoinedOn = day;

    /// <summary>A role change that starts the day the membership did (see <see cref="WorkGroup.ApplyMembers"/>).</summary>
    internal void ChangeRole(WorkGroupRole role) => Role = role;
}

/// <summary>
/// One membership as the editor sends it: the Professional, the role, and optionally its first day (today when new and not
/// given; unchanged when current) and the day it ends (the first day no longer covered).
/// </summary>
public sealed record WantedMember(Guid ProfessionalId, WorkGroupRole Role, DateOnly? JoinedOn, DateOnly? LeftOn);

public enum MembershipChangeKind
{
    Added,
    Removed,
    RoleChanged,
    StartMoved,
    Ended,
}

/// <summary>
/// One change of a group's memberships: <see cref="Day"/> is the first day of an added or moved membership, or the day a
/// removed or ended one ended; <see cref="Was"/> a moved membership's old first day; <see cref="LeftOn"/> the end sent with
/// an added one.
/// </summary>
public sealed record MembershipChange(
    Guid ProfessionalId, MembershipChangeKind Kind, WorkGroupRole Role, WorkGroupRole? FromRole, DateOnly Day, DateOnly? Was, DateOnly? LeftOn);

/// <summary>A group's settings as sent (members are sent apart).</summary>
public sealed record WorkGroupData(
    string Name, bool Active, IReadOnlySet<WorkGroupPurpose> Purposes, IReadOnlySet<WorkGroupRight> LeadersOverMembers, bool LeadersSeeLeaders,
    IReadOnlySet<WorkGroupRight> LeadersOverLeaders);

/// <summary>
/// One change of a Work Group, append-only (ADR-0043 §6): who, when and what, e.g. <c>members: +BF (Member) -CF</c>.
/// Professionals are named by initials only.
/// </summary>
public sealed class WorkGroupChange
{
    public const int ChangeMaxLength = 2000;

    private WorkGroupChange()
    {
        Change = ChangedBy = "";
    }

    public Guid Id { get; private set; }
    public Guid WorkGroupId { get; private set; }
    public string Change { get; private set; }
    public string ChangedBy { get; private set; }
    public DateTimeOffset ChangedAt { get; private set; }

    public static WorkGroupChange Of(Guid workGroupId, string change, string user, DateTimeOffset now) => new()
    {
        Id = Guid.CreateVersion7(now),
        WorkGroupId = workGroupId,
        Change = change.Length > ChangeMaxLength ? change[..(ChangeMaxLength - 1)] + "…" : change,
        ChangedBy = user,
        ChangedAt = now,
    };
}
