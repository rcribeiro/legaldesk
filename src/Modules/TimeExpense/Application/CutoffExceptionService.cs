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
/// Cut-off Unlocks and Reclassification Windows (ADR-0042 §4; docs/specs/timesheet-policies.md, "Ways through a closed
/// period"). Users with <c>time-entries.unlock-periods</c> unlock anyone's days; Users with
/// <c>time-entries.manage-reclassification</c> open windows. Without the Permission, a Leader unlocks the days of the Members
/// of their Work Groups with the time-entries purpose, never of fellow Leaders (ADR-0042 §4, ADR-0043 §5). Nothing is deleted:
/// ending one early keeps who ended it and when.
/// </summary>
internal sealed class CutoffExceptionService(
    TimeExpenseDbContext db, IClientDirectory clients, IMatterDirectory matters, TimeExpenseClock clock, IBusinessDays businessDays, ITenantSettings settings,
    IUserDirectory userDirectory, WorkGroupDirectory directory)
{
    /// <summary>
    /// The actor's Work Group authority when they unlock as a Leader: null with <c>time-entries.unlock-periods</c> (anyone);
    /// none without <c>time-entries.unlock-team-periods</c> (leading a group is scope, not authority, ADR-0036 §11); else the
    /// periods in which they lead each Professional (ADR-0042 §4 amendment).
    /// </summary>
    private async Task<TeamAuthority?> LeaderAuthorityAsync(Actor actor, CancellationToken ct) =>
        actor.Can(Permissions.TimeEntriesUnlockPeriods)
            ? null
            : !actor.Can(Permissions.TimeEntriesUnlockTeamPeriods)
                ? TeamAuthority.None
                : await directory.AuthorityAsync(actor.Login, WorkGroupPurpose.TimeEntries, ct);

    /// <summary>
    /// A Leader may reopen, or end, a Professional's days from <paramref name="first"/> to <paramref name="last"/> only when they
    /// lead them as a Member with the right to change their time on every one of those days, and the Professional led no group
    /// the actor was in on any of them (no mutual unlocking).
    /// </summary>
    private async Task<bool> LeaderMayUnlockAsync(Actor actor, TeamAuthority team, Guid professionalId, DateOnly first, DateOnly last, CancellationToken ct) =>
        team.LeadsMemberThroughout(professionalId, first, last, WorkGroupRight.Change) && !await LeadsActorAsync(actor, professionalId, first, last, ct);

    /// <summary>
    /// True when <paramref name="professionalId"/> led the actor, on a day of the range, in an active time-entries group: the
    /// actor was a Member there, or a Leader in a group where Leaders see each other (no mutual unlocking).
    /// </summary>
    private async Task<bool> LeadsActorAsync(Actor actor, Guid professionalId, DateOnly first, DateOnly last, CancellationToken ct)
    {
        if (await OwnProfessionalIdAsync(actor, ct) is not { } own)
        {
            return false;
        }

        var groups = await db.WorkGroups.AsNoTracking().Where(g => g.Active && g.ForTimeEntries
            && g.Memberships.Any(l => l.ProfessionalId == professionalId && l.Role == WorkGroupRole.Leader)
            && g.Memberships.Any(m => m.ProfessionalId == own)).ToListAsync(ct);
        foreach (var group in groups)
        {
            foreach (var leading in group.Memberships.Where(l => l.ProfessionalId == professionalId && l.Role == WorkGroupRole.Leader))
            {
                // Only memberships the other Leader has rights over: the actor as a Member, or as a Leader when Leaders see
                // each other (a Leader who is also a Member is led only through the Member membership).
                foreach (var mine in group.Memberships.Where(m => m.ProfessionalId == own && (m.Role == WorkGroupRole.Member || group.LeadersSeeLeaders)))
                {
                    var from = new[] { leading.JoinedOn, mine.JoinedOn, first }.Max();
                    var to = new[] { leading.LeftOn ?? DateOnly.MaxValue, mine.LeftOn ?? DateOnly.MaxValue, last.AddDays(1) }.Min();
                    if (from < to)
                    {
                        return true;
                    }
                }
            }
        }

        return false;
    }

    public async Task<IReadOnlyList<CutoffUnlockView>> UnlocksAsync(bool? active, Guid? professionalId, Actor actor, CancellationToken ct)
    {
        var now = clock.Now;
        var query = db.CutoffUnlocks.AsNoTracking();
        var team = await LeaderAuthorityAsync(actor, ct);
        // With unlock-own-periods, also one's own unlocks (owner, 2026-12-01).
        var own = team is not null && actor.Can(Permissions.TimeEntriesUnlockOwnPeriods) ? await OwnProfessionalIdAsync(actor, ct) : null;
        if (team is not null)
        {
            query = query.WhereIn(u => u.ProfessionalId, [.. team.Periods.Keys, .. own is { } o ? new[] { o } : []]);
        }

        if (professionalId is { } p)
        {
            query = query.Where(u => u.ProfessionalId == p);
        }

        query = active switch
        {
            true => query.Where(u => u.EndedAt == null && u.Until > now),
            false => query.Where(u => u.EndedAt != null || u.Until <= now),
            _ => query,
        };
        var unlocks = await query.OrderByDescending(u => u.CreatedAt).Take(500).ToListAsync(ct);
        if (team is not null)
        {
            // A Leader sees the unlocks of days they led the Member on with the right to change them, every day of each.
            unlocks = unlocks.Where(u => u.ProfessionalId == own || team.LeadsMemberThroughout(u.ProfessionalId, u.From, u.To, WorkGroupRight.Change)).ToList();
        }

        var who = await ProfessionalsAsync(unlocks.Select(u => u.ProfessionalId), ct);
        var calendar = await businessDays.GetAsync(ct);
        return unlocks.Select(u => CutoffUnlockView.Of(u, who.GetValueOrDefault(u.ProfessionalId), now, calendar)).ToList();
    }

    public async Task<Outcome<CutoffUnlockView>> UnlockAsync(CutoffUnlockInput input, Actor actor, CancellationToken ct)
    {
        var now = clock.Now;
        var calendar = await businessDays.GetAsync(ct);
        var problems = new List<FieldProblem>();
        var professional = input.ProfessionalId is { } pid ? (await ProfessionalsAsync([pid], ct)).GetValueOrDefault(pid) : null;
        if (input.ProfessionalId is null)
        {
            problems.Add(new("professionalId", "required", "Choose the Professional whose days are reopened."));
        }
        else if (professional is null)
        {
            problems.Add(new("professionalId", "professional-not-found", "This Professional doesn't exist."));
        }
        else if (await OwnProfessionalIdAsync(actor, ct) == professional.Id)
        {
            // One's own days: only time-entries.unlock-own-periods, whatever the other unlock Permissions or Work Groups
            // (owner, 2026-12-01; ADR-0042 amendment; the Administrator has it).
            if (!actor.Can(Permissions.TimeEntriesUnlockOwnPeriods))
            {
                return new(default, [new("professionalId", "unlock-own-days", "You can't unlock your own days. Ask a reviewer.")], Forbidden: true);
            }
        }
        else if (!actor.Can(Permissions.TimeEntriesUnlockPeriods) && !actor.Can(Permissions.TimeEntriesUnlockTeamPeriods))
        {
            return new(default, [new("professionalId", "unlock-not-permitted", "Your profile doesn't allow unlocking periods. Ask a Tenant Admin for a profile that does.")], Forbidden: true);
        }
        else if (await LeaderAuthorityAsync(actor, ct) is { } team
            && !await LeaderMayUnlockAsync(actor, team, professional.Id, input.From ?? clock.Today, input.To ?? input.From ?? clock.Today, ct))
        {
            return new(default, [new("professionalId", "not-your-team", "You can unlock only the days of the members of your Work Groups whose time you may change.")], Forbidden: true);
        }

        // The Professional's days are closed on the calendar of their Office in each month of the range (ADR-0054 §5).
        await CheckRangeAsync(input.From, input.To, CutoffUnlock.MaxDays, await CalendarsOfAsync(input.ProfessionalId, input.From, input.To, ct), now, problems, ct);
        var until = ParseUntil(input.Until, calendar);
        if (input.Until is null)
        {
            problems.Add(new("until", "required", "Enter until when the days stay open."));
        }
        else if (until is null || until <= now || until > now + CutoffUnlock.MaxDuration)
        {
            problems.Add(new("until", "invalid-until", "The deadline must be in the future and at most 30 days ahead."));
        }

        CheckReason(input.Reason, CutoffUnlock.ReasonMaxLength, problems);
        if (problems.Count > 0)
        {
            return Outcome<CutoffUnlockView>.Invalid(problems);
        }

        var unlock = CutoffUnlock.Create(professional!.Id, input.From!.Value, input.To!.Value, until!.Value, input.Reason!, actor.Login, now);
        db.CutoffUnlocks.Add(unlock);
        await db.SaveChangesAsync(ct);
        return Outcome<CutoffUnlockView>.Ok(CutoffUnlockView.Of(unlock, professional, now, calendar));
    }

    public async Task<Outcome<CutoffUnlockView>> EndUnlockAsync(Guid id, int? version, Actor actor, CancellationToken ct)
    {
        var unlock = await db.CutoffUnlocks.FirstOrDefaultAsync(u => u.Id == id, ct);
        var ownUnlock = unlock is not null && actor.Can(Permissions.TimeEntriesUnlockOwnPeriods) && await OwnProfessionalIdAsync(actor, ct) == unlock.ProfessionalId;
        if (unlock is null || (!ownUnlock && await LeaderAuthorityAsync(actor, ct) is { } team && !await LeaderMayUnlockAsync(actor, team, unlock.ProfessionalId, unlock.From, unlock.To, ct)))
        {
            return Outcome<CutoffUnlockView>.Missing();
        }

        if (version is null)
        {
            return Outcome<CutoffUnlockView>.Invalid("version", "required", "Send the version read, so a changed unlock isn't ended unseen.");
        }

        if (version != unlock.Version)
        {
            return Outcome<CutoffUnlockView>.Conflict();
        }

        var now = clock.Now;
        if (!unlock.ActiveAt(now))
        {
            return Outcome<CutoffUnlockView>.Invalid("id", "already-ended", "This unlock has already ended.");
        }

        unlock.End(actor.Login, now);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Outcome<CutoffUnlockView>.Conflict();
        }

        return Outcome<CutoffUnlockView>.Ok(CutoffUnlockView.Of(unlock, (await ProfessionalsAsync([unlock.ProfessionalId], ct)).GetValueOrDefault(unlock.ProfessionalId), now, await businessDays.GetAsync(ct)));
    }

    public async Task<IReadOnlyList<ReclassificationWindowView>> WindowsAsync(bool? active, CancellationToken ct)
    {
        var now = clock.Now;
        var query = active switch
        {
            true => db.ReclassificationWindows.AsNoTracking().Where(w => w.EndedAt == null && w.Until > now),
            false => db.ReclassificationWindows.AsNoTracking().Where(w => w.EndedAt != null || w.Until <= now),
            _ => db.ReclassificationWindows.AsNoTracking(),
        };
        var windows = await query.OrderByDescending(w => w.CreatedAt).Take(500).ToListAsync(ct);
        return await ViewsAsync(windows, now, ct);
    }

    public async Task<Outcome<ReclassificationWindowView>> OpenWindowAsync(ReclassificationWindowInput input, Actor actor, CancellationToken ct)
    {
        var now = clock.Now;
        var calendar = await businessDays.GetAsync(ct);
        var problems = new List<FieldProblem>();
        var users = (input.Users ?? []).Select(u => u.Trim().ToLowerInvariant()).Where(u => u.Length > 0).Distinct().ToList();
        if (users.Count > ReclassificationWindow.MaxUsers)
        {
            problems.Add(new("users", "too-many-users", $"Name at most {ReclassificationWindow.MaxUsers} users, or leave the list empty for anyone."));
        }
        else if (users.Count > 0)
        {
            // Each must be a known User: a typo would silently let nobody use the window.
            var known = await userDirectory.KnownAsync(users, ct);
            foreach (var unknown in users.Where(u => !known.Contains(u)))
            {
                problems.Add(new("users", "unknown-user", $"There is no User '{unknown}'.", new Dictionary<string, string> { ["login"] = unknown }));
            }
        }

        if (input.ClientId is { } clientId && !(await clients.GetAsync([clientId], ct)).ContainsKey(clientId))
        {
            problems.Add(new("clientId", "client-not-found", "This Client doesn't exist."));
        }

        if (input.MatterId is { } matterId)
        {
            var matter = (await matters.GetAsync([matterId], ct)).GetValueOrDefault(matterId);
            if (matter is null)
            {
                problems.Add(new("matterId", "matter-not-found", "This Matter doesn't exist."));
            }
            else if (input.ClientId is { } c && matter.ClientId != c)
            {
                problems.Add(new("matterId", "matter-not-of-client", "The Matter must be one of the Client's."));
            }
        }

        if (input.ProfessionalId is { } pid && (await ProfessionalsAsync([pid], ct)).Count == 0)
        {
            problems.Add(new("professionalId", "professional-not-found", "This Professional doesn't exist."));
        }

        // One Professional's calendar, or, for a window over everyone, days closed on any Office's calendar (ADR-0054 §5).
        await CheckRangeAsync(input.From, input.To, MaxWindowDays, await CalendarsOfAsync(input.ProfessionalId, input.From, input.To, ct), now, problems, ct);
        var until = ParseUntil(input.Until, calendar);
        if (input.Until is null)
        {
            problems.Add(new("until", "required", "Enter until when the window stays open."));
        }
        else if (until is null || until <= now)
        {
            problems.Add(new("until", "invalid-until", "The deadline must be in the future."));
        }

        CheckReason(input.Reason, ReclassificationWindow.ReasonMaxLength, problems);
        if (problems.Count > 0)
        {
            return Outcome<ReclassificationWindowView>.Invalid(problems);
        }

        var window = ReclassificationWindow.Create(
            new(users, input.ClientId, input.MatterId, input.ProfessionalId, input.From!.Value, input.To!.Value, until!.Value, input.Reason!), actor.Login, now);
        db.ReclassificationWindows.Add(window);
        await db.SaveChangesAsync(ct);
        return Outcome<ReclassificationWindowView>.Ok((await ViewsAsync([window], now, ct))[0]);
    }

    public async Task<Outcome<ReclassificationWindowView>> EndWindowAsync(Guid id, int? version, Actor actor, CancellationToken ct)
    {
        var window = await db.ReclassificationWindows.FirstOrDefaultAsync(w => w.Id == id, ct);
        if (window is null)
        {
            return Outcome<ReclassificationWindowView>.Missing();
        }

        if (version is null)
        {
            return Outcome<ReclassificationWindowView>.Invalid("version", "required", "Send the version read, so a changed window isn't ended unseen.");
        }

        if (version != window.Version)
        {
            return Outcome<ReclassificationWindowView>.Conflict();
        }

        var now = clock.Now;
        if (!window.ActiveAt(now))
        {
            return Outcome<ReclassificationWindowView>.Invalid("id", "already-ended", "This window has already ended.");
        }

        window.End(actor.Login, now);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Outcome<ReclassificationWindowView>.Conflict();
        }

        return Outcome<ReclassificationWindowView>.Ok((await ViewsAsync([window], now, ct))[0]);
    }

    /// <summary>A window covers at most a year of entries.</summary>
    private const int MaxWindowDays = 366;

    /// <summary>
    /// The deadline as typed: an instant with its offset, or a local date and time (<c>2026-12-10T18:00</c>) in the firm's time
    /// zone, whatever the browser's; null when it isn't one.
    /// </summary>
    internal static DateTimeOffset? ParseUntil(string? text, BusinessCalendar calendar)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        var t = text.Trim();
        var hasOffset = t.EndsWith('Z') || (t.Length > 19 && (t[^6] is '+' or '-') && t[^3] == ':');
        if (hasOffset)
        {
            return DateTimeOffset.TryParse(t, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var instant) ? instant : null;
        }

        return DateTime.TryParse(t, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var local)
            ? calendar.At(DateOnly.FromDateTime(local), TimeOnly.FromDateTime(local))
            : null;
    }

    /// <summary>
    /// The days must be closed now (an unlock or window for open days does nothing) and span at most <paramref name="maxDays"/>.
    /// </summary>
    private async Task CheckRangeAsync(
        DateOnly? from, DateOnly? to, int maxDays, (IReadOnlyList<BusinessCalendar> List, bool Every) calendars, DateTimeOffset now, List<FieldProblem> problems,
        CancellationToken ct)
    {
        CheckRange(from, to, problems);
        if (from is not { } f || to is not { } t || t < f)
        {
            return;
        }

        if (t.DayNumber - f.DayNumber + 1 > maxDays)
        {
            problems.Add(new("to", "range-too-long", $"Choose at most {maxDays} days.", new Dictionary<string, string> { ["days"] = maxDays.ToString(System.Globalization.CultureInfo.InvariantCulture) }));
            return;
        }

        var rules = await CutoffPolicy.ReadAsync(settings, ct);
        // One Professional: closed on every calendar of the range's months (the earliest close); everyone: on any calendar.
        var closes = calendars.List.Select(c => CutoffRules.ClosedThrough(rules, now, c)).ToList();
        var closedThrough = calendars.Every ? (closes.Any(c => c is null) ? null : closes.Min()) : closes.Max();
        if (closedThrough is null || t > closedThrough)
        {
            problems.Add(closedThrough is { } c
                ? new("to", "range-not-closed", $"Only closed days can be chosen: up to {c:yyyy-MM-dd}.", new Dictionary<string, string> { ["date"] = c.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture) })
                : new("to", "nothing-closed", "No day is closed: the timesheet cut-off is off or hasn't closed anything yet."));
        }
    }

    /// <summary>
    /// The calendars <paramref name="professionalId"/>'s days from <paramref name="from"/> to <paramref name="to"/> are counted
    /// on (the Office of each month's Professional Period), all of which must have closed them; without a Professional, every
    /// calendar of the Tenant, any of which may have.
    /// </summary>
    private async Task<(IReadOnlyList<BusinessCalendar> List, bool Every)> CalendarsOfAsync(Guid? professionalId, DateOnly? from, DateOnly? to, CancellationToken ct)
    {
        var calendars = await businessDays.GetAllAsync(ct);
        if (professionalId is { } id && from is { } f && to is { } t && t >= f
            && await db.Professionals.AsNoTracking().FirstOrDefaultAsync(p => p.Id == id, ct) is { } professional)
        {
            var offices = new HashSet<Guid?>();
            for (var month = new DateOnly(f.Year, f.Month, 1); month <= t; month = month.AddMonths(1))
            {
                offices.Add(professional.PeriodFor(month).OfficeId);
            }

            return (offices.Select(calendars.For).ToList(), true);
        }

        return ([calendars.Tenant, .. calendars.Offices.Select(o => calendars.For(o))], false);
    }

    private async Task<Guid?> OwnProfessionalIdAsync(Actor actor, CancellationToken ct)
    {
        var login = Professional.NormalizeLogin(actor.Login);
        return login is null ? null : await db.Professionals.AsNoTracking().Where(p => p.Login == login).Select(p => (Guid?)p.Id).FirstOrDefaultAsync(ct);
    }

    private static void CheckRange(DateOnly? from, DateOnly? to, List<FieldProblem> problems)
    {
        if (from is null)
        {
            problems.Add(new("from", "required", "Enter the first day."));
        }

        if (to is null)
        {
            problems.Add(new("to", "required", "Enter the last day."));
        }
        else if (from is { } f && to < f)
        {
            problems.Add(new("to", "before-from", "The last day can't be before the first."));
        }
    }

    private static void CheckReason(string? reason, int max, List<FieldProblem> problems)
    {
        var text = reason?.Trim() ?? "";
        if (text.Length == 0)
        {
            problems.Add(new("reason", "reason-required", "Enter the reason."));
        }
        else if (text.Length > max)
        {
            problems.Add(new("reason", "too-long", $"At most {max} characters."));
        }
    }

    private async Task<Dictionary<Guid, ProfessionalRef>> ProfessionalsAsync(IEnumerable<Guid> ids, CancellationToken ct)
    {
        var list = ids.Distinct().ToList();
        return await db.Professionals.AsNoTracking().Where(p => list.Contains(p.Id))
            .Select(p => new ProfessionalRef(p.Id, p.Initials, p.DisplayName ?? p.Initials)).ToDictionaryAsync(p => p.Id, ct);
    }

    private async Task<IReadOnlyList<ReclassificationWindowView>> ViewsAsync(IReadOnlyList<ReclassificationWindow> windows, DateTimeOffset now, CancellationToken ct)
    {
        var who = await ProfessionalsAsync(windows.Where(w => w.ProfessionalId is not null).Select(w => w.ProfessionalId!.Value), ct);
        var clientInfo = await clients.GetAsync(windows.Where(w => w.ClientId is not null).Select(w => w.ClientId!.Value).Distinct().ToList(), ct);
        var matterInfo = await matters.GetAsync(windows.Where(w => w.MatterId is not null).Select(w => w.MatterId!.Value).Distinct().ToList(), ct);
        var zone = (await businessDays.GetAsync(ct)).TimeZone;
        return windows.Select(w => new ReclassificationWindowView(
            w.Id, w.Version, w.Users,
            w.ClientId is { } c ? new ReferenceView(c, clientInfo.GetValueOrDefault(c)?.Code ?? "", clientInfo.GetValueOrDefault(c)?.Name ?? "") : null,
            w.MatterId is { } m ? new ReferenceView(m, matterInfo.GetValueOrDefault(m)?.Number ?? "", matterInfo.GetValueOrDefault(m)?.Title ?? "") : null,
            w.ProfessionalId is { } p ? who.GetValueOrDefault(p) : null,
            w.From, w.To, TimeZoneInfo.ConvertTime(w.Until, zone), w.Reason, w.ActiveAt(now), w.CreatedBy, w.CreatedAt, w.EndedBy, w.EndedAt)).ToList();
    }
}

