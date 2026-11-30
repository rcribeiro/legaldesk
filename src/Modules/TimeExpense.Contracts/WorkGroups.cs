using System.Text.Json.Serialization;

namespace LegalDesk.Modules.TimeExpense.Contracts;

/// <summary>What a Work Group is for (ADR-0043 §2): a Leader's rights over others apply only through these (§4).</summary>
[JsonConverter(typeof(JsonStringEnumConverter<WorkGroupPurpose>))]
public enum WorkGroupPurpose
{
    TimeEntries,
    Expenses,
    Agenda,
    Deadlines,
    Vacation,
    Hr,
    LegalTeam,
}

/// <summary>What a Leader may do with another Professional's records (ADR-0043 §3): see, record, change, delete.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<WorkGroupRight>))]
public enum WorkGroupRight
{
    See,
    Record,
    Change,
    Delete,
}

/// <summary>A Professional's place in a Work Group: a Leader acts on others, a Member on no one.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<WorkGroupRole>))]
public enum WorkGroupRole
{
    Leader,
    Member,
}

/// <summary>
/// Who may act for whom through Work Groups (ADR-0043 §5; docs/specs/work-groups.md, "Rights"). Only active groups with the
/// asked purpose count, and only on the days both memberships cover (ADR-0043 amendment); an inactive Professional leads no
/// one. A Professional always may act on their own records. Permissions of the Active Profile
/// (<c>time-entries.record-for-others</c>, <c>view-all</c>, ADR-0036) are the caller's to check first. Scoped to the request:
/// the actor's rights per purpose are read once.
/// </summary>
public interface IWorkGroupDirectory
{
    /// <summary>
    /// True when the User signed in as <paramref name="login"/> may do <paramref name="right"/> for <paramref name="professionalId"/>'s
    /// record of the day <paramref name="on"/> (today when null).
    /// </summary>
    Task<bool> CanAsync(string login, WorkGroupRight right, Guid professionalId, WorkGroupPurpose purpose, DateOnly? on, CancellationToken cancellationToken);

    /// <summary>
    /// The Professionals the User leads for <paramref name="purpose"/> on the day <paramref name="on"/> (today when null), each
    /// with the User's authority over them (never the User's own Professional, which is not "managed").
    /// </summary>
    Task<IReadOnlyDictionary<Guid, WorkGroupAuthority>> ManagedAsync(string login, WorkGroupPurpose purpose, DateOnly? on, CancellationToken cancellationToken);
}

/// <summary>
/// What a Leader may do for one Professional, joined over every active group with the purpose: <see cref="Rights"/> always
/// holds <see cref="WorkGroupRight.See"/>; <see cref="LeadsAsMember"/> is true when the Professional is a Member (not a fellow
/// Leader) of one of them, as approving time and Cut-off Unlocks need (ADR-0042 §5).
/// </summary>
public sealed record WorkGroupAuthority(IReadOnlySet<WorkGroupRight> Rights, bool LeadsAsMember);
