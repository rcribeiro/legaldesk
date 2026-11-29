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
    public const int UsersMaxLength = 4000;

    private ReclassificationWindow()
    {
        Reason = CreatedBy = UserLogins = "";
    }

    public Guid Id { get; private set; }

    /// <summary>The sign-ins that may use it, one per line; empty: anyone who may edit those entries.</summary>
    public string UserLogins { get; private set; }

    public IReadOnlyList<string> Users => UserLogins.Split('\n', StringSplitOptions.RemoveEmptyEntries);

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

    public static ReclassificationWindow Create(ReclassificationWindowData data, string user, DateTimeOffset now) =>
        new()
        {
            Id = Guid.CreateVersion7(now),
            UserLogins = string.Join('\n', data.Users.Select(u => u.Trim().ToLowerInvariant()).Where(u => u.Length > 0).Distinct()),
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

    public bool ActiveAt(DateTimeOffset now) => EndedAt is null && now < Until;

    /// <summary>Whether <paramref name="login"/> may reclassify an entry of this Professional, day, Matter and Client under it.</summary>
    public bool Covers(string login, Guid professionalId, DateOnly day, Guid matterId, Guid clientId, DateTimeOffset now) =>
        ActiveAt(now) && From <= day && day <= To
        && (UserLogins.Length == 0 || Users.Contains(login.Trim().ToLowerInvariant(), StringComparer.Ordinal))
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
