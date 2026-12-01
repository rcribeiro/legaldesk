using System.Globalization;
using LegalDesk.Modules.TimeExpense.Contracts;
using LegalDesk.Modules.TimeExpense.Dashboard;
using LegalDesk.Modules.TimeExpense.Domain;
using LegalDesk.Modules.TimeExpense.Infrastructure;
using LegalDesk.Platform.Calendar.Contracts;
using LegalDesk.Platform.Configuration.Contracts;
using LegalDesk.Platform.Jobs.Contracts;
using LegalDesk.Platform.Notifications.Contracts;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Modules.TimeExpense.Application;

/// <summary>
/// Missing Time Reminders and the Leader digest (docs/specs/timesheet-productivity.md §3.3), every 15 minutes per Tenant. A
/// Professional with a sign-in whose reminder time has passed today, on a Business Day of their Office calendar, is told how much
/// time their open days lack against the Hours Target (Professional Periods, Office holidays, partial days; <see cref="HoursTarget"/>),
/// in the app and by e-mail. A Leader of a Work Group with the time-entries purpose gets, daily or weekly as they choose, the
/// Missing Time of the Members they may see. At most one of each per User per day (<see cref="MissingTimeNotice"/>). This
/// replaces LegalDesk 12's TS Monitor, which locked Users out instead of reminding them (MonitorController.cs:65-257).
/// </summary>
internal sealed class MissingTimeReminders(
    TimeExpenseDbContext db, ITenantSettings settings, IBusinessDays businessDays, IOpenPeriods openPeriods, IUserPreferences preferences,
    INotifications notifications, WorkGroupDirectory directory, TimeExpenseClock clock) : IPeriodicJob
{
    public const string ReminderKind = "time-entries.missing-time";
    public const string DigestKind = "time-entries.team-missing-time";

    /// <summary>User Preferences (names are lower case, dots and dashes).</summary>
    public const string EnabledPreference = "time-entries.reminder";
    public const string TimePreference = "time-entries.reminder-time";
    public const string IncludeTodayPreference = "time-entries.reminder-today";
    public const string DigestPreference = "time-entries.team-digest";

    public static readonly TimeOnly DefaultTime = new(17, 30);
    private static readonly TimeOnly Earliest = new(6, 0);
    private static readonly TimeOnly Latest = new(23, 0);

    /// <summary>Professionals read at once for the day sums (IN lists within Oracle's limit).</summary>
    private const int Batch = 500;

    public string Name => "time-entries-missing-time";

    public TimeSpan Interval => TimeSpan.FromMinutes(15);

    public async Task RunAsync(CancellationToken cancellationToken)
    {
        var values = await settings.GetAsync(cancellationToken);
        if (!values.Boolean(TimeExpenseSettings.MissingTimeReminders))
        {
            return;
        }

        // Kept 90 days: a range delete on the key's first column.
        var keepFrom = clock.Today.AddDays(-90);
        await db.MissingTimeNotices.Where(n => n.Day < keepFrom).ExecuteDeleteAsync(cancellationToken);

        var tolerance = (int)Math.Clamp(values.Integer(TimeExpenseSettings.MissingTimeToleranceMinutes), 0, TimeExpenseSettings.MaxMissingTimeToleranceMinutes);
        var now = clock.Now;
        var today = clock.Today;
        var time = TimeOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, BusinessCalendar.DefaultTimeZone).DateTime);
        if (time < Earliest)
        {
            return; // nothing is due before the earliest reminder time
        }

        var professionals = await db.Professionals.AsNoTracking()
            .Where(p => p.Login != null && (p.LeftOn == null || p.LeftOn > today)).ToListAsync(cancellationToken);
        if (professionals.Count == 0)
        {
            return;
        }

        var logins = professionals.Select(p => p.Login!).ToList();
        var prefs = await preferences.GetManyAsync(logins, [EnabledPreference, TimePreference, IncludeTodayPreference, DigestPreference], cancellationToken);
        string? Pref(string login, string name) => prefs.TryGetValue((login, name), out var v) ? v : null;
        var sent = (await db.MissingTimeNotices.AsNoTracking().Where(n => n.Day == today).Select(n => new { n.Login, n.Kind }).ToListAsync(cancellationToken))
            .Select(n => (n.Login, n.Kind)).ToHashSet();
        var calendars = await businessDays.GetAllAsync(cancellationToken);
        bool Working(Professional p, DateOnly day) => calendars.For(p.PeriodFor(day).OfficeId) is var c && (c.IsBusinessDay(day) || c.PartialHoursOff(day) is not null);

        // Due now: today is a working day of theirs and their chosen time has passed.
        var due = professionals.Where(p => Working(p, today) && time >= ReminderTime(Pref(p.Login!, TimePreference))).ToList();
        var reminders = due.Where(p => Pref(p.Login!, EnabledPreference) != "false" && !sent.Contains((p.Login!, MissingTimeNotice.Reminder))).ToList();
        // Leaders: Professionals leading an active Work Group with the time-entries purpose, in one query (never every due User).
        var monday = today.AddDays(-(((int)today.DayOfWeek + 6) % 7));
        var leaderIds = (await db.WorkGroups.AsNoTracking().Where(g => g.Active && g.ForTimeEntries)
            .SelectMany(g => g.Memberships.Where(m => m.Role == WorkGroupRole.Leader).Select(m => m.ProfessionalId)).Distinct().ToListAsync(cancellationToken)).ToHashSet();
        // Weekly digests go on the first working day of the week (Monday, or the next one when Monday is a holiday).
        bool FirstWorkingDayOfWeek(Professional p)
        {
            for (var d = monday; d < today; d = d.AddDays(1))
            {
                if (Working(p, d))
                {
                    return false;
                }
            }

            return true;
        }

        var leaders = due.Where(p => leaderIds.Contains(p.Id) && !sent.Contains((p.Login!, MissingTimeNotice.Digest))
            && DigestFrequency(Pref(p.Login!, DigestPreference)) is var f && (f == "daily" || (f == "weekly" && FirstWorkingDayOfWeek(p)))).ToList();
        if (reminders.Count == 0 && leaders.Count == 0)
        {
            return;
        }

        // Each Professional's window: their open days up to yesterday (today too when they asked, after 17:00).
        var byId = professionals.ToDictionary(p => p.Id);
        var windows = new Dictionary<Guid, (DateOnly From, DateOnly To)>();
        async Task<(DateOnly From, DateOnly To)> WindowAsync(Professional p)
        {
            if (!windows.TryGetValue(p.Id, out var window))
            {
                var includeToday = Pref(p.Login ?? "", IncludeTodayPreference) == "true" && time >= new TimeOnly(17, 0);
                windows[p.Id] = window = (await openPeriods.FirstOpenDayAsync(p.Id, today, cancellationToken), includeToday ? today : today.AddDays(-1));
            }

            return window;
        }

        foreach (var p in reminders)
        {
            await WindowAsync(p);
        }

        // The Members each due Leader may see, with the days to look at: the open window daily, last week weekly.
        var teams = new Dictionary<Guid, List<(Professional Member, DateOnly From, DateOnly To)>>();
        foreach (var leader in leaders)
        {
            var authority = await directory.AuthorityAsync(leader.Login!, WorkGroupPurpose.TimeEntries, cancellationToken);
            var weekly = DigestFrequency(Pref(leader.Login!, DigestPreference)) == "weekly";
            var team = new List<(Professional, DateOnly, DateOnly)>();
            foreach (var memberId in authority.Periods.Keys)
            {
                // Members without a sign-in are in the digest too (they get no reminder of their own): read once, below.
                if (!byId.TryGetValue(memberId, out var member))
                {
                    member = await db.Professionals.AsNoTracking().FirstOrDefaultAsync(p => p.Id == memberId && (p.LeftOn == null || p.LeftOn > today), cancellationToken);
                    if (member is null)
                    {
                        continue;
                    }

                    byId[memberId] = member;
                }

                var (from, to) = weekly ? (monday.AddDays(-7), monday.AddDays(-1)) : await WindowAsync(member);
                team.Add((member, from, to));
            }

            teams[leader.Id] = team;
        }

        // The day sums of everyone involved, in batches, over the widest window.
        var involved = reminders.Select(p => p.Id).Concat(teams.Values.SelectMany(t => t.Select(m => m.Member.Id))).Distinct().ToList();
        var earliest = windows.Values.Select(w => w.From).Concat(teams.Values.SelectMany(t => t.Select(m => m.From))).DefaultIfEmpty(today).Min();
        var recorded = new Dictionary<(Guid, DateOnly), int>();
        foreach (var chunk in involved.Chunk(Batch))
        {
            var sums = await db.TimeEntries.AsNoTracking().Where(e => chunk.Contains(e.ProfessionalId) && e.WorkedOn >= earliest && e.WorkedOn <= today)
                .GroupBy(e => new { e.ProfessionalId, e.WorkedOn }).Select(g => new { g.Key.ProfessionalId, g.Key.WorkedOn, Minutes = g.Sum(e => e.WorkedMinutes) })
                .ToListAsync(cancellationToken);
            foreach (var row in sums)
            {
                recorded[(row.ProfessionalId, row.WorkedOn)] = row.Minutes;
            }
        }

        // The days of a Professional's range that lack more than the tolerance, and how much.
        List<(DateOnly Day, int Missing)> MissingDays(Professional p, DateOnly from, DateOnly to) =>
            from > to
                ? []
                : HoursTarget.ExpectedDays(p, from, to, calendars)
                    .Select(d => (d.Day, Missing: HoursTarget.WholeMinutes(HoursTarget.Missing(d.ExpectedMinutes, recorded.GetValueOrDefault((p.Id, d.Day))))))
                    .Where(d => d.Missing > tolerance).ToList();

        // Every User evaluated today gets a row, notified or not, so the next runs skip them (at most one evaluation a day).
        var notices = new List<Notice>();
        foreach (var p in reminders)
        {
            db.MissingTimeNotices.Add(new MissingTimeNotice(p.Login!, MissingTimeNotice.Reminder, today, now));
            var (from, to) = windows[p.Id];
            var missing = MissingDays(p, from, to);
            if (missing.Count == 0)
            {
                continue;
            }

            notices.Add(new Notice(p.Login!, ReminderKind, new Dictionary<string, string>
            {
                ["days"] = missing.Count.ToString(CultureInfo.InvariantCulture),
                ["missing"] = Clock(missing.Sum(d => d.Missing)),
                ["firstDay"] = missing[0].Day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            }, $"/time-entries?from={missing[0].Day:yyyy-MM-dd}&view=month"));
        }

        foreach (var leader in leaders)
        {
            db.MissingTimeNotices.Add(new MissingTimeNotice(leader.Login!, MissingTimeNotice.Digest, today, now));
            var authority = await directory.AuthorityAsync(leader.Login!, WorkGroupPurpose.TimeEntries, cancellationToken);
            var lines = new List<string>();
            var days = 0;
            var total = 0;
            foreach (var (member, from, to) in teams[leader.Id])
            {
                // Only the days the Leader may see this Member (both memberships cover the day).
                var missing = MissingDays(member, from, to).Where(d => authority.On(member.Id, d.Day)?.Rights.Contains(WorkGroupRight.See) == true).ToList();
                if (missing.Count == 0)
                {
                    continue;
                }

                days += missing.Count;
                total += missing.Sum(d => d.Missing);
                lines.Add($"{member.Initials}: {missing.Count} · {Clock(missing.Sum(d => d.Missing))}");
            }

            if (lines.Count == 0)
            {
                continue; // nothing to tell: no empty digest
            }

            notices.Add(new Notice(leader.Login!, DigestKind, new Dictionary<string, string>
            {
                ["members"] = lines.Count.ToString(CultureInfo.InvariantCulture),
                ["days"] = days.ToString(CultureInfo.InvariantCulture),
                ["missing"] = Clock(total),
                ["lines"] = string.Join('\n', lines),
            }, "/time-entries?professionalId=team&view=month"));
        }

        // Recorded first, in one save: the primary key refuses a second run's rows (another worker), and then nothing is sent.
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            db.ChangeTracker.Clear();
            return;
        }

        foreach (var notice in notices)
        {
            await notifications.NotifyAsync(notice, cancellationToken); // a failure is not retried the same day: a missed reminder beats two
        }
    }

    /// <summary>Minutes as h:mm (2:05), as the Timesheet writes them.</summary>
    private static string Clock(int minutes) => $"{minutes / 60}:{minutes % 60:00}";

    /// <summary>The User's reminder time, <c>HH:mm</c> between 06:00 and 23:00, default 17:30.</summary>
    public static TimeOnly ReminderTime(string? value) =>
        TimeOnly.TryParseExact(value, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var t) && t >= Earliest && t <= Latest ? t : DefaultTime;

    /// <summary>The Leader digest: <c>daily</c> (default), <c>weekly</c> (Mondays) or <c>off</c>.</summary>
    public static string DigestFrequency(string? value) => value is "weekly" or "off" ? value : "daily";
}
