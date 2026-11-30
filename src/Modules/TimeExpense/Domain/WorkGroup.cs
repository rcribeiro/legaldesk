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

    public IReadOnlyList<WorkGroupMember> Members => _members;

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

    /// <summary>Replaces the members; a Professional once per group (the caller validates).</summary>
    public void SetMembers(IEnumerable<(Guid ProfessionalId, WorkGroupRole Role)> members, string user, DateTimeOffset now)
    {
        var wanted = members.ToDictionary(m => m.ProfessionalId, m => m.Role);
        _members.RemoveAll(m => !wanted.ContainsKey(m.ProfessionalId));
        foreach (var member in _members)
        {
            member.Role = wanted[member.ProfessionalId];
        }

        foreach (var (professionalId, role) in wanted.Where(w => _members.All(m => m.ProfessionalId != w.Key)))
        {
            _members.Add(new WorkGroupMember(professionalId, role));
        }

        Touch(user, now);
    }

    /// <summary>
    /// The rights the Leader <paramref name="leaderId"/> has over <paramref name="otherId"/> in this group, ignoring
    /// <see cref="Active"/> and purposes (the directory filters those): none unless the first is a Leader.
    /// </summary>
    public IReadOnlySet<WorkGroupRight> RightsOf(Guid leaderId, Guid otherId)
    {
        var leader = _members.FirstOrDefault(m => m.ProfessionalId == leaderId);
        var other = _members.FirstOrDefault(m => m.ProfessionalId == otherId);
        return leader?.Role != WorkGroupRole.Leader || other is null || leaderId == otherId ? new HashSet<WorkGroupRight>() : RightsOver(other.Role);
    }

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

    internal WorkGroupMember(Guid professionalId, WorkGroupRole role)
    {
        ProfessionalId = professionalId;
        Role = role;
    }

    public Guid ProfessionalId { get; private set; }
    public WorkGroupRole Role { get; internal set; }
}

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