/// <remarks><see cref="Until"/>: a local date and time in the firm's time zone (<c>2026-12-10T18:00</c>), or an instant with its offset.</remarks>
public sealed record CutoffUnlockInput(Guid? ProfessionalId, DateOnly? From, DateOnly? To, string? Until, string? Reason);

public sealed record ReclassificationWindowInput(
    IReadOnlyList<string>? Users, Guid? ClientId, Guid? MatterId, Guid? ProfessionalId, DateOnly? From, DateOnly? To, string? Until, string? Reason);

public sealed record CutoffUnlockView(
    Guid Id, int Version, ProfessionalRef? Professional, DateOnly From, DateOnly To, DateTimeOffset Until, string Reason, bool Active,
    string CreatedBy, DateTimeOffset CreatedAt, string? EndedBy, DateTimeOffset? EndedAt)
{
    /// <summary>The deadline is shown in the firm's time zone, as it was typed.</summary>
    public static CutoffUnlockView Of(CutoffUnlock u, ProfessionalRef? professional, DateTimeOffset now, BusinessCalendar calendar) =>
        new(u.Id, u.Version, professional, u.From, u.To, TimeZoneInfo.ConvertTime(u.Until, calendar.TimeZone), u.Reason, u.ActiveAt(now), u.CreatedBy, u.CreatedAt, u.EndedBy, u.EndedAt);
}

/// <summary>A Client (code, name) or a Matter (number, title) a window filters on.</summary>
public sealed record ReferenceView(Guid Id, string Code, string Name);

public sealed record ReclassificationWindowView(
    Guid Id, int Version, IReadOnlyList<string> Users, ReferenceView? Client, ReferenceView? Matter, ProfessionalRef? Professional,
    DateOnly From, DateOnly To, DateTimeOffset Until, string Reason, bool Active, string CreatedBy, DateTimeOffset CreatedAt, string? EndedBy, DateTimeOffset? EndedAt);
