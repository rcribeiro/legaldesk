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
        if ((professionalId ?? await entries.OwnProfessionalAsync(actor, ct)) is not { } pid || !await MaySeeAsync(actor, pid, ct))
        {
            return Outcome<IReadOnlyList<ScheduledVacationView>>.Missing();
        }

        var list = await db.ScheduledVacations.AsNoTracking().Where(v => v.ProfessionalId == pid)
            .OrderByDescending(v => v.From).Take(100).ToListAsync(ct);
        return Outcome<IReadOnlyList<ScheduledVacationView>>.Ok(list.Select(View).ToList());
    }

    public Task<Outcome<VacationResult>> CreateAsync(ScheduledVacationInput input, Actor actor, CancellationToken ct) =>
        CreateAsync(input, actor, null, ct);

    /// <param name="legacyKey">A migrated vacation's legacy key (the Pre-load, ADR-0016); null for one scheduled here.</param>
    internal async Task<Outcome<VacationResult>> CreateAsync(ScheduledVacationInput input, Actor actor, (string Source, string Id)? legacyKey, CancellationToken ct)
    {
        if ((input.ProfessionalId ?? await entries.OwnProfessionalAsync(actor, ct)) is not { } pid)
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
        if (legacyKey is { } key)
        {
            vacation.SetLegacyKey(key.Source, key.Id);
        }

        await using (var transaction = await db.Database.BeginTransactionAsync(ct))
        {
            // Under the Professional's lock, so two overlapping vacations can't both pass the check.
            await entries.LockForReviewAsync([pid], ct);
            if (await OverlapAsync(vacation, ct) is { } overlap)
            {
                return Outcome<VacationResult>.Invalid([overlap]);
            }

            db.ScheduledVacations.Add(vacation);
            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
        }

        var items = await CreateEntriesAsync(vacation, Days(vacation.From, vacation.To), actor, ct);
        return Outcome<VacationResult>.Ok(new VacationResult(View(vacation), items));
    }

    /// <summary>
    /// A new range or new fields: days that leave lose their entries; every day of the range without its entry gets one (those that
    /// join, and those refused or never made before: a save is also the retry, and repairs a crash between the vacation and its
    /// entries). Entries already made keep their time and text; a day whose entry the User deleted or moved is not made again.
    /// </summary>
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
        await using (var transaction = await db.Database.BeginTransactionAsync(ct))
        {
            await entries.LockForReviewAsync([vacation.ProfessionalId], ct);
            if (await OverlapAsync(vacation, ct) is { } overlap)
            {
                return Outcome<VacationResult>.Invalid([overlap]);
            }

            try
            {
                await db.SaveChangesAsync(ct);
                await transaction.CommitAsync(ct);
            }
            catch (DbUpdateConcurrencyException)
            {
                return Outcome<VacationResult>.Conflict();
            }
        }

        var after = Days(vacation.From, vacation.To);
        var removed = await RemoveEntriesAsync(vacation.Id, before.Except(after).ToHashSet(), actor, ct);
        var created = await CreateMissingAsync(vacation, actor, ct);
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

    /// <summary>
    /// Creates the entry of every day of a vacation (not canceled) that has none: the Pre-load's rerun (docs/specs/timesheet-productivity.md
    /// §6) fills the days refused before. Null when there is no such vacation.
    /// </summary>
    internal async Task<IReadOnlyList<CopyItem>?> FillMissingDaysAsync(Guid id, Actor actor, CancellationToken ct) =>
        await db.ScheduledVacations.AsNoTracking().FirstOrDefaultAsync(v => v.Id == id && !v.Canceled, ct) is { } vacation
            ? await CreateMissingAsync(vacation, actor, ct)
            : null;

    /// <summary>The entries of the vacation's days that have none yet (non-working days are skipped by <see cref="CreateEntriesAsync"/>).</summary>
    private async Task<List<CopyItem>> CreateMissingAsync(ScheduledVacation vacation, Actor actor, CancellationToken ct)
    {
        // Days it made once stay made, even when the User deleted or moved that entry since: only refused or never created ones return.
        var made = (await db.ScheduledVacationDays.AsNoTracking().Where(d => d.VacationId == vacation.Id).Select(d => d.Day).ToListAsync(ct)).ToHashSet();
        return await CreateEntriesAsync(vacation, Days(vacation.From, vacation.To).Where(d => !made.Contains(d)).ToList(), actor, ct);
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

        // Days that already have time on the Complementary Time Client (another vacation, a day off) are refused already-recorded,
        // as LegalDesk 12 skipped them; checked per day under the Professional's lock, with the save.
        var clientId = (await settings.GetAsync(ct)).Id(TimeExpenseSettings.ComplementaryTimeClientId);

        using (entries.Batch())
        {
            foreach (var day in days.Order())
            {
                if (!expected.TryGetValue(day, out var minutes) || minutes <= 0)
                {
                    continue; // a weekend, a holiday, or before the Professional started: no entry
                }

                // Not billable (docs/specs/timesheet-productivity.md §3.9, "Effect"): time off is never billed to a Client.
                var input = new TimeEntryInput(vacation.ProfessionalId, vacation.MatterId, vacation.ActivityTypeId, day,
                    Math.Min(vacation.DailyMinutes ?? minutes, TimeEntryRules.MinutesPerDay), vacation.Narrative, vacation.Note, Billable: false);
                try
                {
                    var outcome = await entries.CreateForVacationAsync(input, vacation.Id, clientId, actor, ct);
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
            var outcome = await entries.DeleteForVacationAsync(e.Id, e.Version, vacationId, actor, ct);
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

    /// <summary>
    /// The Professional's own User, whoever records their time, or a Leader of a Work Group with the vacation purpose (record right)
    /// with <c>time-entries.edit-team</c> (spec §3.9; ADR-0043 amendment: leading is scope, the Permission is authority).
    /// </summary>
    private async Task<bool> MayScheduleAsync(Actor actor, Guid professionalId, CancellationToken ct) =>
        await entries.MayRecordForAsync(actor, professionalId, clock.Today, ct)
        || (actor.Can(Permissions.TimeEntriesRecord) && actor.Can(Permissions.TimeEntriesEditTeam)
            && await workGroups.CanAsync(actor.Login, WorkGroupRight.Record, professionalId, WorkGroupPurpose.Vacation, clock.Today, ct));

    /// <summary>Another vacation of the Professional (not canceled) sharing a day with this one: refused, a day has one vacation.</summary>
    private async Task<FieldProblem?> OverlapAsync(ScheduledVacation vacation, CancellationToken ct)
    {
        var other = await db.ScheduledVacations.AsNoTracking()
            .Where(v => v.ProfessionalId == vacation.ProfessionalId && v.Id != vacation.Id && !v.Canceled && v.From <= vacation.To && v.To >= vacation.From)
            .OrderBy(v => v.From).Select(v => new { v.From, v.To }).FirstOrDefaultAsync(ct);
        return other is null ? null : new FieldProblem("from", "vacation-overlap", "Another vacation already covers some of these days.",
            new Dictionary<string, string>
            {
                ["from"] = other.From.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture),
                ["to"] = other.To.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture),
            });
    }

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
