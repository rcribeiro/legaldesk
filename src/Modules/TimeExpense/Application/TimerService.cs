using LegalDesk.Modules.TimeExpense.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Timer = LegalDesk.Modules.TimeExpense.Domain.Timer;
using TimerFields = LegalDesk.Modules.TimeExpense.Domain.TimerFields;

namespace LegalDesk.Modules.TimeExpense.Application;

/// <summary>
/// Timers (docs/specs/timesheet-productivity.md §3.1): each User drives only their own; starting one pauses the one running, in
/// the same save, and the unique running owner refuses a second running Timer from a racing tab (409). Time comes from the
/// server's clock; every answer carries <c>now</c> so the browser ticks from it. Saving a Timer creates its Time Entry through
/// <see cref="TimeEntryService"/> (every rule of a new entry) and then deletes the Timer (LegalDesk 12 RN-193,
/// TimesheetCronometro.cs:28): a failed entry keeps the Timer, a failed delete never loses the entry.
/// </summary>
internal sealed class TimerService(TimeExpenseDbContext db, TimeEntryService entries, TimeExpenseClock clock)
{
    public async Task<TimerList> ListAsync(Actor actor, CancellationToken ct)
    {
        // Migrated Timers wait unclaimed until their Professional has a sign-in (docs/specs/timesheet-productivity.md §6).
        if (await entries.OwnProfessionalAsync(actor, ct) is { } own)
        {
            await db.Timers.Where(t => t.Owner == Timer.Unclaimed && t.ProfessionalId == own)
                .ExecuteUpdateAsync(u => u.SetProperty(t => t.Owner, actor.Login), ct);
        }

        var timers = await db.Timers.AsNoTracking().Where(t => t.Owner == actor.Login).OrderBy(t => t.CreatedAt).ToListAsync(ct);
        var now = clock.Now;
        return new TimerList(now, timers.Select(t => View(t, now)).ToList());
    }

    public async Task<Outcome<TimerView>> CreateAsync(TimerInput input, Actor actor, CancellationToken ct)
    {
        if (await db.Timers.CountAsync(t => t.Owner == actor.Login, ct) >= Timer.MaxPerUser)
        {
            return Outcome<TimerView>.Invalid("timers", "too-many-timers", $"Keep at most {Timer.MaxPerUser} timers: save or delete one first.");
        }

        var day = input.WorkedOn ?? clock.Today;
        var professional = input.ProfessionalId ?? await entries.OwnProfessionalAsync(actor, ct);
        if (professional is not { } professionalId)
        {
            return new(default, [new("professionalId", "not-your-professional", "Only Users linked to a Professional keep timers.")], Forbidden: true);
        }

        if (!await entries.MayRecordForAsync(actor, professionalId, day, ct))
        {
            return new(default, [new("professionalId", "not-your-professional", "You can't record time for this Professional.")], Forbidden: true);
        }

        if (Check(input) is { } problem)
        {
            return Outcome<TimerView>.Invalid([problem]);
        }

        var now = clock.Now;
        var timer = Timer.Create(actor.Login, professionalId, input.Fields, day, 0, now);
        if (input.Start)
        {
            try
            {
                await PauseRunningAsync(actor.Login, now, ct);
            }
            catch (DbUpdateException)
            {
                db.ChangeTracker.Clear();
                return Stale();
            }

            timer.Start(now);
        }

        db.Timers.Add(timer);
        return await SaveAsync(timer, now, ct);
    }

    public async Task<Outcome<TimerView>> UpdateAsync(Guid id, int version, TimerInput input, Actor actor, CancellationToken ct)
    {
        if (await MineAsync(id, actor, ct) is not { } timer)
        {
            return Outcome<TimerView>.Missing();
        }

        if (timer.Version != version)
        {
            return Stale();
        }

        if (Check(input) is { } problem)
        {
            return Outcome<TimerView>.Invalid([problem]);
        }

        var now = clock.Now;
        timer.Change(input.Fields, now);
        return await SaveAsync(timer, now, ct);
    }

    public Task<Outcome<TimerView>> StartAsync(Guid id, Actor actor, CancellationToken ct) =>
        ActAsync(id, actor, async (timer, now) =>
        {
            await PauseRunningAsync(actor.Login, now, ct, except: timer.Id);
            timer.Start(now);
            return null;
        }, ct);

