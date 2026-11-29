using System.Linq.Expressions;
using LegalDesk.Modules.Legal.Contracts;
using LegalDesk.Modules.TimeExpense.Domain;
using LegalDesk.Modules.TimeExpense.Infrastructure;
using LegalDesk.Platform.DataIssues.Contracts;
using LegalDesk.Platform.Identity.Contracts;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Modules.TimeExpense.Application;

/// <summary>
/// Time Entries (docs/specs/time-entries.md, ADR-0034). A User records and sees the time of the Professional linked to their
/// sign-in; a Tenant Admin records and sees anyone's. The Matter's state is read through <see cref="IMatterDirectory"/>
/// (ADR-0031 §4); this module never reads Legal's tables.
/// </summary>
internal sealed class TimeEntryService(
    TimeExpenseDbContext db, IMatterDirectory matters, IPersonDirectory persons, TimeExpenseClock clock, IDataIssues dataIssues)
{
    /// <summary>Days returned with their totals: a range longer than this returns the totals only.</summary>
    private const int MaxDays = 62;

    public async Task<TimeEntryPage> ListAsync(TimeEntryQuery q, Actor actor, CancellationToken ct)
    {
        var page = Math.Max(q.Page, 1);
        var pageSize = Math.Clamp(q.PageSize, 1, 200);
        var query = db.TimeEntries.AsNoTracking();
        var professionalId = q.ProfessionalId;
        if (!IsAdmin(actor))
        {
            // Users see their own time only; who else may see whose (LegalDesk 12 Work Groups) is an open question.
            var own = await OwnProfessionalIdAsync(actor, ct);
            if (own is null || (professionalId is { } asked && asked != own))
            {
                return new TimeEntryPage([], 0, page, pageSize, new TimeEntryTotals(0, 0), []);
            }

            professionalId = own;
        }

        if (professionalId is { } p)
        {
            query = query.Where(e => e.ProfessionalId == p);
        }

        if (q.MatterId is { } matterId)
        {
            query = query.Where(e => e.MatterId == matterId);
        }

        if (q.ClientId is { } clientId)
        {
            query = query.WhereMatterIn(await matters.IdsOfClientAsync(clientId, ct));
        }

        if (q.From is { } from)
        {
            query = query.Where(e => e.WorkedOn >= from);
        }

        if (q.To is { } to)
        {
            query = query.Where(e => e.WorkedOn <= to);
        }

        if (q.WithIssues is { } withIssues)
        {
            query = query.Where(e => (e.OpenDataIssues > 0) == withIssues);
        }

        var total = await query.CountAsync(ct);
        var sums = await query.GroupBy(e => 1)
            .Select(g => new { Minutes = g.Sum(e => e.Minutes), Billable = g.Sum(e => e.Billable ? e.Minutes : 0) })
            .FirstOrDefaultAsync(ct);
        IReadOnlyList<TimeEntryDay> days = [];
        if (q.From is { } first && q.To is { } last && last.DayNumber - first.DayNumber < MaxDays)
        {
            days = (await query.GroupBy(e => e.WorkedOn).Select(g => new { g.Key, Minutes = g.Sum(e => e.Minutes) }).ToListAsync(ct))
                .OrderBy(d => d.Key).Select(d => new TimeEntryDay(d.Key, d.Minutes)).ToList();
        }

        var entries = await query.OrderByDescending(e => e.WorkedOn).ThenByDescending(e => e.CreatedAt).ThenBy(e => e.Id)
            .Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(ct);
        return new TimeEntryPage(await ViewsAsync(entries, ct), total, page, pageSize, new TimeEntryTotals(sums?.Minutes ?? 0, sums?.Billable ?? 0), days);
    }

    public async Task<TimeEntryView?> GetAsync(Guid id, Actor actor, CancellationToken ct)
    {
        var entry = await db.TimeEntries.AsNoTracking().FirstOrDefaultAsync(e => e.Id == id, ct);
        return entry is not null && await MayRecordForAsync(actor, entry.ProfessionalId, ct) ? (await ViewsAsync([entry], ct))[0] : null;
    }

    public async Task<Outcome<TimeEntryView>> CreateAsync(TimeEntryInput input, Actor actor, CancellationToken ct)
    {
        if (input.ProfessionalId is { } p && !await MayRecordForAsync(actor, p, ct))
        {
            return Forbidden();
        }

        // The 24-hour check sums the day and then saves: the Professional's row is locked first, so two saves for the same
        // Professional run one after the other and can't both pass it.
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await LockProfessionalsAsync([input.ProfessionalId], ct);
        var (data, problems) = await ValidateAsync(input, existing: null, ct);
        if (problems.Count > 0)
        {
            return Outcome<TimeEntryView>.Invalid(problems);
        }

        var entry = TimeEntry.Create(data!, actor.Login, clock.Now);
        db.TimeEntries.Add(entry);
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return Outcome<TimeEntryView>.Ok((await ViewsAsync([entry], ct))[0]);
    }

    public async Task<Outcome<TimeEntryView>> UpdateAsync(Guid id, int version, TimeEntryInput input, Actor actor, CancellationToken ct)
    {
        var entry = await db.TimeEntries.FirstOrDefaultAsync(e => e.Id == id, ct);
        if (entry is null || !await MayRecordForAsync(actor, entry.ProfessionalId, ct))
        {
            return Outcome<TimeEntryView>.Missing();
        }

        if (input.ProfessionalId is { } p && !await MayRecordForAsync(actor, p, ct))
        {
            return Forbidden();
        }

        if (entry.Version != version)
        {
            return Outcome<TimeEntryView>.Conflict();
        }

        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await LockProfessionalsAsync([entry.ProfessionalId, input.ProfessionalId], ct); // see CreateAsync
        var (data, problems) = await ValidateAsync(input, entry, ct);
        if (problems.Count > 0)
        {
            return Outcome<TimeEntryView>.Invalid(problems);
        }

        entry.Update(data!, actor.Login, clock.Now);
        try
        {
            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Outcome<TimeEntryView>.Conflict();
        }

        // A valid save settles the migration issues about the entry's own values (the User has seen and confirmed them).
        await dataIssues.ResolveAsync(TimeExpenseDataIssues.TimeEntry, entry.Id, null, actor.Login, ct);
        return Outcome<TimeEntryView>.Ok((await ViewsAsync([entry], ct))[0]);
    }

    /// <summary>
    /// Deletes an entry that is not locked. Deleting is a physical removal, as in LegalDesk 12; billing will refuse it once the
    /// entry is on a pre-bill. A Matter with time entries blocked refuses deletes too (RN-137).
    /// </summary>
    public async Task<Outcome<TimeEntryView>> DeleteAsync(Guid id, int? version, Actor actor, CancellationToken ct)
    {
        var entry = await db.TimeEntries.FirstOrDefaultAsync(e => e.Id == id, ct);
        if (entry is null || !await MayRecordForAsync(actor, entry.ProfessionalId, ct))
        {
            return Outcome<TimeEntryView>.Missing();
        }

        if (version is null)
        {
            return Outcome<TimeEntryView>.Invalid("version", "required", "Send the version read, so a changed entry isn't deleted unseen.");
        }

        if (version != entry.Version)
        {
            return Outcome<TimeEntryView>.Conflict();
        }

        if (entry.Locked)
        {
            return Outcome<TimeEntryView>.Invalid("id", "entry-locked", "This time entry is billed, written off, reviewed or on a pre-bill, and can't be deleted.");
        }

        var matter = (await matters.GetAsync([entry.MatterId], ct)).GetValueOrDefault(entry.MatterId);
        if (matter?.TimeEntriesBlocked == true)
        {
            return Outcome<TimeEntryView>.Invalid("matterId", "matter-time-entries-blocked", "Time entries are blocked on this Matter.");
        }

        var view = (await ViewsAsync([entry], ct))[0];
        db.TimeEntries.Remove(entry);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Outcome<TimeEntryView>.Conflict();
        }

        await dataIssues.ResolveAsync(TimeExpenseDataIssues.TimeEntry, entry.Id, null, actor.Login, ct);
        return Outcome<TimeEntryView>.Ok(view);
    }

    /// <summary>
    /// A new entry with the same Professional, Matter, Activity Type, time, narrative, note and billable flag, on
    /// <paramref name="workedOn"/> (default today), with every rule of a new entry (LegalDesk 12 "Replicar").
    /// </summary>
    public async Task<Outcome<TimeEntryView>> DuplicateAsync(Guid id, DateOnly? workedOn, Actor actor, CancellationToken ct)
    {
        var source = await db.TimeEntries.AsNoTracking().FirstOrDefaultAsync(e => e.Id == id, ct);
        if (source is null || !await MayRecordForAsync(actor, source.ProfessionalId, ct))
        {
            return Outcome<TimeEntryView>.Missing();
        }

        return await CreateAsync(new TimeEntryInput(source.ProfessionalId, source.MatterId, source.ActivityTypeId, workedOn ?? clock.Today,
            source.Minutes, source.Narrative, source.Note, source.Billable), actor, ct);
    }

    private async Task<(TimeEntryData? Data, List<FieldProblem> Problems)> ValidateAsync(TimeEntryInput input, TimeEntry? existing, CancellationToken ct)
    {
        var problems = new List<FieldProblem>();
        if (existing?.Locked == true)
        {
            problems.Add(new("id", "entry-locked", "This time entry is billed, written off, reviewed or on a pre-bill, and can't be changed."));
            return (null, problems);
        }

        // The Professional: active (any end date stops new or changed time, LancamentoProfissionalInativo.cs:28-43).
        var professional = input.ProfessionalId is { } pid ? await db.Professionals.AsNoTracking().FirstOrDefaultAsync(p => p.Id == pid, ct) : null;
        if (professional is null)
        {
            problems.Add(new("professionalId", "required", "Choose the Professional who did the work."));
        }
        else if (professional.Status != ProfessionalStatus.Active)
        {
            problems.Add(new("professionalId", "professional-inactive", "This Professional is inactive and can't record time."));
        }

        var workedOn = input.WorkedOn;
        if (workedOn is null)
        {
            problems.Add(new("workedOn", "required", "Enter the day worked."));
        }
        else if (workedOn > clock.Today)
        {
            problems.Add(new("workedOn", "future-date", "Time can't be recorded for a future day.")); // TimesheetFuturo.cs:55-72
        }

        // The Matter (ADR-0031 §4): blocked refuses (CasoBloqueado.cs:26-72); closed refuses days after its close date
        // (CasoEncerrado.cs:41-48, tolerance QTD_DIAS_ENCERRAMENTO_CASO default 0).
        var matterIds = new[] { input.MatterId, existing?.MatterId }.OfType<Guid>().Distinct().ToList();
        var found = await matters.GetAsync(matterIds, ct);
        var matter = input.MatterId is { } mid ? found.GetValueOrDefault(mid) : null;
        if (matter is null)
        {
            problems.Add(new("matterId", "required", "Choose the Matter."));
        }
        else if (matter.TimeEntriesBlocked)
        {
            problems.Add(new("matterId", "matter-time-entries-blocked", "Time entries are blocked on this Matter."));
        }
        else if (matter.Closed && workedOn is { } day && matter.ClosedOn is { } closedOn && day > closedOn) // no close date: accepted, as in the legacy
        {
            problems.Add(new("matterId", "matter-closed", "This Matter is closed: it accepts time only up to its close date."));
        }

        if (existing is not null && existing.MatterId != input.MatterId && found.GetValueOrDefault(existing.MatterId)?.TimeEntriesBlocked == true)
        {
            problems.Add(new("matterId", "matter-time-entries-blocked", "Time entries are blocked on the entry's current Matter: it can't be moved."));
        }

        var activity = input.ActivityTypeId is { } aid ? await db.ActivityTypes.AsNoTracking().FirstOrDefaultAsync(a => a.Id == aid, ct) : null;
        if (activity is null)
        {
            problems.Add(new("activityTypeId", "required", "Choose the Activity Type."));
        }
        else if (!activity.Active)
        {
            problems.Add(new("activityTypeId", "activity-type-inactive", "This Activity Type is inactive and can't be used."));
        }

        // Unchanged time keeps its value: a migrated entry's legacy minutes are not re-rounded by an edit of another field (ADR-0034 §3).
        var minutes = existing is not null && input.Minutes == existing.Minutes ? existing.Minutes : TimeEntryRules.RoundUp(input.Minutes ?? 0);
        if (input.Minutes is not > 0 || minutes > TimeEntryRules.MinutesPerDay)
        {
            problems.Add(new("minutes", "invalid-duration", "Enter a time worked of more than zero and at most 24 hours."));
        }
        else if (professional is not null && workedOn is { } date)
        {
            // At most 24 hours per Professional per calendar day (RN-187, Timesheet24Horas.cs:34-43; the legacy compares instants).
            var excluded = existing?.Id ?? Guid.Empty;
            var recorded = await db.TimeEntries.AsNoTracking()
                .Where(e => e.ProfessionalId == professional.Id && e.WorkedOn == date && e.Id != excluded).SumAsync(e => e.Minutes, ct);
            if (recorded + minutes > TimeEntryRules.MinutesPerDay)
            {
                problems.Add(new("minutes", "day-over-24h", $"This day would have more than 24 hours for this Professional ({recorded} minutes already recorded)."));
            }
        }

        var narrative = input.Narrative?.Trim() ?? "";
        if (narrative.Length == 0)
        {
            problems.Add(new("narrative", "required", "Describe the work done."));
        }
        else if (narrative.Length > TimeEntry.NarrativeMaxLength)
        {
            problems.Add(new("narrative", "too-long", $"At most {TimeEntry.NarrativeMaxLength} characters."));
        }

        if (input.Note?.Trim().Length > TimeEntry.NoteMaxLength)
        {
            problems.Add(new("note", "too-long", $"At most {TimeEntry.NoteMaxLength} characters."));
        }

        return problems.Count > 0
            ? (null, problems)
            : (new TimeEntryData(professional!.Id, matter!.Id, activity!.Id, workedOn!.Value, minutes, narrative, input.Note, input.Billable ?? true), problems);
    }

    /// <summary>
    /// Locks the Professionals' rows until the transaction ends, in id order so two saves never wait on each other in a cycle.
    /// A no-op UPDATE takes the row lock the same way on PostgreSQL and Oracle (SELECT … FOR UPDATE can't be run portably
    /// through EF here). Unknown ids lock nothing; validation reports them.
    /// </summary>
    private async Task LockProfessionalsAsync(IEnumerable<Guid?> ids, CancellationToken ct)
    {
        foreach (var id in ids.OfType<Guid>().Distinct().Order())
        {
            await db.Database.ExecuteSqlAsync($"UPDATE professional SET open_data_issues = open_data_issues WHERE id = {id}", ct);
        }
    }

    /// <summary>A Tenant Admin records for anyone; any other User only for the Professional linked to their sign-in (ADR-0033 §3).</summary>
    private async Task<bool> MayRecordForAsync(Actor actor, Guid professionalId, CancellationToken ct) =>
        IsAdmin(actor) || await OwnProfessionalIdAsync(actor, ct) == professionalId;

    private async Task<Guid?> OwnProfessionalIdAsync(Actor actor, CancellationToken ct)
    {
        var login = Professional.NormalizeLogin(actor.Login);
        return login is null ? null : await db.Professionals.AsNoTracking().Where(p => p.Login == login).Select(p => (Guid?)p.Id).FirstOrDefaultAsync(ct);
    }

    private static bool IsAdmin(Actor actor) => actor.Roles.Contains(LegalDeskRoles.TenantAdmin);

    private static Outcome<TimeEntryView> Forbidden() =>
        new(default, [new("professionalId", "not-your-professional", "You can record time only for the Professional linked to your sign-in.")], Forbidden: true);

    private async Task<IReadOnlyList<TimeEntryView>> ViewsAsync(IReadOnlyList<TimeEntry> entries, CancellationToken ct)
    {
        if (entries.Count == 0)
        {
            return [];
        }

        var professionalIds = entries.SelectMany(e => new[] { e.ProfessionalId, e.BilledAsProfessionalId }).Distinct().ToList();
        var professionals = await db.Professionals.AsNoTracking().Where(p => professionalIds.Contains(p.Id))
            .Select(p => new { p.Id, p.Initials, p.DisplayName, p.PersonId }).ToDictionaryAsync(p => p.Id, ct);
        var names = await persons.GetAsync(professionals.Values.Select(p => p.PersonId).ToList(), ct);
        var matterInfo = await matters.GetAsync(entries.Select(e => e.MatterId).Distinct().ToList(), ct);
        var typeIds = entries.Select(e => e.ActivityTypeId).Distinct().ToList();
        var types = await db.ActivityTypes.AsNoTracking().Where(a => typeIds.Contains(a.Id)).ToDictionaryAsync(a => a.Id, ct);

        ProfessionalRef Who(Guid id) => professionals.TryGetValue(id, out var p)
            ? new(p.Id, p.Initials, p.DisplayName ?? names.GetValueOrDefault(p.PersonId)?.Name ?? p.Initials)
            : new(id, "", "");

        return entries.Select(e =>
        {
            var m = matterInfo.GetValueOrDefault(e.MatterId);
            return new TimeEntryView(
                e.Id, e.Version, Who(e.ProfessionalId), Who(e.BilledAsProfessionalId),
                new MatterRef(e.MatterId, m?.Number ?? "", m?.Title ?? "", m?.ClientId ?? Guid.Empty, m?.ClientCode ?? "", m?.ClientName ?? "",
                    m?.Closed ?? false, m?.ClosedOn, m?.TimeEntriesBlocked ?? false),
                new ActivityTypeRef(e.ActivityTypeId, types.GetValueOrDefault(e.ActivityTypeId)?.Name ?? ""),
                e.WorkedOn, e.Minutes, e.Narrative, e.Note, e.Billable, e.BillingStatus, e.Reviewed, e.OnPreBill, e.Locked, e.OpenDataIssues,
                e.CreatedBy, e.CreatedAt, e.UpdatedBy, e.UpdatedAt);
        }).ToList();
    }
}

