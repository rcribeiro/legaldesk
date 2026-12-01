using LegalDesk.Platform.Tenancy.Contracts;

namespace LegalDesk.Modules.TimeExpense.Domain;

/// <summary>
/// A Timer (glossary; docs/specs/timesheet-productivity.md §3.1; LegalDesk 12 <c>SIS_CRONOMETRO</c>): a stopwatch a User runs for a
/// Professional they record for, with an optional Matter, Activity Type and Narrative, that becomes a Time Entry when saved.
/// It lives on the server: the elapsed time is <see cref="ElapsedSeconds"/> plus the current run since <see cref="RunningSince"/>,
/// both from the server's clock, so it keeps counting with no browser open. A User keeps several; at most one runs, which the
/// unique <see cref="RunningOwner"/> (the owner while running, null otherwise) enforces in the database on PostgreSQL and Oracle.
/// </summary>
public sealed class Timer : IVersioned
{
    /// <summary>Timers one User may keep.</summary>
    public const int MaxPerUser = 20;

    /// <summary>The most time a Timer counts: a day (a Time Entry holds at most 1,440 minutes).</summary>
    public const long MaxSeconds = 86_400;

    public const int TitleMaxLength = 100;


    private Timer()
    {
    }

    public Guid Id { get; private set; }

    /// <summary>
    /// The User's sign-in: only they see and drive it. Null for a migrated Timer whose Professional had no sign-in yet: that
    /// Professional's User claims it on their first list (never an empty string, which Oracle stores as NULL).
    /// </summary>
    public string? Owner { get; private set; }

    public Guid ProfessionalId { get; private set; }

    /// <summary>References Legal's <c>matter</c> (ADR-0031); optional while the Timer runs.</summary>
    public Guid? MatterId { get; private set; }

    public Guid? ActivityTypeId { get; private set; }

    public string? Narrative { get; private set; }

    public string? Note { get; private set; }

    public string? Title { get; private set; }

    /// <summary>The day the work is recorded on: the Timer's start day in the Tenant's time zone unless changed.</summary>
    public DateOnly WorkedOn { get; private set; }

    /// <summary>Seconds counted before the current run.</summary>
    public long ElapsedSeconds { get; private set; }

    /// <summary>When the current run started (server time); null when paused.</summary>
    public DateTimeOffset? RunningSince { get; private set; }

    /// <summary><see cref="Owner"/> while running, null when paused: unique, so one User has one running Timer.</summary>
    public string? RunningOwner { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public string? LegacySource { get; private set; }

    public string? LegacyId { get; private set; }

    public int Version { get; private set; }

    void IVersioned.IncrementVersion() => Version++;

    public bool Running => RunningSince is not null;

    public static Timer Create(string? owner, Guid professionalId, TimerFields fields, DateOnly workedOn, long elapsedSeconds, DateTimeOffset now)
    {
        var timer = new Timer { Id = Guid.CreateVersion7(now), Owner = owner, ProfessionalId = professionalId, WorkedOn = workedOn, CreatedAt = now };
        timer.Change(fields, now);
        timer.ElapsedSeconds = Math.Clamp(elapsedSeconds, 0, MaxSeconds);
        return timer;
    }

    /// <summary>The seconds counted at <paramref name="now"/>, the current run included, at most <see cref="MaxSeconds"/>.</summary>
    public long ElapsedAt(DateTimeOffset now) =>
        Math.Min(MaxSeconds, ElapsedSeconds + (RunningSince is { } since ? Math.Max(0, (long)(now - since).TotalSeconds) : 0));

    /// <summary>Whole minutes for an entry: a started minute counts (LegalDesk 12 rounds the elapsed time up, global.ld.js:791-803).</summary>
    public int MinutesAt(DateTimeOffset now) => (int)((ElapsedAt(now) + 59) / 60);

    public void Change(TimerFields fields, DateTimeOffset now)
    {
        MatterId = fields.MatterId;
        ActivityTypeId = fields.ActivityTypeId;
        Narrative = Blank(fields.Narrative);
        Note = Blank(fields.Note);
        Title = Blank(fields.Title);
        if (fields.WorkedOn is { } day)
        {
            WorkedOn = day;
        }

        UpdatedAt = now;
    }

    internal void Claim(string owner) => Owner = owner;

    public void Start(DateTimeOffset now)
    {
        if (Running || Owner is null)
        {
            return;
        }

        RunningSince = now;
        RunningOwner = Owner;
        UpdatedAt = now;
    }

    public void Pause(DateTimeOffset now)
    {
        if (!Running)
        {
            return;
        }

        ElapsedSeconds = ElapsedAt(now);
        RunningSince = null;
        RunningOwner = null;
        UpdatedAt = now;
    }

    /// <summary>
    /// Idle Time: removes the seconds counted since <paramref name="idleFrom"/> (within the current run) and pauses. Returns the
    /// seconds removed, which a split moves into a new Timer.
    /// </summary>
    public long TakeIdle(DateTimeOffset idleFrom, DateTimeOffset now)
    {
        var since = RunningSince ?? throw new InvalidOperationException("Only a running Timer has Idle Time.");
        var counted = ElapsedAt(now);
        var idle = Math.Max(0, (long)(now - (idleFrom < since ? since : idleFrom)).TotalSeconds);
        idle = Math.Min(idle, counted);
        ElapsedSeconds = counted - idle;
        RunningSince = null;
        RunningOwner = null;
        UpdatedAt = now;
        return idle;
    }

    /// <summary>Sets the time counted, keeping the Timer running from now when it runs.</summary>
    public void Adjust(long seconds, DateTimeOffset now)
    {
        ElapsedSeconds = Math.Clamp(seconds, 0, MaxSeconds);
        if (Running)
        {
            RunningSince = now;
        }

        UpdatedAt = now;
    }

    internal void SetLegacyKey(string source, string id)
    {
        LegacySource = source;
        LegacyId = id;
    }

    private static string? Blank(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();
}

/// <summary>What the User edits on a Timer; <paramref name="WorkedOn"/> null keeps the day.</summary>
public sealed record TimerFields(Guid? MatterId, Guid? ActivityTypeId, string? Narrative, string? Note, string? Title, DateOnly? WorkedOn = null);
