using LegalDesk.Platform.Tenancy.Contracts;

namespace LegalDesk.Modules.TimeExpense.Domain;

/// <summary>
/// A reopening of closed days for one Professional until a deadline, with a reason (glossary: Cut-off Unlock; ADR-0042 §4;
/// LegalDesk 12 <c>SIS_TSMONITOR_DESBLOQUEIO</c>, which opened the whole month). Never deleted: ending it early keeps the record.
/// </summary>
public sealed class CutoffUnlock : IVersioned
{
    public const int ReasonMaxLength = 2000;

    /// <summary>An unlock lasts at most this long from when it is created (docs/specs/timesheet-policies.md).</summary>
    public static readonly TimeSpan MaxDuration = TimeSpan.FromDays(30);

    /// <summary>An unlock reopens at most this many days (a quarter).</summary>
    public const int MaxDays = 92;

    private CutoffUnlock()
    {
        Reason = CreatedBy = "";
    }

    public Guid Id { get; private set; }

    public Guid ProfessionalId { get; private set; }

    /// <summary>The first and last days reopened (usually a closed period of a kind in force).</summary>
    public DateOnly From { get; private set; }

    public DateOnly To { get; private set; }

    /// <summary>The days are open until this instant.</summary>
    public DateTimeOffset Until { get; private set; }

    public string Reason { get; private set; }

    public string CreatedBy { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }

    /// <summary>Set when someone ends it before <see cref="Until"/>.</summary>
    public string? EndedBy { get; private set; }

    public DateTimeOffset? EndedAt { get; private set; }

    public string? LegacySource { get; private set; }
    public string? LegacyId { get; private set; }

    public int Version { get; private set; }

    void IVersioned.IncrementVersion() => Version++;

    public static CutoffUnlock Create(Guid professionalId, DateOnly from, DateOnly to, DateTimeOffset until, string reason, string user, DateTimeOffset now) =>
        new()
        {
            Id = Guid.CreateVersion7(now),
            ProfessionalId = professionalId,
            From = from,
            To = to,
            Until = until.ToUniversalTime(),
            Reason = reason.Trim(),
            CreatedBy = user,
            CreatedAt = now,
        };

    /// <summary>In force at <paramref name="now"/>: not ended and before its deadline.</summary>
    public bool ActiveAt(DateTimeOffset now) => EndedAt is null && now < Until;

    public bool Opens(Guid professionalId, DateOnly day, DateTimeOffset now) => ProfessionalId == professionalId && From <= day && day <= To && ActiveAt(now);

    public void End(string user, DateTimeOffset now)
    {
        if (!ActiveAt(now))
        {
            throw new DomainException("already-ended", "This unlock has already ended.");
        }

        EndedBy = user;
        EndedAt = now;
    }
}

/// <summary>
/// A time-limited permission to reclassify closed-period Time Entries (glossary: Reclassification Window; ADR-0042 §4;
/// LegalDesk 12 <c>FAT_EXCECAO_CORTE_TIMESHEET</c>): move them to another Matter or Activity Type, or fix the Narrative, the
/// internal note and the billable flag; never their day, minutes or Professional.
/// </summary>
public sealed class ReclassificationWindow : IVersioned
{
    public const int ReasonMaxLength = 2000;
    public const int MaxUsers = 50;

    private readonly List<ReclassificationWindowUser> _users = [];

    private ReclassificationWindow()
    {
        Reason = CreatedBy = "";
    }

    public Guid Id { get; private set; }

    /// <summary>The known Users (sign-in names) who may use it; none: anyone who may edit those entries.</summary>
    public IReadOnlyList<ReclassificationWindowUser> UserLogins => _users;

    public IReadOnlyList<string> Users => _users.Select(u => u.Login).ToList();

    /// <summary>Optional filters on the entry's current Matter (or its Client) and on its Professional.</summary>
    public Guid? ClientId { get; private set; }

    public Guid? MatterId { get; private set; }

    public Guid? ProfessionalId { get; private set; }

    /// <summary>The days of the entries it covers.</summary>
    public DateOnly From { get; private set; }

    public DateOnly To { get; private set; }

    public DateTimeOffset Until { get; private set; }

    public string Reason { get; private set; }

