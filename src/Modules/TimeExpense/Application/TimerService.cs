using LegalDesk.Modules.Legal.Contracts;
using LegalDesk.Modules.TimeExpense.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Timer = LegalDesk.Modules.TimeExpense.Domain.Timer;
using TimerFields = LegalDesk.Modules.TimeExpense.Domain.TimerFields;

namespace LegalDesk.Modules.TimeExpense.Application;

/// <summary>
/// Timers (docs/specs/timesheet-productivity.md §3.1): each User drives only their own. Every change that counts or starts
/// Timers runs in one transaction under the User's lock (a no-op UPDATE of the User's Professional row, as time entries lock
/// it), so the 20-per-User limit and "one running" hold across tabs; the unique running owner is the last guard. Time comes
/// from the server's clock; every answer carries <c>now</c> so the browser ticks from it. Saving a Timer deletes it (checked by
/// its version) and creates its Time Entry through <see cref="TimeEntryService"/> in one transaction (LegalDesk 12 RN-193):
/// both happen or neither, and a second save of the same Timer gets 409.
/// </summary>
internal sealed class TimerService(TimeExpenseDbContext db, TimeEntryService entries, IMatterDirectory matters, TimeExpenseClock clock)
{
    public async Task<TimerList> ListAsync(Actor actor, CancellationToken ct)
    {
        // Migrated Timers wait unclaimed (no owner) until their Professional has a sign-in (§6): claimed here, within the limit.
        if (await entries.OwnProfessionalAsync(actor, ct) is { } own
            && await db.Timers.AnyAsync(t => t.Owner == null && t.ProfessionalId == own, ct))
        {
            await using var transaction = await db.Database.BeginTransactionAsync(ct);
            await LockAsync(own, ct);
            var room = Timer.MaxPerUser - await db.Timers.CountAsync(t => t.Owner == actor.Login, ct);
            if (room > 0)
            {
                var claim = await db.Timers.Where(t => t.Owner == null && t.ProfessionalId == own).OrderBy(t => t.CreatedAt).Take(room).ToListAsync(ct);
                claim.ForEach(t => t.Claim(actor.Login));
                await db.SaveChangesAsync(ct);
            }

            await transaction.CommitAsync(ct);
            db.ChangeTracker.Clear();
        }

        var timers = await db.Timers.AsNoTracking().Where(t => t.Owner == actor.Login).OrderBy(t => t.CreatedAt).ToListAsync(ct);
        var now = clock.Now;
        return new TimerList(now, timers.Select(t => View(t, now)).ToList());
    }

    public async Task<Outcome<TimerView>> CreateAsync(TimerInput input, Actor actor, CancellationToken ct)
    {
        var day = input.WorkedOn ?? clock.Today;
        var own = await entries.OwnProfessionalAsync(actor, ct);
        if ((input.ProfessionalId ?? own) is not { } professionalId)
        {
            return new(default, [new("professionalId", "not-your-professional", "Only Users linked to a Professional keep timers.")], Forbidden: true);
        }

        if (!await entries.MayRecordForAsync(actor, professionalId, day, ct))
        {
            return new(default, [new("professionalId", "not-your-professional", "You can't record time for this Professional.")], Forbidden: true);
        }

        if (await CheckAsync(input, ct) is { } problem)
        {
            return Outcome<TimerView>.Invalid([problem]);
        }

        var now = clock.Now;
        return await InTransactionAsync(own ?? professionalId, async () =>
        {
            if (await db.Timers.CountAsync(t => t.Owner == actor.Login, ct) >= Timer.MaxPerUser)
            {
                return (null, TooMany());
            }

            var timer = Timer.Create(actor.Login, professionalId, input.Fields, day, 0, now);
            if (input.Start)
            {
                await PauseRunningAsync(actor.Login, now, ct);
                timer.Start(now);
            }

            db.Timers.Add(timer);
            return (timer, null);
        }, now, ct);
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

        if (await CheckAsync(input, ct) is { } problem)
        {
            return Outcome<TimerView>.Invalid([problem]);
        }

        var now = clock.Now;
        timer.Change(input.Fields, now);
        return await SaveAsync(timer, now, ct);
    }

    public Task<Outcome<TimerView>> StartAsync(Guid id, Actor actor, CancellationToken ct) =>
        ActAsync(id, actor, lockFirst: true, async (timer, now) =>
        {
            await PauseRunningAsync(actor.Login, now, ct, except: timer.Id);
            timer.Start(now);
            return null;
        }, ct);

