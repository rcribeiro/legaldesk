using LegalDesk.Platform.Tenancy.Contracts;

namespace LegalDesk.Modules.TimeExpense.Domain;

/// <summary>
/// A Scheduled Vacation (glossary; docs/specs/timesheet-productivity.md §3.9): a Professional's vacation from one day to another,
/// recorded once. Each Business Day in it becomes a Time Entry on the Vacation Matter (each entry links back, so shortening or
/// canceling removes the entries of the days that leave it). LegalDesk 12 created them from approved requests
/// (LDWorker LancamentoTimesheetFerias.cs); here there is no approval step until the HR slice (owner, 2026-12-01).
/// </summary>
public sealed class ScheduledVacation : IVersioned
{
    /// <summary>At most this many days in one vacation: a batch of entries (TimeEntryBatches.MaxItems).</summary>
    public const int MaxDays = 62;

    public const int NoteMaxLength = 2000;

    private ScheduledVacation()
    {
        Narrative = CreatedBy = UpdatedBy = "";
    }

    public Guid Id { get; private set; }

    public Guid ProfessionalId { get; private set; }

    public DateOnly From { get; private set; }

    public DateOnly To { get; private set; }

    /// <summary>Minutes a day; null: the hours a day of each day's Professional Period, less a partial holiday's hours off.</summary>
    public int? DailyMinutes { get; private set; }

    /// <summary>The Matter of the entries: the Vacation Matter by default, any Matter of the Complementary Time Client.</summary>
    public Guid MatterId { get; private set; }

    public Guid ActivityTypeId { get; private set; }

    public string Narrative { get; private set; }

    public string? Note { get; private set; }

    public bool Canceled { get; private set; }

    /// <summary>Where a migrated vacation came from (ADR-0016: LegalDesk 12 <c>CAD_AGENDAMENTO_FERIAS</c>); null for vacations scheduled here.</summary>
    public string? LegacySource { get; private set; }

    public string? LegacyId { get; private set; }

    public string CreatedBy { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public string UpdatedBy { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public int Version { get; private set; }

    void IVersioned.IncrementVersion() => Version++;

    public static ScheduledVacation Create(ScheduledVacationData data, string user, DateTimeOffset now)
    {
        var vacation = new ScheduledVacation { Id = Guid.CreateVersion7(now), ProfessionalId = data.ProfessionalId, CreatedBy = user, CreatedAt = now };
        vacation.Change(data, user, now);
        return vacation;
    }

    public void Change(ScheduledVacationData data, string user, DateTimeOffset now)
    {
        From = data.From;
        To = data.To;
        DailyMinutes = data.DailyMinutes;
        MatterId = data.MatterId;
        ActivityTypeId = data.ActivityTypeId;
        Narrative = data.Narrative.Trim();
        Note = string.IsNullOrWhiteSpace(data.Note) ? null : data.Note.Trim();
        UpdatedBy = user;
        UpdatedAt = now;
    }

    internal void SetLegacyKey(string source, string id)
    {
        LegacySource = source;
        LegacyId = id;
    }

    public void Cancel(string user, DateTimeOffset now)
    {
        Canceled = true;
        UpdatedBy = user;
        UpdatedAt = now;
    }
}

public sealed record ScheduledVacationData(
    Guid ProfessionalId, DateOnly From, DateOnly To, int? DailyMinutes, Guid MatterId, Guid ActivityTypeId, string Narrative, string? Note);

/// <summary>
/// A day for which a Scheduled Vacation created its entry (docs/specs/timesheet-productivity.md §3.9). Saving a vacation again
/// creates only the days not here: refused or never created ones. A day whose entry the User deleted or moved stays here, so it
/// doesn't come back; the vacation's own removal (dates changed, canceled) takes the row away with the entry.
/// </summary>
public sealed class ScheduledVacationDay(Guid vacationId, DateOnly day)
{
    public Guid VacationId { get; private set; } = vacationId;

    public DateOnly Day { get; private set; } = day;
}
