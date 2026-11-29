using LegalDesk.Modules.Legal.Contracts;
using LegalDesk.Modules.TimeExpense.Domain;
using LegalDesk.Modules.TimeExpense.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Modules.TimeExpense.Application;

/// <summary>
/// Cut-off Unlocks and Reclassification Windows (ADR-0042 §4; docs/specs/timesheet-policies.md, "Ways through a closed
/// period"). Users with <c>time-entries.unlock-periods</c> unlock anyone's days; Users with
/// <c>time-entries.manage-reclassification</c> open windows. Work Group leaders will unlock their team's days when Work Groups
/// exist (ADR-0043). Nothing is deleted: ending one early keeps who ended it and when.
/// </summary>
internal sealed class CutoffExceptionService(TimeExpenseDbContext db, IClientDirectory clients, IMatterDirectory matters, TimeExpenseClock clock)
{
    public async Task<IReadOnlyList<CutoffUnlockView>> UnlocksAsync(bool? active, Guid? professionalId, CancellationToken ct)
    {
        var now = clock.Now;
        var query = db.CutoffUnlocks.AsNoTracking();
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
        var who = await ProfessionalsAsync(unlocks.Select(u => u.ProfessionalId), ct);
        return unlocks.Select(u => CutoffUnlockView.Of(u, who.GetValueOrDefault(u.ProfessionalId), now)).ToList();
    }

    public async Task<Outcome<CutoffUnlockView>> UnlockAsync(CutoffUnlockInput input, Actor actor, CancellationToken ct)
    {
        var now = clock.Now;
        var problems = new List<FieldProblem>();
        var professional = input.ProfessionalId is { } pid ? (await ProfessionalsAsync([pid], ct)).GetValueOrDefault(pid) : null;
        if (professional is null)
        {
            problems.Add(new("professionalId", "required", "Choose the Professional whose days are reopened."));
        }

        CheckRange(input.From, input.To, problems);
        if (input.Until is not { } until)
        {
            problems.Add(new("until", "required", "Enter until when the days stay open."));
        }
        else if (until <= now || until > now + CutoffUnlock.MaxDuration)
        {
            problems.Add(new("until", "invalid-until", "The deadline must be in the future and at most 30 days ahead."));
        }

        CheckReason(input.Reason, CutoffUnlock.ReasonMaxLength, problems);
        if (problems.Count > 0)
        {
            return Outcome<CutoffUnlockView>.Invalid(problems);
        }

        var unlock = CutoffUnlock.Create(professional!.Id, input.From!.Value, input.To!.Value, input.Until!.Value, input.Reason!, actor.Login, now);
        db.CutoffUnlocks.Add(unlock);
        await db.SaveChangesAsync(ct);
        return Outcome<CutoffUnlockView>.Ok(CutoffUnlockView.Of(unlock, professional, now));
    }

    public async Task<Outcome<CutoffUnlockView>> EndUnlockAsync(Guid id, Actor actor, CancellationToken ct)
    {
        var unlock = await db.CutoffUnlocks.FirstOrDefaultAsync(u => u.Id == id, ct);
        if (unlock is null)
        {
            return Outcome<CutoffUnlockView>.Missing();
        }

        var now = clock.Now;
        if (!unlock.ActiveAt(now))
        {
            return Outcome<CutoffUnlockView>.Invalid("id", "already-ended", "This unlock has already ended.");
        }

        unlock.End(actor.Login, now);
        await db.SaveChangesAsync(ct);
        return Outcome<CutoffUnlockView>.Ok(CutoffUnlockView.Of(unlock, (await ProfessionalsAsync([unlock.ProfessionalId], ct)).GetValueOrDefault(unlock.ProfessionalId), now));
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
        var problems = new List<FieldProblem>();
        var users = (input.Users ?? []).Select(u => u.Trim()).Where(u => u.Length > 0).ToList();
        if (string.Join('\n', users).Length > ReclassificationWindow.UsersMaxLength)
        {
            problems.Add(new("users", "too-long", "Too many users: leave the list empty for anyone, or open several windows."));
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
            problems.Add(new("professionalId", "required", "This Professional doesn't exist."));
        }

        CheckRange(input.From, input.To, problems);
        if (input.Until is not { } until)
        {
            problems.Add(new("until", "required", "Enter until when the window stays open."));
        }
        else if (until <= now)
        {
            problems.Add(new("until", "invalid-until", "The deadline must be in the future."));
        }

        CheckReason(input.Reason, ReclassificationWindow.ReasonMaxLength, problems);
        if (problems.Count > 0)
        {
            return Outcome<ReclassificationWindowView>.Invalid(problems);
        }

        var window = ReclassificationWindow.Create(
            new(users, input.ClientId, input.MatterId, input.ProfessionalId, input.From!.Value, input.To!.Value, input.Until!.Value, input.Reason!), actor.Login, now);
        db.ReclassificationWindows.Add(window);
        await db.SaveChangesAsync(ct);
        return Outcome<ReclassificationWindowView>.Ok((await ViewsAsync([window], now, ct))[0]);
    }