    public Task<Outcome<TimerView>> PauseAsync(Guid id, Actor actor, CancellationToken ct) =>
        ActAsync(id, actor, lockFirst: false, (timer, now) =>
        {
            timer.Pause(now);
            return Task.FromResult<FieldProblem?>(null);
        }, ct);

    public Task<Outcome<TimerView>> AdjustAsync(Guid id, long? seconds, Actor actor, CancellationToken ct) =>
        ActAsync(id, actor, lockFirst: false, (timer, now) =>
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
    /// <paramref name="split"/>, they go to a new paused Timer with the same fields (within the limit, under the User's lock).
    /// </summary>
    public Task<Outcome<TimerView>> IdleAsync(Guid id, DateTimeOffset? idleFrom, bool split, Actor actor, CancellationToken ct) =>
        ActAsync(id, actor, lockFirst: split, async (timer, now) =>
        {
            if (!timer.Running || idleFrom is not { } from || from > now || from < timer.RunningSince)
            {
                return new FieldProblem("idleFrom", "idle-out-of-range", "Idle time must be within the timer's current run.");
            }

            if (split && await db.Timers.CountAsync(t => t.Owner == actor.Login, ct) >= Timer.MaxPerUser)
            {
                return TooMany();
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
        if (version is null)
        {
            return Outcome<TimerView>.Invalid("version", "required", "Send the version you read.");
        }

        if (await MineAsync(id, actor, ct) is not { } timer)
        {
            return Outcome<TimerView>.Missing();
        }

        var view = View(timer, clock.Now);
        // Deleted only at the version read: a concurrent change or delete answers 409.
        var deleted = await db.Timers.Where(t => t.Id == id && t.Owner == actor.Login && t.Version == version).ExecuteDeleteAsync(ct);
        return deleted == 1 ? Outcome<TimerView>.Ok(view) : Stale();
    }

    /// <summary>
    /// Saves the Timer as a Time Entry: the Timer's fields, overridden by what the User completed in the form, and its time in
    /// whole minutes (rounded up to the Billing Increment by the entry's own rule). In one transaction, the Timer is deleted at
    /// the version read (409 if it changed or was saved meanwhile) and the entry created; a refused entry rolls the delete back.
    /// </summary>
    public async Task<Outcome<TimeEntryView>> SaveAsEntryAsync(Guid id, int version, TimeEntryInput form, Actor actor, CancellationToken ct)
    {
        if (await MineAsync(id, actor, ct) is not { } timer)
        {
            return Outcome<TimeEntryView>.Missing();
        }

        var now = clock.Now;
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        if (await db.Timers.Where(t => t.Id == id && t.Owner == actor.Login && t.Version == version).ExecuteDeleteAsync(ct) != 1)
        {
            return new(default, [], Stale: true);
        }

        db.ChangeTracker.Clear(); // the Timer row is gone; nothing of it is saved again
        var entry = await entries.CreateAsync(new TimeEntryInput(
            form.ProfessionalId ?? timer.ProfessionalId, form.MatterId ?? timer.MatterId, form.ActivityTypeId ?? timer.ActivityTypeId,
            form.WorkedOn ?? timer.WorkedOn, form.Minutes ?? timer.MinutesAt(now), form.Narrative ?? timer.Narrative, form.Note ?? timer.Note, form.Billable,
            Ebilling: form.Ebilling), actor, ct);
        if (entry.Value is null)
        {
            await transaction.RollbackAsync(ct); // the Timer stays
            return entry;
        }

        await transaction.CommitAsync(ct);
        return entry;
    }

    /// <summary>Loads the User's Timer and applies <paramref name="act"/>, in a transaction under the User's lock when it starts or adds Timers.</summary>
    private async Task<Outcome<TimerView>> ActAsync(Guid id, Actor actor, bool lockFirst, Func<Timer, DateTimeOffset, Task<FieldProblem?>> act, CancellationToken ct)
    {
        var now = clock.Now;
        if (!lockFirst)
        {
            if (await MineAsync(id, actor, ct) is not { } timer)
            {
                return Outcome<TimerView>.Missing();
            }

            return await act(timer, now) is { } problem ? Outcome<TimerView>.Invalid([problem]) : await SaveAsync(timer, now, ct);
        }

        if (await db.Timers.AsNoTracking().Where(t => t.Id == id && t.Owner == actor.Login).Select(t => (Guid?)t.ProfessionalId).FirstOrDefaultAsync(ct) is not { } professionalId)
        {
            return Outcome<TimerView>.Missing();
        }

        var own = await entries.OwnProfessionalAsync(actor, ct);
        return await InTransactionAsync(own ?? professionalId, async () =>
        {
            var timer = (await MineAsync(id, actor, ct))!;
            return await act(timer, now) is { } problem ? (null, problem) : (timer, null);
        }, now, ct);
    }

    /// <summary>
    /// Runs <paramref name="work"/> in one transaction holding the User's lock; saves and commits when it returns a Timer,
    /// rolls back on a problem. A database refusal (another tab's start won the unique running owner) answers 409.
    /// </summary>
    private async Task<Outcome<TimerView>> InTransactionAsync(Guid lockId, Func<Task<(Timer? Timer, FieldProblem? Problem)>> work, DateTimeOffset now, CancellationToken ct)
    {
        try
        {
            await using var transaction = await db.Database.BeginTransactionAsync(ct);
            await LockAsync(lockId, ct);
            var (timer, problem) = await work();
            if (problem is not null || timer is null)
            {
                await transaction.RollbackAsync(ct);
                db.ChangeTracker.Clear();
                return Outcome<TimerView>.Invalid([problem!]);
            }

            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
            return Outcome<TimerView>.Ok(View(timer, now));
        }
        catch (DbUpdateException)
        {
            db.ChangeTracker.Clear();
            return Stale();
        }
    }

    /// <summary>The User's lock: a no-op UPDATE of their Professional's row, the same on PostgreSQL and Oracle.</summary>
    private Task LockAsync(Guid professionalId, CancellationToken ct) =>
        db.Database.ExecuteSqlAsync($"UPDATE professional SET open_data_issues = open_data_issues WHERE id = {professionalId}", ct);

    /// <summary>Pauses the owner's running Timer, if any (other than <paramref name="except"/>), saved first so the unique running owner frees.</summary>
    private async Task PauseRunningAsync(string owner, DateTimeOffset now, CancellationToken ct, Guid? except = null)
    {
        var running = await db.Timers.FirstOrDefaultAsync(t => t.RunningOwner == owner && t.Id != except, ct);
        if (running is not null)
        {
            running.Pause(now);
            await db.SaveChangesAsync(ct);
        }
    }

    private async Task<Outcome<TimerView>> SaveAsync(Timer timer, DateTimeOffset now, CancellationToken ct)
    {
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            db.ChangeTracker.Clear();
            return Stale();
        }

        return Outcome<TimerView>.Ok(View(timer, now));
    }

    private Task<Timer?> MineAsync(Guid id, Actor actor, CancellationToken ct) =>
        db.Timers.FirstOrDefaultAsync(t => t.Id == id && t.Owner == actor.Login, ct);

    private static Outcome<TimerView> Stale() => new(default, [], Stale: true);

    private static FieldProblem TooMany() => new("timers", "too-many-timers", $"Keep at most {Timer.MaxPerUser} timers: save or delete one first.");

    /// <summary>Lengths, and a Matter and Activity Type that exist (422, never a foreign key's 409).</summary>
    private async Task<FieldProblem?> CheckAsync(TimerInput input, CancellationToken ct)
    {
        if (input.Narrative?.Length > Domain.TimeEntry.NarrativeMaxLength)
        {
            return new("narrative", "too-long", "The narrative is too long.");
        }

        if (input.Note?.Length > Domain.TimeEntry.NoteMaxLength)
        {
            return new("note", "too-long", "The note is too long.");
        }

        if (input.Title?.Length > Timer.TitleMaxLength)
        {
            return new("title", "too-long", "The label is too long.");
        }

        if (input.MatterId is { } matterId && !(await matters.GetAsync([matterId], ct)).ContainsKey(matterId))
        {
            return new("matterId", "matter-not-found", "This Matter doesn't exist.");
        }

        if (input.ActivityTypeId is { } typeId && !await db.ActivityTypes.AnyAsync(a => a.Id == typeId, ct))
        {
            return new("activityTypeId", "activity-type-not-found", "This Activity Type doesn't exist.");
        }

        return null;
    }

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