    public Task<Outcome<TimerView>> PauseAsync(Guid id, Actor actor, CancellationToken ct) =>
        ActAsync(id, actor, (timer, now) =>
        {
            timer.Pause(now);
            return Task.FromResult<FieldProblem?>(null);
        }, ct);

    public Task<Outcome<TimerView>> AdjustAsync(Guid id, long? seconds, Actor actor, CancellationToken ct) =>
        ActAsync(id, actor, (timer, now) =>
        {
            if (seconds is not (>= 0 and <= Timer.MaxSeconds))
            {
                return Task.FromResult<FieldProblem?>(new("seconds", "out-of-range", $"The time is 0 to {Timer.MaxSeconds / 3600} hours."));
            }

            timer.Adjust(seconds.Value, now);
            return Task.FromResult<FieldProblem?>(null);
        }, ct);

    /// <summary>
    /// Idle Time (glossary): removes the seconds since <paramref name="idleFrom"/> and pauses the Timer; with
    /// <paramref name="split"/>, they go to a new paused Timer with the same fields.
    /// </summary>
    public Task<Outcome<TimerView>> IdleAsync(Guid id, DateTimeOffset? idleFrom, bool split, Actor actor, CancellationToken ct) =>
        ActAsync(id, actor, async (timer, now) =>
        {
            if (!timer.Running || idleFrom is not { } from || from > now || from < timer.RunningSince)
            {
                return new FieldProblem("idleFrom", "idle-out-of-range", "Idle time must be within the timer's current run.");
            }

            if (split && await db.Timers.CountAsync(t => t.Owner == actor.Login, ct) >= Timer.MaxPerUser)
            {
                return new FieldProblem("timers", "too-many-timers", $"Keep at most {Timer.MaxPerUser} timers: save or delete one first.");
            }

            var idle = timer.TakeIdle(from, now);
            if (split && idle > 0)
            {
                db.Timers.Add(Timer.Create(actor.Login, timer.ProfessionalId,
                    new TimerFields(timer.MatterId, timer.ActivityTypeId, timer.Narrative, timer.Note, timer.Title), timer.WorkedOn, idle, now));
            }

            return null;
        }, ct);

    public async Task<Outcome<TimerView>> DeleteAsync(Guid id, int? version, Actor actor, CancellationToken ct)
    {
        if (await MineAsync(id, actor, ct) is not { } timer)
        {
            return Outcome<TimerView>.Missing();
        }

        if (version is null)
        {
            return Outcome<TimerView>.Invalid("version", "required", "Send the version you read.");
        }

        if (timer.Version != version)
        {
            return Stale();
        }

        var view = View(timer, clock.Now);
        db.Timers.Remove(timer);
        await db.SaveChangesAsync(ct);
        return Outcome<TimerView>.Ok(view);
    }

    /// <summary>
    /// Saves the Timer as a Time Entry: the Timer's fields, overridden by what the User completed in the form, and its time in
    /// whole minutes (rounded up to the Billing Increment by the entry's own rule). The Timer is paused first and deleted once
    /// the entry exists.
    /// </summary>
    public async Task<Outcome<TimeEntryView>> SaveAsEntryAsync(Guid id, int version, TimeEntryInput form, Actor actor, CancellationToken ct)
    {
        if (await MineAsync(id, actor, ct) is not { } timer)
        {
            return Outcome<TimeEntryView>.Missing();
        }

        if (timer.Version != version)
        {
            return new(default, [], Stale: true);
        }

        var now = clock.Now;
        var minutes = form.Minutes ?? timer.MinutesAt(now);
        var entry = await entries.CreateAsync(new TimeEntryInput(
            form.ProfessionalId ?? timer.ProfessionalId, form.MatterId ?? timer.MatterId, form.ActivityTypeId ?? timer.ActivityTypeId,
            form.WorkedOn ?? timer.WorkedOn, minutes, form.Narrative ?? timer.Narrative, form.Note ?? timer.Note, form.Billable,
            Ebilling: form.Ebilling), actor, ct);
        if (entry.Value is null)
        {
            return entry;
        }

        // The entry is saved: the Timer goes (still tracked from above, unchanged since).
        db.Timers.Remove(timer);
        await db.SaveChangesAsync(ct);

        return entry;
    }