internal static class TimeEntryQueries
{
    /// <summary>Entries on any of these Matters, as OR-ed IN lists of 500 (Oracle allows at most 1,000 values per list).</summary>
    public static IQueryable<TimeEntry> WhereMatterIn(this IQueryable<TimeEntry> query, IReadOnlyCollection<Guid> matterIds)
    {
        if (matterIds.Count == 0)
        {
            return query.Where(_ => false);
        }

        var entry = Expression.Parameter(typeof(TimeEntry), "e");
        var matter = Expression.Property(entry, nameof(TimeEntry.MatterId));
        var contains = typeof(Enumerable).GetMethods().Single(m => m.Name == nameof(Enumerable.Contains) && m.GetParameters().Length == 2).MakeGenericMethod(typeof(Guid));
        Expression? body = null;
        foreach (var chunk in matterIds.Chunk(500))
        {
            Expression test = Expression.Call(contains, Expression.Constant(chunk.ToList()), matter);
            body = body is null ? test : Expression.OrElse(body, test);
        }

        return query.Where(Expression.Lambda<Func<TimeEntry, bool>>(body!, entry));
    }
}

/// <summary>What the User sends; null fields are reported as required.</summary>
public sealed record TimeEntryInput(
    Guid? ProfessionalId, Guid? MatterId, Guid? ActivityTypeId, DateOnly? WorkedOn, int? Minutes, string? Narrative, string? Note, bool? Billable);

