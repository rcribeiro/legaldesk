using LegalDesk.Modules.Legal.Contracts;
using LegalDesk.Modules.TimeExpense.Contracts;
using LegalDesk.Modules.TimeExpense.Domain;
using LegalDesk.Modules.TimeExpense.Infrastructure;
using LegalDesk.Platform.Calendar.Contracts;
using LegalDesk.Platform.Configuration.Contracts;
using LegalDesk.Platform.Identity.Contracts;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Modules.TimeExpense.Application;

/// <summary>
/// Scheduled Vacations (glossary; docs/specs/timesheet-productivity.md §3.9). Scheduling one creates, for each Business Day of
/// the Professional's Office calendar in the range (a partial holiday counts, with the hours it leaves), a Time Entry on the
/// Vacation Matter with the vacation Activity Type, under every rule of a new entry (future days are allowed there: the
/// Complementary Time Client's Matters, ADR-0044). A day that already has time on the Complementary Time Client is skipped, as
/// LegalDesk 12 did (LancamentoTimesheetFerias.cs:181-212). Changing the range removes the entries of the days that leave it and
/// creates those of the days that join; canceling removes them all. An entry that can no longer change (approved, closed period,
/// billed) stays and is reported. Who: the Professional's own User, whoever records for them (<c>record-for-others</c>, a Work
/// Group with the time-entries purpose), or a Leader of a Work Group with the vacation purpose.
/// </summary>
internal sealed class ScheduledVacationService(
    TimeExpenseDbContext db, TimeEntryService entries, IMatterDirectory matters, ITenantSettings settings, IBusinessDays businessDays,
    IWorkGroupDirectory workGroups, TimeExpenseClock clock)
{
    public async Task<Outcome<IReadOnlyList<ScheduledVacationView>>> ListAsync(Guid? professionalId, Actor actor, CancellationToken ct)
    {
        if ((professionalId ?? await entries.OwnProfessionalOfAsync(actor, ct)) is not { } pid || !await MaySeeAsync(actor, pid, ct))
        {
            return Outcome<IReadOnlyList<ScheduledVacationView>>.Missing();
        }

        var list = await db.ScheduledVacations.AsNoTracking().Where(v => v.ProfessionalId == pid)
            .OrderByDescending(v => v.From).Take(100).ToListAsync(ct);
        return Outcome<IReadOnlyList<ScheduledVacationView>>.Ok(list.Select(View).ToList());
    }

    public async Task<Outcome<VacationResult>> CreateAsync(ScheduledVacationInput input, Actor actor, CancellationToken ct)
    {
        if ((input.ProfessionalId ?? await entries.OwnProfessionalOfAsync(actor, ct)) is not { } pid)
        {
            return new(default, [new("professionalId", "not-your-professional", "Only Users linked to a Professional schedule their vacations.")], Forbidden: true);
        }

        if (!await MayScheduleAsync(actor, pid, ct))
        {
            return new(default, [new("professionalId", "not-your-professional", "You can't schedule this Professional's vacations.")], Forbidden: true);
        }

        var (data, problems) = await ValidateAsync(pid, input, ct);
        if (data is null)
        {
            return Outcome<VacationResult>.Invalid(problems);
        }

        var vacation = ScheduledVacation.Create(data, actor.Login, clock.Now);
        db.ScheduledVacations.Add(vacation);
        await db.SaveChangesAsync(ct);
        var items = await CreateEntriesAsync(vacation, Days(vacation.From, vacation.To), actor, ct);
        return Outcome<VacationResult>.Ok(new VacationResult(View(vacation), items));
    }

    /// <summary>A new range or new fields: days that leave lose their entries, days that join get theirs. Entries already made keep their time and text.</summary>
    public async Task<Outcome<VacationResult>> UpdateAsync(Guid id, int version, ScheduledVacationInput input, Actor actor, CancellationToken ct)
    {
        if (await db.ScheduledVacations.FirstOrDefaultAsync(v => v.Id == id, ct) is not { } vacation || !await MaySeeAsync(actor, vacation.ProfessionalId, ct))
        {
            return Outcome<VacationResult>.Missing();
        }

        if (vacation.Version != version || vacation.Canceled)
        {
            return Outcome<VacationResult>.Conflict();
        }

        if (!await MayScheduleAsync(actor, vacation.ProfessionalId, ct))
        {
            return new(default, [new("professionalId", "not-your-professional", "You can't schedule this Professional's vacations.")], Forbidden: true);
        }

        var (data, problems) = await ValidateAsync(vacation.ProfessionalId, input, ct);
        if (data is null)
        {
            return Outcome<VacationResult>.Invalid(problems);
        }

        var before = Days(vacation.From, vacation.To);
        vacation.Change(data, actor.Login, clock.Now);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Outcome<VacationResult>.Conflict();
        }

        var after = Days(vacation.From, vacation.To);
        var removed = await RemoveEntriesAsync(vacation.Id, before.Except(after).ToHashSet(), actor, ct);
        var created = await CreateEntriesAsync(vacation, after.Except(before).ToList(), actor, ct);
        return Outcome<VacationResult>.Ok(new VacationResult(View(vacation), [.. removed, .. created]));
    }

    public async Task<Outcome<VacationResult>> CancelAsync(Guid id, int version, Actor actor, CancellationToken ct)
    {
        if (await db.ScheduledVacations.FirstOrDefaultAsync(v => v.Id == id, ct) is not { } vacation || !await MaySeeAsync(actor, vacation.ProfessionalId, ct))
        {
            return Outcome<VacationResult>.Missing();
        }

        if (vacation.Version != version || vacation.Canceled)
        {
            return Outcome<VacationResult>.Conflict();
        }

        if (!await MayScheduleAsync(actor, vacation.ProfessionalId, ct))
        {
            return new(default, [new("professionalId", "not-your-professional", "You can't schedule this Professional's vacations.")], Forbidden: true);
        }

        vacation.Cancel(actor.Login, clock.Now);
        await db.SaveChangesAsync(ct);
        var removed = await RemoveEntriesAsync(vacation.Id, null, actor, ct);
        return Outcome<VacationResult>.Ok(new VacationResult(View(vacation), removed));
    }

    /// <summary>Creates the entries of <paramref name="days"/> that are working days, one at a time, each answered.</summary>
    private async Task<List<CopyItem>> CreateEntriesAsync(ScheduledVacation vacation, IReadOnlyCollection<DateOnly> days, Actor actor, CancellationToken ct)
    {
        var items = new List<CopyItem>();
        if (days.Count == 0)
        {
            return items;
        }

        var professional = await db.Professionals.AsNoTracking().FirstAsync(p => p.Id == vacation.ProfessionalId, ct);
        var calendars = await businessDays.GetAllAsync(ct);
        var expected = HoursTarget.ExpectedDays(professional, days.Min(), days.Max(), calendars).ToDictionary(d => d.Day, d => HoursTarget.WholeMinutes(d.ExpectedMinutes));

        // Days that already have time on the Complementary Time Client (another vacation, a day off) are skipped, as LegalDesk 12 did.
        var clientId = (await settings.GetAsync(ct)).Id(TimeExpenseSettings.ComplementaryTimeClientId);
        var recorded = await db.TimeEntries.AsNoTracking()
            .Where(e => e.ProfessionalId == vacation.ProfessionalId && e.WorkedOn >= days.Min() && e.WorkedOn <= days.Max())
            .Select(e => new { e.WorkedOn, e.MatterId }).ToListAsync(ct);
        var clients = await matters.GetAsync(recorded.Select(r => r.MatterId).Distinct().ToList(), ct);
        var taken = recorded.Where(r => clients.GetValueOrDefault(r.MatterId)?.ClientId == clientId).Select(r => r.WorkedOn).ToHashSet();

        using (entries.Batch())
        {
            foreach (var day in days.Order())
            {
                if (!expected.TryGetValue(day, out var minutes) || minutes <= 0)
                {
                    continue; // a weekend, a holiday, or before the Professional started: no entry
                }

                if (taken.Contains(day))
                {
                    items.Add(new CopyItem(vacation.Id, day, false, null, [new("workedOn", "already-recorded", "This day already has time on the firm's internal client.")]));
                    continue;
                }

                var input = new TimeEntryInput(vacation.ProfessionalId, vacation.MatterId, vacation.ActivityTypeId, day,
                    Math.Min(vacation.DailyMinutes ?? minutes, TimeEntryRules.MinutesPerDay), vacation.Narrative, vacation.Note, null);
                try
                {
                    var outcome = await entries.CreateForVacationAsync(input, vacation.Id, actor, ct);
                    items.Add(new CopyItem(vacation.Id, day, outcome.Value is not null, outcome.Value?.Id, outcome.Problems));
                }
                catch (Exception e) when (e is DbUpdateException or System.Data.Common.DbException)
                {
                    db.ChangeTracker.Clear();
                    items.Add(new CopyItem(vacation.Id, day, false, null, [new("workedOn", "conflict", "This day couldn't be saved now; try again.")]));
                }
            }
        }

        return items;
    }

    /// <summary>Deletes the vacation's entries on <paramref name="days"/> (all when null) through the entries' own rules; refusals are answered.</summary>
    private async Task<List<CopyItem>> RemoveEntriesAsync(Guid vacationId, IReadOnlySet<DateOnly>? days, Actor actor, CancellationToken ct)
    {
        var linked = await db.TimeEntries.AsNoTracking().Where(e => e.ScheduledVacationId == vacationId)
            .Select(e => new { e.Id, e.Version, e.WorkedOn }).ToListAsync(ct);
        var items = new List<CopyItem>();
        foreach (var e in linked.Where(e => days is null || days.Contains(e.WorkedOn)).OrderBy(e => e.WorkedOn))
        {
            var outcome = await entries.DeleteAsync(e.Id, e.Version, actor, ct);
            if (outcome.Value is null)
            {
                items.Add(new CopyItem(vacationId, e.WorkedOn, false, e.Id, outcome.Problems)); // stays: approved, closed or billed
            }
        }

        return items;
    }

    private async Task<(ScheduledVacationData? Data, List<FieldProblem> Problems)> ValidateAsync(Guid professionalId, ScheduledVacationInput input, CancellationToken ct)
    {
        var problems = new List<FieldProblem>();
        var values = await settings.GetAsync(ct);
        var matterId = input.MatterId ?? values.Id(TimeExpenseSettings.VacationMatterId);
        var typeId = input.ActivityTypeId ?? values.Id(TimeExpenseSettings.VacationActivityTypeId);
        if (input.From is not { } from || input.To is not { } to)
        {
            problems.Add(new(input.From is null ? "from" : "to", "required", "Choose the first and last day."));
            return (null, problems);
        }

        if (to < from)
        {
            problems.Add(new("to", "invalid-range", "The last day is before the first."));
        }
        else if (to.DayNumber - from.DayNumber + 1 > ScheduledVacation.MaxDays)
        {
            problems.Add(new("to", "range-too-long", $"A vacation has at most {ScheduledVacation.MaxDays} days.",
                new Dictionary<string, string> { ["days"] = ScheduledVacation.MaxDays.ToString(System.Globalization.CultureInfo.InvariantCulture) }));
        }

        if (input.DailyMinutes is < 1 or > TimeEntryRules.MinutesPerDay)
        {
            problems.Add(new("dailyMinutes", "invalid-duration", "The time is more than 0 and at most 24 hours."));
        }

        if (matterId is null)
        {
            problems.Add(new("matterId", "vacation-matter-not-set", "Set the firm's Vacation Matter in Settings first."));
        }
        else if ((await matters.GetAsync([matterId.Value], ct)).GetValueOrDefault(matterId.Value)?.ClientId is not { } client
            || client != values.Id(TimeExpenseSettings.ComplementaryTimeClientId))
        {
            problems.Add(new("matterId", "vacation-matter-not-of-client", "Vacations go on a Matter of the firm's internal client."));
        }

        if (typeId is null)
        {
            problems.Add(new("activityTypeId", "vacation-activity-type-not-set", "Set the vacation Activity Type in Settings first."));
        }

        var narrative = string.IsNullOrWhiteSpace(input.Narrative) ? "Férias" : input.Narrative.Trim();
        if (narrative.Length > TimeEntry.NarrativeMaxLength || input.Note?.Length > ScheduledVacation.NoteMaxLength)
        {
            problems.Add(new(narrative.Length > TimeEntry.NarrativeMaxLength ? "narrative" : "note", "too-long", "The text is too long."));
        }

        return problems.Count > 0
            ? (null, problems)
            : (new ScheduledVacationData(professionalId, from, to, input.DailyMinutes, matterId!.Value, typeId!.Value, narrative, input.Note), problems);
    }

    /// <summary>The Professional's own User, whoever records their time, or a Leader of a Work Group with the vacation purpose (record right).</summary>
    private async Task<bool> MayScheduleAsync(Actor actor, Guid professionalId, CancellationToken ct) =>
        await entries.MayRecordForAsync(actor, professionalId, clock.Today, ct)
        || (actor.Can(Permissions.TimeEntriesRecord) && await workGroups.CanAsync(actor.Login, WorkGroupRight.Record, professionalId, WorkGroupPurpose.Vacation, clock.Today, ct));

    private async Task<bool> MaySeeAsync(Actor actor, Guid professionalId, CancellationToken ct) =>
        await entries.SeesAsync(actor, professionalId, clock.Today, ct)
        || await workGroups.CanAsync(actor.Login, WorkGroupRight.See, professionalId, WorkGroupPurpose.Vacation, clock.Today, ct);

    private static List<DateOnly> Days(DateOnly from, DateOnly to) =>
        Enumerable.Range(0, to.DayNumber - from.DayNumber + 1).Select(from.AddDays).ToList();

    private static ScheduledVacationView View(ScheduledVacation v) =>
        new(v.Id, v.Version, v.ProfessionalId, v.From, v.To, v.DailyMinutes, v.MatterId, v.ActivityTypeId, v.Narrative, v.Note, v.Canceled);
}

public sealed record ScheduledVacationInput(
    Guid? ProfessionalId, DateOnly? From, DateOnly? To, int? DailyMinutes, Guid? MatterId, Guid? ActivityTypeId, string? Narrative, string? Note);

public sealed record ScheduledVacationView(
    Guid Id, int Version, Guid ProfessionalId, DateOnly From, DateOnly To, int? DailyMinutes, Guid MatterId, Guid ActivityTypeId, string Narrative,
    string? Note, bool Canceled);

/// <summary>A vacation and what happened to each day: entries created, skipped or refused, and entries that couldn't be removed.</summary>
public sealed record VacationResult(ScheduledVacationView Vacation, IReadOnlyList<CopyItem> Days);