    private async Task<Outcome<TimerView>> ActAsync(Guid id, Actor actor, Func<Timer, DateTimeOffset, Task<FieldProblem?>> act, CancellationToken ct)
    {
        if (await MineAsync(id, actor, ct) is not { } timer)
        {
            return Outcome<TimerView>.Missing();
        }

        var now = clock.Now;
        FieldProblem? problem;
        try
        {
            problem = await act(timer, now);
        }
        catch (DbUpdateException)
        {
            // Pausing the running Timer raced another tab's start or pause: reload and try again.
            db.ChangeTracker.Clear();
            return Stale();
        }

        if (problem is not null)
        {
            return Outcome<TimerView>.Invalid([problem]);
        }

        return await SaveAsync(timer, now, ct);
    }

    /// <summary>Pauses the owner's running Timer, if any (other than <paramref name="except"/>).</summary>
    private async Task PauseRunningAsync(string owner, DateTimeOffset now, CancellationToken ct, Guid? except = null)
    {
        var running = await db.Timers.FirstOrDefaultAsync(t => t.RunningOwner == owner && t.Id != except, ct);
        running?.Pause(now);
        if (running is not null)
        {
            // Paused first, in its own statement, so the unique running owner never sees two runs within one save.
            await db.SaveChangesAsync(ct);
        }
    }

    private async Task<Outcome<TimerView>> SaveAsync(Timer timer, DateTimeOffset now, CancellationToken ct)
    {
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Stale();
        }
        catch (DbUpdateException)
        {
            // Another tab started a Timer at the same instant: the unique running owner refused this one.
            db.ChangeTracker.Clear();
            return Stale();
        }

        return Outcome<TimerView>.Ok(View(timer, now));
    }

    private Task<Timer?> MineAsync(Guid id, Actor actor, CancellationToken ct) =>
        db.Timers.FirstOrDefaultAsync(t => t.Id == id && t.Owner == actor.Login, ct);

    private static Outcome<TimerView> Stale() => new(default, [], Stale: true);

    private static FieldProblem? Check(TimerInput input) => input switch
    {
        { Narrative.Length: > LegalDesk.Modules.TimeExpense.Domain.TimeEntry.NarrativeMaxLength } => new("narrative", "too-long", "The narrative is too long."),
        { Note.Length: > LegalDesk.Modules.TimeExpense.Domain.TimeEntry.NoteMaxLength } => new("note", "too-long", "The note is too long."),
        { Title.Length: > Timer.TitleMaxLength } => new("title", "too-long", "The label is too long."),
        _ => null,
    };

    private static TimerView View(Timer t, DateTimeOffset now) =>
        new(t.Id, t.Version, t.ProfessionalId, t.MatterId, t.ActivityTypeId, t.Narrative, t.Note, t.Title, t.WorkedOn, t.ElapsedAt(now), t.RunningSince, t.CreatedAt);
}

/// <summary>A Timer's fields as the User sends them; <paramref name="Start"/> starts it on create.</summary>
public sealed record TimerInput(
    Guid? ProfessionalId, Guid? MatterId, Guid? ActivityTypeId, string? Narrative, string? Note, string? Title, DateOnly? WorkedOn, bool Start = false)
{
    public TimerFields Fields => new(MatterId, ActivityTypeId, Narrative, Note, Title, WorkedOn);
}

/// <summary>A Timer: <paramref name="ElapsedSeconds"/> counted up to the answer's <c>now</c>; <paramref name="RunningSince"/> set while it runs.</summary>
public sealed record TimerView(
    Guid Id, int Version, Guid ProfessionalId, Guid? MatterId, Guid? ActivityTypeId, string? Narrative, string? Note, string? Title, DateOnly WorkedOn,
    long ElapsedSeconds, DateTimeOffset? RunningSince, DateTimeOffset CreatedAt);

/// <summary>The User's Timers, oldest first, and the server's clock they were counted at.</summary>
public sealed record TimerList(DateTimeOffset Now, IReadOnlyList<TimerView> Timers);