    public string CreatedBy { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public string? EndedBy { get; private set; }
    public DateTimeOffset? EndedAt { get; private set; }
    public string? LegacySource { get; private set; }
    public string? LegacyId { get; private set; }

    public int Version { get; private set; }

    void IVersioned.IncrementVersion() => Version++;

    public static ReclassificationWindow Create(ReclassificationWindowData data, string user, DateTimeOffset now)
    {
        var window = new ReclassificationWindow
        {
            Id = Guid.CreateVersion7(now),
            ClientId = data.ClientId,
            MatterId = data.MatterId,
            ProfessionalId = data.ProfessionalId,
            From = data.From,
            To = data.To,
            Until = data.Until.ToUniversalTime(),
            Reason = data.Reason.Trim(),
            CreatedBy = user,
            CreatedAt = now,
        };
        window._users.AddRange(data.Users.Select(u => u.Trim().ToLowerInvariant()).Where(u => u.Length > 0).Distinct().Select(u => new ReclassificationWindowUser(u)));
        return window;
    }

    public bool ActiveAt(DateTimeOffset now) => EndedAt is null && now < Until;

    /// <summary>Whether <paramref name="login"/> may use it: anyone when it names nobody.</summary>
    public bool AppliesTo(string login) => _users.Count == 0 || _users.Any(u => u.Login == login.Trim().ToLowerInvariant());

    /// <summary>Whether <paramref name="login"/> may reclassify an entry of this Professional, day, Matter and Client under it.</summary>
    public bool Covers(string login, Guid professionalId, DateOnly day, Guid matterId, Guid clientId, DateTimeOffset now) =>
        ActiveAt(now) && From <= day && day <= To && AppliesTo(login)
        && (ProfessionalId is null || ProfessionalId == professionalId)
        && (MatterId is null || MatterId == matterId)
        && (ClientId is null || ClientId == clientId);

    public void End(string user, DateTimeOffset now)
    {
        if (!ActiveAt(now))
        {
            throw new DomainException("already-ended", "This window has already ended.");
        }

        EndedBy = user;
        EndedAt = now;
    }
}

public sealed record ReclassificationWindowData(
    IReadOnlyList<string> Users, Guid? ClientId, Guid? MatterId, Guid? ProfessionalId, DateOnly From, DateOnly To, DateTimeOffset Until, string Reason);

/// <summary>One User a Reclassification Window names (its own table, so "anyone" is no row rather than an empty text).</summary>
public sealed record ReclassificationWindowUser(string Login);

/// <summary>Which way through a closed period a save used (ADR-0042 §4, §6).</summary>
[System.Text.Json.Serialization.JsonConverter(typeof(System.Text.Json.Serialization.JsonStringEnumConverter<CutoffBypass>))]
public enum CutoffBypass
{
    Unlock,
    ReclassificationWindow,
    Permission,

    /// <summary>The Grace Window of a Rejected entry (ADR-0042 §4): its worker fixes it even in a closed period.</summary>
    GraceWindow,
}

/// <summary>
/// The audit of a save made in a closed period (ADR-0042 §4, §6): which Time Entry, what was done, who and when, and the
/// Cut-off Unlock, Reclassification Window or exemption Permission that allowed it, with its reason. Append-only; it outlives
/// a deleted entry (no foreign key to it).
/// </summary>
public sealed class TimeEntryCutoffUse
{
    public const int ReasonMaxLength = CutoffUnlock.ReasonMaxLength;

    private TimeEntryCutoffUse()
    {
        Action = UsedBy = "";
    }

    public Guid Id { get; private set; }
    public Guid TimeEntryId { get; private set; }

    /// <summary><c>create</c>, <c>update</c> or <c>delete</c>.</summary>
    public string Action { get; private set; }

    public CutoffBypass Bypass { get; private set; }

    /// <summary>The Cut-off Unlock or Reclassification Window used; null for a Permission or the Grace Window.</summary>
    public Guid? ExceptionId { get; private set; }

    /// <summary>The exemption Permission used (<c>time-entries.closed-period</c>); null otherwise.</summary>
    public string? Permission { get; private set; }

    /// <summary>The unlock's or window's reason, as it was then.</summary>
    public string? Reason { get; private set; }

    public string UsedBy { get; private set; }
    public DateTimeOffset UsedAt { get; private set; }

    public static TimeEntryCutoffUse Of(Guid timeEntryId, string action, CutoffBypass bypass, Guid? exceptionId, string? permission, string? reason, string user, DateTimeOffset now) =>
        new()
        {
            Id = Guid.CreateVersion7(now),
            TimeEntryId = timeEntryId,
            Action = action,
            Bypass = bypass,
            ExceptionId = exceptionId,
            Permission = permission,
            Reason = reason,
            UsedBy = user,
            UsedAt = now,
        };
}