    public async Task<Outcome<ReclassificationWindowView>> EndWindowAsync(Guid id, Actor actor, CancellationToken ct)
    {
        var window = await db.ReclassificationWindows.FirstOrDefaultAsync(w => w.Id == id, ct);
        if (window is null)
        {
            return Outcome<ReclassificationWindowView>.Missing();
        }

        var now = clock.Now;
        if (!window.ActiveAt(now))
        {
            return Outcome<ReclassificationWindowView>.Invalid("id", "already-ended", "This window has already ended.");
        }

        window.End(actor.Login, now);
        await db.SaveChangesAsync(ct);
        return Outcome<ReclassificationWindowView>.Ok((await ViewsAsync([window], now, ct))[0]);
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
        return windows.Select(w => new ReclassificationWindowView(
            w.Id, w.Version, w.Users,
            w.ClientId is { } c ? new ReferenceView(c, clientInfo.GetValueOrDefault(c)?.Code ?? "", clientInfo.GetValueOrDefault(c)?.Name ?? "") : null,
            w.MatterId is { } m ? new ReferenceView(m, matterInfo.GetValueOrDefault(m)?.Number ?? "", matterInfo.GetValueOrDefault(m)?.Title ?? "") : null,
            w.ProfessionalId is { } p ? who.GetValueOrDefault(p) : null,
            w.From, w.To, w.Until, w.Reason, w.ActiveAt(now), w.CreatedBy, w.CreatedAt, w.EndedBy, w.EndedAt)).ToList();
    }
}

public sealed record CutoffUnlockInput(Guid? ProfessionalId, DateOnly? From, DateOnly? To, DateTimeOffset? Until, string? Reason);

public sealed record ReclassificationWindowInput(
    IReadOnlyList<string>? Users, Guid? ClientId, Guid? MatterId, Guid? ProfessionalId, DateOnly? From, DateOnly? To, DateTimeOffset? Until, string? Reason);

public sealed record CutoffUnlockView(
    Guid Id, int Version, ProfessionalRef? Professional, DateOnly From, DateOnly To, DateTimeOffset Until, string Reason, bool Active,
    string CreatedBy, DateTimeOffset CreatedAt, string? EndedBy, DateTimeOffset? EndedAt)
{
    public static CutoffUnlockView Of(CutoffUnlock u, ProfessionalRef? professional, DateTimeOffset now) =>
        new(u.Id, u.Version, professional, u.From, u.To, u.Until, u.Reason, u.ActiveAt(now), u.CreatedBy, u.CreatedAt, u.EndedBy, u.EndedAt);
}

/// <summary>A Client (code, name) or a Matter (number, title) a window filters on.</summary>
public sealed record ReferenceView(Guid Id, string Code, string Name);

public sealed record ReclassificationWindowView(
    Guid Id, int Version, IReadOnlyList<string> Users, ReferenceView? Client, ReferenceView? Matter, ProfessionalRef? Professional,
    DateOnly From, DateOnly To, DateTimeOffset Until, string Reason, bool Active, string CreatedBy, DateTimeOffset CreatedAt, string? EndedBy, DateTimeOffset? EndedAt);