public sealed record TimeEntryQuery(
    Guid? ProfessionalId, Guid? MatterId, Guid? ClientId, DateOnly? From, DateOnly? To, bool? WithIssues, int Page, int PageSize);

public sealed record ProfessionalRef(Guid Id, string Initials, string Name);

public sealed record MatterRef(
    Guid Id, string Number, string Title, Guid ClientId, string ClientCode, string ClientName, bool Closed, DateOnly? ClosedOn, bool TimeEntriesBlocked);

public sealed record ActivityTypeRef(Guid Id, string Name);

public sealed record TimeEntryView(
    Guid Id, int Version, ProfessionalRef Professional, ProfessionalRef BilledAs, MatterRef Matter, ActivityTypeRef ActivityType, DateOnly WorkedOn,
    int Minutes, string? Narrative, string? Note, bool Billable, BillingStatus BillingStatus, bool Reviewed, bool OnPreBill, bool Locked, int OpenIssues,
    string CreatedBy, DateTimeOffset CreatedAt, string UpdatedBy, DateTimeOffset UpdatedAt);

/// <summary>Minutes of every entry matching the filters, and of the billable ones.</summary>
public sealed record TimeEntryTotals(long Minutes, long BillableMinutes);

/// <summary>Minutes recorded on one day (returned when the date range spans at most 62 days).</summary>
public sealed record TimeEntryDay(DateOnly Date, long Minutes);

public sealed record TimeEntryPage(
    IReadOnlyList<TimeEntryView> Items, int Total, int Page, int PageSize, TimeEntryTotals Totals, IReadOnlyList<TimeEntryDay> Days);
