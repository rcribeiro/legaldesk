using LegalDesk.Modules.Legal.Contracts;
using LegalDesk.Modules.TimeExpense.Contracts;
using LegalDesk.Modules.TimeExpense.Domain;
using LegalDesk.Modules.TimeExpense.Infrastructure;
using LegalDesk.Platform.Calendar.Contracts;
using LegalDesk.Platform.Configuration.Contracts;
using LegalDesk.Platform.DataIssues.Contracts;
using LegalDesk.Platform.Identity.Contracts;
using LegalDesk.Platform.Tenancy.Contracts;
using LegalDesk.Platform.Tenancy.Contracts.Lists;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace LegalDesk.Modules.TimeExpense.Application;

/// <summary>
/// Time Entries (docs/specs/time-entries.md, ADR-0034). Who may do what comes from the User's Active Profile (ADR-0036):
/// <c>time-entries.record</c> records the time of the Professional linked to the User's sign-in;
/// <c>time-entries.record-for-others</c> anyone's; <c>time-entries.view-all</c> sees anyone's. Without those, Work Groups with
/// the time-entries purpose let a Leader see, record, change and delete their team's time as each group allows (ADR-0043,
/// <see cref="IWorkGroupDirectory"/>); recording through a group still needs <c>time-entries.record</c>. Exemptions from the rules are
/// Permissions too (<c>time-entries.closed-matter</c>), and so is changing the billed-as Professional. The Matter's state is
/// read through <see cref="IMatterDirectory"/> (ADR-0031 §4); this module never reads Legal's tables.
/// </summary>
internal sealed partial class TimeEntryService(
    TimeExpenseDbContext db, IMatterDirectory matters, IPersonDirectory persons, TimeExpenseClock clock, IDataIssues dataIssues, ITenantSettings settings,
    IBusinessDays businessDays, IEnumerable<IWorkRecordedHandler> workHandlers, IWorkGroupDirectory workGroups, WorkGroupDirectory directory,
    Microsoft.Extensions.Logging.ILogger<TimeEntryService> logger, ITenantScopeFactory scopes, ITenantContext tenant, EbillingCodeCheck ebillingCheck,
    IEnumerable<IEntryChangeHandler> changeHandlers)
{
    /// <summary>The ways through a closed period the current save used, audited with it (ADR-0042 §4, §6).</summary>
    private readonly List<CutoffPass> _passes = [];

    /// <summary>
    /// Reference data read once per batch (copies, docs/specs/timesheet-productivity.md §4): the Professional, the Matters' state,
    /// the Activity Type, the Category's limit and the Cut-off in force don't change within one request, so a batch of 62 copies
    /// reads them once instead of 62 times. Null outside a batch: single saves read fresh, as before.
    /// </summary>
    private Dictionary<string, object?>? _batch;

    /// <summary>Starts a batch: <see cref="Memo{T}"/> keeps what it reads until the returned scope is disposed.</summary>
    internal IDisposable Batch()
    {
        _batch = new Dictionary<string, object?>(StringComparer.Ordinal);
        return new BatchScope(this);
    }

    /// <summary>
    /// Keeps Matters a batch already read (copy to Matters reads them all at once), so each copy finds its own Matter in the memo
    /// instead of reading it again. Only inside a batch.
    /// </summary>
    internal void PrimeMatters(IReadOnlyDictionary<Guid, LegalDesk.Modules.Legal.Contracts.MatterSummary> found)
    {
        if (_batch is null)
        {
            return;
        }

        foreach (var (id, matter) in found)
        {
            _batch[$"matters:{id}"] = (IReadOnlyDictionary<Guid, LegalDesk.Modules.Legal.Contracts.MatterSummary>)new Dictionary<Guid, LegalDesk.Modules.Legal.Contracts.MatterSummary> { [id] = matter };
        }
    }

    private sealed class BatchScope(TimeEntryService service) : IDisposable
    {
        public void Dispose() => service._batch = null;
    }

    private async Task<T> Memo<T>(string key, Func<Task<T>> load)
    {
        if (_batch is null)
        {
            return await load();
        }

        if (_batch.TryGetValue(key, out var cached))
        {
            return (T)cached!;
        }

        var value = await load();
        _batch[key] = value;
        return value;
    }

    /// <summary>
    /// The entry's view, with the warnings of the module that bills it (ADR-0045 §2: "not covered by any Billing Arrangement").
    /// Saving never fails because of them.
    /// </summary>
    private async Task<TimeEntryView> SavedViewAsync(TimeEntry entry, string user, CancellationToken ct, (Guid MatterId, DateOnly Day, bool Billable)? before = null)
    {
        var view = (await ViewsAsync([entry], ct))[0];
        var billable = entry.Billable && entry.BillingStatus == BillingStatus.Unbilled;
        if (before is { Billable: true } was && (!billable || was.MatterId != entry.MatterId || was.Day != entry.WorkedOn))
        {
            await WorkRemovedAsync(was.MatterId, was.Day, user, ct);
        }

        if (!billable)
        {
            return view;
        }

        var warnings = new List<string>();
        foreach (var handler in workHandlers)
        {
            try
            {
                warnings.AddRange(await handler.OnWorkRecordedAsync(entry.MatterId, WorkKinds.Fees, entry.WorkedOn, user, ct));
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                // The entry is saved; a failure here must never turn that into an error (the nightly check finds it again).
                LogHandlerFailed(logger, entry.Id, e);
            }
        }

        return warnings.Count == 0 ? view : view with { Warnings = warnings.Distinct(StringComparer.Ordinal).ToList() };
    }

    /// <summary>A billing action changed the billable flag: Billing's coverage follows it as for any save (ADR-0045 §2).</summary>
    internal async Task BillableChangedAsync(TimeEntry entry, bool wasBillable, string user, CancellationToken ct) =>
        await SavedViewAsync(entry, user, ct, (entry.MatterId, entry.WorkedOn, wasBillable && entry.BillingStatus == BillingStatus.Unbilled));

    private async Task WorkRemovedAsync(Guid matterId, DateOnly day, string user, CancellationToken ct)
    {
        foreach (var handler in workHandlers)
        {
            try
            {
                await handler.OnWorkRemovedAsync(matterId, WorkKinds.Fees, day, user, ct);
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                LogHandlerFailed(logger, matterId, e);
            }
        }
    }

    /// <summary>
    /// Tells the change handlers (Shared Entries) after the save committed: a failure there never turns the saved change into an
    /// error; it is logged, and the handler tells whoever it concerns.
    /// </summary>
    private async Task ChangedAsync(Func<IEntryChangeHandler, Task> tell, Guid entryId)
    {
        foreach (var handler in changeHandlers)
        {
            try
            {
                await tell(handler);
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                db.ChangeTracker.Clear();
                LogChangeHandlerFailed(logger, entryId, e);
            }
        }
    }

    [Microsoft.Extensions.Logging.LoggerMessage(Level = Microsoft.Extensions.Logging.LogLevel.Error, Message = "A change handler failed after time entry {Id} was saved; the entry stays saved")]
    private static partial void LogChangeHandlerFailed(Microsoft.Extensions.Logging.ILogger logger, Guid id, Exception exception);

    [Microsoft.Extensions.Logging.LoggerMessage(Level = Microsoft.Extensions.Logging.LogLevel.Error, Message = "Billing's handler failed after time entry {Id} was saved; the entry stays saved")]
    private static partial void LogHandlerFailed(Microsoft.Extensions.Logging.ILogger logger, Guid id, Exception exception);

    /// <summary>Days returned with their totals: a range longer than this returns the totals only.</summary>
    private const int MaxDays = 62;

    /// <summary>
    /// The fields the time entries list may be sorted and filtered by (docs/ux/list-parity.md). The Professional and the Matter
    /// live in other modules' tables (ADR-0007), so they filter by id only and can't be sort keys.
    /// </summary>
    public static readonly ListFields<TimeEntry> Fields = new ListFields<TimeEntry>()
        .Date("workedOn", e => e.WorkedOn)
        .Number("minutes", e => e.WorkedMinutes) // Worked Time
                                                 // Billable Time (ADR-0053 §1): COALESCE(billable_minutes, duration_minutes); filtered inside the list's date range.
        .Number("billableMinutes", TimeEntryRules.EffectiveBillableMinutes)
        // Productive Time (prebill-review.md §3.11): COALESCE(productive_minutes, duration_minutes); filtered inside the date range.
        .Number("productiveMinutes", TimeEntryRules.EffectiveProductiveMinutes)
        // Held for a later Pre-bill (prebill-review.md §3.6): a date filter and sort, no index (the list is narrowed by period first).
        .Date("deferredUntil", e => e.DeferredUntil)
        .LongText("narrative", e => e.Narrative, key: e => e.NarrativeSearch)
        .Boolean("billable", e => e.Billable)
        .Enum("billingStatus", e => e.BillingStatus)
        .Boolean("reviewed", e => e.FixedFeeReviewed)
        .Boolean("onPreBill", e => e.OnPreBill)
        .Enum("approvalStatus", e => e.ApprovalStatus)
        .Reference("activityTypeId", e => e.ActivityTypeId)
        .Reference("professionalId", e => e.ProfessionalId)
        .Reference("matterId", e => e.MatterId)
        .Number("openIssues", e => e.OpenDataIssues)
        // Copies (docs/specs/timesheet-productivity.md §3.2): a filter only; the list is always narrowed first.
        .Boolean("copied", e => e.CopiedFromId != null, sortable: false)
        // E-billing codes (ADR-0037 §4): filters only; no index, the list is always narrowed first (docs/specs/ebilling.md, Volumes).
        .Code("ebillingCodeSet", e => e.EbillingCodeSet, sortable: false)
        .Code("ebillingPhase", e => e.EbillingPhase, sortable: false)
        .Code("ebillingTask", e => e.EbillingTask, sortable: false)
        .Code("ebillingActivity", e => e.EbillingActivity, sortable: false)
        .Instant("createdAt", e => e.CreatedAt)
        .ThenBy(e => e.Id)
        .SortByDefault("-workedOn,-createdAt");

    public async Task<TimeEntryPage> ListAsync(TimeEntryQuery q, ListCriteria<TimeEntry> criteria, Actor actor, CancellationToken ct)
    {
        var pageSize = Math.Clamp(q.PageSize, 1, 200);
        var seesBillable = await SeesBillableTimeAsync(actor, ct);
        var visibility = await BillingVisibilityAsync(actor, ct);
        if (await FilteredAsync(q, criteria, actor, ct) is not { } query)
        {
            return new TimeEntryPage([], 0, null, pageSize, new TimeEntryTotals(0, seesBillable ? 0 : null), []);
        }

        // The total, the sums and the days only when asked (the first page): the next pages keep the first page's, so a page
        // costs no full pass of the filtered set (ADR-0048).
        if (!q.Count)
        {
            var next = await criteria.PageAsync(query, db.Database, e => e, q.After, pageSize, ct);
            return new TimeEntryPage(Shown(await ViewsAsync(next.Items, ct), visibility), null, next.Next, pageSize, null, null);
        }

        var total = await query.CountAsync(ct);
        var sums = await query.GroupBy(e => 1)
            // "Tempo cobrável": the Billable Time of billable entries (docs/specs/time-review-by-matter.md §3.2 rule 6).
            .Select(g => new { Minutes = g.Sum(e => (long)e.WorkedMinutes), Billable = g.Sum(e => e.Billable ? (long)(e.BillableMinutesSet ?? e.WorkedMinutes) : 0L) })
            .FirstOrDefaultAsync(ct);
        IReadOnlyList<TimeEntryDay> days = [];
        if (q.From is { } first && q.To is { } last && last.DayNumber - first.DayNumber < MaxDays)
        {
            days = (await query.GroupBy(e => e.WorkedOn).Select(g => new { g.Key, Minutes = g.Sum(e => (long)e.WorkedMinutes) }).ToListAsync(ct))
                .OrderBy(d => d.Key).Select(d => new TimeEntryDay(d.Key, d.Minutes)).ToList();
        }

        // Keyset pages in the order asked for, never OFFSET (ADR-0048): the rows after the previous page's last one.
        var keyset = await criteria.PageAsync(query, db.Database, e => e, q.After, pageSize, ct);
        return new TimeEntryPage(
            Shown(await ViewsAsync(keyset.Items, ct), visibility), total, keyset.Next, pageSize,
            new TimeEntryTotals(sums?.Minutes ?? 0, seesBillable ? sums?.Billable ?? 0 : null), days);
    }

    /// <summary>Every time entry the list shows the actor with these filters, in its order, as a CSV export.</summary>
    public async Task<ListExport> ExportAsync(TimeEntryQuery q, ListCriteria<TimeEntry> criteria, Actor actor, CancellationToken ct)
    {
        var query = await FilteredAsync(q, criteria, actor, ct);
        var seesBillable = await SeesBillableTimeAsync(actor, ct);
        var billableColumn = seesBillable ? new (string, Func<TimeEntryView, object?>)[] { ("billable_minutes", r => r.BillableMinutes) } : [];
        // How time is billed goes in the file only for those who see it (time-entries.view-billing): the file never shows more than the screen.
        var billingColumns = seesBillable
            ? new (string, Func<TimeEntryView, object?>)[]
            {
                ("billing_status", r => r.BillingStatus), ("reviewed", r => r.Reviewed), ("productive_minutes", r => r.ProductiveMinutes),
                ("deferred_until", r => r.DeferredUntil),
            }
            : [];
        return ListExport.Of(query is null ? 0 : await query.CountAsync(ct), () => query is null ? ListCsv.From<TimeEntryView>([]) : StreamAsync(q, criteria, actor, ct), [
            ("worked_on", r => r.WorkedOn), ("professional", r => r.Professional.Initials), ("professional_name", r => r.Professional.Name),
            ("client_code", r => r.Matter.ClientCode), ("client_name", r => r.Matter.ClientName), ("matter_code", r => r.Matter.Code), ("matter_number", r => r.Matter.Number),
            ("matter_title", r => r.Matter.Title), ("activity_type", r => r.ActivityType.Name), ("minutes", r => r.Minutes),
            .. billableColumn,
            ("narrative", r => r.Narrative), ("billable", r => r.Billable),
            .. billingColumns,
            ("approval_status", r => r.Approval.Status), ("approval_changed_by", r => r.Approval.ApprovedBy ?? r.Approval.RejectedBy),
            ("approval_changed_at", r => r.Approval.ApprovedAt ?? r.Approval.RejectedAt),
            ("ebilling_code_set", r => r.Ebilling?.CodeSet), ("ebilling_phase", r => r.Ebilling?.Phase), ("ebilling_task", r => r.Ebilling?.Task),
            ("ebilling_activity", r => r.Ebilling?.Activity), ("copied", r => r.Copied)]);
    }

    /// <summary>
    /// The entries from one ordered query, read forward-only in pages (ADR-0048 §5; never OFFSET), each page described with its
    /// Matter and Professionals. The query runs on a context of its own: describing a page reads this service's context while the
    /// reader is still open, and a connection runs one command at a time.
    /// </summary>
    private async IAsyncEnumerable<TimeEntryView> StreamAsync(
        TimeEntryQuery q, ListCriteria<TimeEntry> criteria, Actor actor, [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct)
    {
        await using var scope = scopes.CreateTenantScope(tenant.Slug ?? throw new InvalidOperationException("No Tenant is set."));
        var reader = scope.ServiceProvider.GetRequiredService<TimeExpenseDbContext>();
        if (await FilteredAsync(q, criteria, actor, ct, reader) is not { } query)
        {
            yield break;
        }

        var rows = ListSnapshot.ReadAsync(reader.Database, criteria.Order(query, reader.Database).AsAsyncEnumerable, ct);
        var visibility = await BillingVisibilityAsync(actor, ct);
        await foreach (var view in ListPages.DescribeAsync<TimeEntry, TimeEntryView>(rows, ViewsAsync, cancellationToken: ct))
        {
            yield return Shown(view, visibility);
        }
    }

    /// <summary>The list's filters; null when the actor may see none of the entries asked for.</summary>
    private async Task<IQueryable<TimeEntry>?> FilteredAsync(
        TimeEntryQuery q, ListCriteria<TimeEntry> criteria, Actor actor, CancellationToken ct, TimeExpenseDbContext? context = null)
    {
        // One context for the whole query: the visibility filter's subquery reads Work Groups from the same one.
        var source = context ?? db;
        var query = source.TimeEntries.AsNoTracking();
        var professionalId = q.ProfessionalId;
        if (!SeesAll(actor) || q.Team == true)
        {
            // Without view-all: the User's own time and their team's (Work Groups with the time-entries purpose, ADR-0043).
            // "Minha equipe" (team) narrows anyone's view to the same set.
            // Each entry is checked against its own day: a Leader sees a member's days while both were in the group.
            // With record-for-others: also what they recorded for others ("Minha equipe" stays the team only).
            if (await TimeEntryScope.VisibleAsync(source, directory, actor.Login, ct, logger,
                    recorded: q.Team != true && TimeEntryScope.SeesRecorded(actor.Permissions)) is not { } visible)
            {
                return null;
            }

            query = query.Where(visible);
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

        query = criteria.Filter(query);
        return query;
    }

    public async Task<TimeEntryView?> GetAsync(Guid id, Actor actor, CancellationToken ct)
    {
        var entry = await db.TimeEntries.AsNoTracking().FirstOrDefaultAsync(e => e.Id == id, ct);
        return entry is not null && await MaySeeAsync(actor, entry.ProfessionalId, entry.WorkedOn, ct, entry.CreatedBy)
            ? Shown((await ViewsAsync([entry], ct))[0], await BillingVisibilityAsync(actor, ct))
            : null;
    }

    public async Task<Outcome<TimeEntryView>> CreateAsync(TimeEntryInput input, Actor actor, CancellationToken ct) =>
        await CreateAsync(input, actor, billableCopied: false, ct);

    /// <param name="billableCopied">The billable flag comes from <paramref name="input"/>, set by the platform, not chosen by the User: a
    /// Duplicate copies its source's, a Scheduled Vacation's day is not billable.</param>
    /// <param name="copiedFrom">The source of a copy (docs/specs/timesheet-productivity.md §3.2), marked on the new entry.</param>
    /// <param name="quiet">A batch copy: only the new entry's id is answered, so no view is built (Billing still hears of the work).</param>
    /// <param name="copyKey">A batch copy's <see cref="CopyRequestKey"/>, saved with the entry so a retry finds it.</param>
    private async Task<Outcome<TimeEntryView>> CreateAsync(
        TimeEntryInput input, Actor actor, bool billableCopied, CancellationToken ct, Guid? copiedFrom = null, bool quiet = false, string? copyKey = null,
        Guid? vacationId = null, Guid? vacationClientId = null)
    {
        // Recording on Revisão por caso (docs/specs/time-review-by-matter.md §3.6): for any active Professional on a Matter of
        // the User's route, with time-entries.record-on-review; the route replaces the right to record for that Professional.
        var onReview = input.OnReview && input.MatterId is { } reviewMatter && actor.Can(Permissions.TimeEntriesRecordOnReview)
            && await OnMatterRouteAsync(actor, reviewMatter, ct);
        if (input.OnReview && !onReview)
        {
            return new(default, [new("matterId", "not-your-matter", "You record time from matter review only on the matters you review, with a role that allows it.")],
                Forbidden: true);
        }

        if (!onReview && !actor.Can(Permissions.TimeEntriesRecord) && !actor.Can(Permissions.TimeEntriesRecordForOthers))
        {
            return NotPermitted();
        }

        if (!onReview && input.ProfessionalId is { } p
            && await RefusalAsync(actor, WorkGroupRight.Record, p, input.WorkedOn, ct, vacation: vacationId is not null) is { } refused)
        {
            return refused;
        }

        // The daily checks (24 hours, Daily Hour Limit) sum the day and then save: the Professional's row is locked first, so
        // two saves for the same Professional run one after the other and can't both pass them.
        // Inside a caller's transaction (saving a Timer deletes it in the same one), that transaction commits; otherwise our own.
        await using var transaction = db.Database.CurrentTransaction is null ? await db.Database.BeginTransactionAsync(ct) : null;
        await LockProfessionalsAsync([input.ProfessionalId], ct);
        if (vacationId is not null && vacationClientId is { } internalClient && await OnInternalClientAsync(input, internalClient, ct))
        {
            return Outcome<TimeEntryView>.Invalid("workedOn", "already-recorded", "This day already has time on the firm's internal client.");
        }

        var (data, problems) = await ValidateAsync(input, existing: null, actor, ct, billableCopied);
        if (problems.Count > 0)
        {
            return Outcome<TimeEntryView>.Invalid(problems);
        }

        var entry = TimeEntry.Create(data!, actor.Login, clock.Now);
        if (copiedFrom is { } source)
        {
            entry.MarkCopiedFrom(source);
        }

        if (vacationId is { } vacation)
        {
            entry.MarkVacation(vacation);
            db.ScheduledVacationDays.Add(new ScheduledVacationDay(vacation, entry.WorkedOn)); // made: a later save won't remake it
        }

        db.TimeEntries.Add(entry);
        if (copyKey is not null)
        {
            db.CopyRequestKeys.Add(new CopyRequestKey(copyKey, entry.Id, clock.Now));
        }

        AuditPasses(entry.Id, "create", actor);
        await db.SaveChangesAsync(ct);
        if (transaction is not null)
        {
            await transaction.CommitAsync(ct);
        }

        if (quiet)
        {
            await RecordedAsync(entry, actor.Login, ct);
            return Outcome<TimeEntryView>.Ok(IdOnly(entry));
        }

        return Outcome<TimeEntryView>.Ok(Shown(await SavedViewAsync(entry, actor.Login, ct), await BillingVisibilityAsync(actor, ct)));
    }

    /// <summary>A batch's answer for one saved copy: its id, day and time; nothing else is read (no Matter or Person lookups).</summary>
    private static TimeEntryView IdOnly(TimeEntry e) => new(
        e.Id, e.Version, new ProfessionalRef(e.ProfessionalId, "", ""), null, new MatterRef(e.MatterId, "", "", Guid.Empty, "", "", false, null, false),
        new ActivityTypeRef(e.ActivityTypeId, ""), e.WorkedOn, e.WorkedMinutes, null, null, e.Narrative, e.Note, e.Billable, null, null, null, e.Locked, 0,
        e.CreatedBy, e.CreatedAt, e.UpdatedBy, e.UpdatedAt, new ApprovalView(e.ApprovalStatus, null, null, null, null, [], null, null, null, null));

    /// <summary>
    /// Tells Billing a billable entry was recorded (its coverage check, ADR-0045 §2), without building the view. In a batch, once
    /// per Matter and month: Billing Coverage is by month, so the other days of that month ask the same question.
    /// </summary>
    private async Task RecordedAsync(TimeEntry entry, string user, CancellationToken ct)
    {
        if (!entry.Billable || entry.BillingStatus != BillingStatus.Unbilled
            || (_batch is not null && !_batch.TryAdd($"recorded:{entry.MatterId}:{entry.WorkedOn.Year}-{entry.WorkedOn.Month}", null)))
        {
            return;
        }

        foreach (var handler in workHandlers)
        {
            try
            {
                await handler.OnWorkRecordedAsync(entry.MatterId, WorkKinds.Fees, entry.WorkedOn, user, ct);
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                LogHandlerFailed(logger, entry.Id, e);
            }
        }
    }

    /// <summary>Whether the actor's Professional is on the Matter's review route now (ADR-0053 §3), read from the Matter itself.</summary>
    internal async Task<bool> OnMatterRouteAsync(Actor actor, Guid matterId, CancellationToken ct) =>
        await OwnProfessionalIdAsync(actor, ct) is { } own
        && (await matters.ReviewersAsync([matterId], ct)).GetValueOrDefault(matterId)?.RoleOf(own) is not null;

    /// <summary>A review edit of one entry: another Matter (transfer) or another day.</summary>
    internal sealed record ReviewEdit(TimeEntry Entry, Guid? MatterId, DateOnly? WorkedOn);

    /// <summary>Locks the Professionals' rows in id order (one statement each), so two batches never wait on each other in a cycle.</summary>
    internal Task LockForReviewAsync(IEnumerable<Guid> professionalIds, CancellationToken ct) => LockProfessionalsAsync(professionalIds.Cast<Guid?>(), ct);

    /// <summary>
    /// Review edits of the record by a Matter reviewer (docs/specs/time-review-by-matter.md §3.6): another Matter (transfer) or
    /// another day, with the rules of an edit except the right to record for that Professional, which the route replaces. Reads
    /// once per batch what every entry needs (Matters, Professionals, Activity Types, the Cut-off, the Tenant policy, the
    /// e-billing check per target and codes), so 500 entries cost a few queries, not thousands. The caller holds the
    /// transaction and the Professionals' locks, and saves. Not on Approved or locked entries; the stored day and a new day are
    /// Cut-off checked (an Unlock or time-entries.closed-period passes; a Reclassification Window only a transfer, which keeps
    /// the day, ADR-0042 §4); a Reviewed entry goes back to Pending; the quality status is kept (no resubmission); a transfer
    /// clears a set Billable Time. Each entry answers on its own: null problems means applied.
    /// </summary>
    internal async Task<IReadOnlyList<IReadOnlyList<FieldProblem>>> ApplyReviewEditsAsync(
        IReadOnlyList<ReviewEdit> edits, EbillingInput? ebilling, string action, Actor actor, CancellationToken ct)
    {
        var policy = await TimeEntryPolicy.ReadAsync(settings, ct);
        var found = await matters.GetAsync(edits.SelectMany(e => new[] { e.Entry.MatterId, e.MatterId ?? e.Entry.MatterId }).Distinct().ToList(), ct);
        var professionalIds = edits.Select(e => e.Entry.ProfessionalId).Distinct().ToList();
        var professionals = await db.Professionals.AsNoTracking().WhereIn(p => p.Id, professionalIds).ToDictionaryAsync(p => p.Id, ct);
        var typeIds = edits.Select(e => e.Entry.ActivityTypeId).Distinct().ToList();
        var types = await db.ActivityTypes.AsNoTracking().WhereIn(a => a.Id, typeIds).ToDictionaryAsync(a => a.Id, a => a.Active, ct);
        var cutoff = await CutoffAsync(actor, professionalIds.Cast<Guid?>(), ct);
        var codes = new Dictionary<(Guid Matter, string? Phase, string? Task, string? Activity), (EbillingCodes? Codes, List<FieldProblem> Problems)>();
        var now = clock.Now;
        var answers = new List<IReadOnlyList<FieldProblem>>(edits.Count);
        foreach (var (entry, matterId, workedOn) in edits)
        {
            var problems = new List<FieldProblem>();
            var passes = new List<CutoffPass>();
            var target = matterId ?? entry.MatterId;
            var day = workedOn ?? entry.WorkedOn;
            var matter = found.GetValueOrDefault(target);
            if (entry.Locked)
            {
                problems.Add(new("id", "entry-locked", "This time entry is billed, written off, reviewed or on a pre-bill, and can't be changed."));
            }
            else if (entry.Approved)
            {
                problems.Add(new("id", EntryApproved, EntryApprovedMessage));
            }
            else if (professionals.GetValueOrDefault(entry.ProfessionalId)?.Status != ProfessionalStatus.Active)
            {
                problems.Add(new("professionalId", "professional-inactive", "This Professional is inactive and their time can't be changed."));
            }
            else if (matter is null)
            {
                problems.Add(new("matterId", "required", "Choose the Matter."));
            }
            else if (matter.TimeEntriesBlocked || (target != entry.MatterId && found.GetValueOrDefault(entry.MatterId)?.TimeEntriesBlocked == true))
            {
                problems.Add(new("matterId", "matter-time-entries-blocked", "Time entries are blocked on this Matter."));
            }
            else if (matter.Closed && matter.ClosedOn is { } closedOn && day > closedOn && !actor.Can(Permissions.TimeEntriesClosedMatter))
            {
                problems.Add(new("matterId", "matter-closed", "This Matter is closed: it accepts time only up to its close date."));
            }
            else if (day > clock.Today && !policy.AcceptsFutureDays(matter.ClientId))
            {
                problems.Add(new("workedOn", "future-date", "Time can't be recorded for a future day."));
            }
            else if (!types.GetValueOrDefault(entry.ActivityTypeId))
            {
                problems.Add(new("activityTypeId", "activity-type-inactive", "This Activity Type is inactive and can't be used."));
            }
            else if (string.IsNullOrWhiteSpace(entry.Narrative))
            {
                problems.Add(new("narrative", "required", "Describe the work done."));
            }

            if (problems.Count == 0 && cutoff is not null)
            {
                // The stored day: an Unlock or the exemption passes; a Reclassification Window only when the day stays (a transfer).
                if (cutoff.Check(entry.ProfessionalId, entry.WorkedOn) is var (stored, storedPass) && stored is not null)
                {
                    var clientId = found.GetValueOrDefault(entry.MatterId)?.ClientId ?? Guid.Empty;
                    var window = day == entry.WorkedOn
                        ? cutoff.Windows.FirstOrDefault(w => w.Covers(actor.Login, entry.ProfessionalId, entry.WorkedOn, entry.MatterId, clientId, cutoff.Now))
                        : null;
                    var pass = storedPass ?? (window is null ? null : new CutoffPass(CutoffBypass.ReclassificationWindow, window.Id, null, window.Reason));
                    if (pass is null)
                    {
                        problems.Add(ClosedProblem(stored, cutoff.Calendars.Tenant, stored: true));
                    }
                    else
                    {
                        passes.Add(pass);
                    }
                }

                if (problems.Count == 0 && day != entry.WorkedOn && cutoff.Check(entry.ProfessionalId, day) is var (closed, newPass) && closed is not null)
                {
                    if (newPass is null)
                    {
                        problems.Add(ClosedProblem(closed, cutoff.Calendars.Tenant, stored: false));
                    }
                    else if (!passes.Contains(newPass))
                    {
                        passes.Add(newPass);
                    }
                }
            }

            if (problems.Count == 0 && day != entry.WorkedOn)
            {
                // A day change adds the time to another day: the 24-hour day and the Category's Daily Hour Limit (one entry).
                var recorded = await db.TimeEntries.AsNoTracking()
                    .Where(e => e.ProfessionalId == entry.ProfessionalId && e.WorkedOn == day && e.Id != entry.Id).SumAsync(e => e.WorkedMinutes, ct);
                if (recorded + entry.WorkedMinutes > TimeEntryRules.MinutesPerDay)
                {
                    problems.Add(new("workedOn", "day-over-24h", $"This day would have more than 24 hours for this Professional ({recorded} minutes already recorded)."));
                }
                else if (await DailyLimitOfAsync(professionals[entry.ProfessionalId], day, ct) is { } limit && recorded + entry.WorkedMinutes > limit.Minutes
                    && !IsExemptFromDailyHourLimit(actor))
                {
                    problems.Add(new("workedOn", "over-daily-hour-limit",
                        $"Professionals of the Category {limit.CategoryCode} record at most {limit.Minutes} minutes a day ({recorded} minutes already recorded on this day)."));
                }
            }

            EbillingCodes? entryCodes = null;
            if (problems.Count == 0)
            {
                // E-billing codes against the target Matter's Profile (ADR-0037 §5): the codes sent, else the entry's own; checked
                // once per Matter and codes.
                var sent = ebilling ?? EbillingInput.Of(entry.Ebilling);
                var key = (target, sent?.Phase, sent?.Task, sent?.Activity);
                if (!codes.TryGetValue(key, out var checkedCodes))
                {
                    var found2 = new List<FieldProblem>();
                    checkedCodes = (await ebillingCheck.CheckAsync(target, sent, found2, ct), found2);
                    codes[key] = checkedCodes;
                }

                problems.AddRange(checkedCodes.Problems);
                entryCodes = checkedCodes.Codes;
            }

            if (problems.Count > 0)
            {
                answers.Add(problems);
                continue;
            }

            var before = (Matter: entry.MatterId, Day: entry.WorkedOn);
            entry.Update(new TimeEntryData(entry.ProfessionalId, target, entry.ActivityTypeId, day, entry.WorkedMinutes, entry.Narrative!, entry.Note, entry.Billable, entryCodes),
                actor.Login, now);
            var changes = new List<FieldChange>();
            if (before.Matter != entry.MatterId)
            {
                changes.Add(new FieldChange("matterId", before.Matter, entry.MatterId));
            }

            if (before.Day != entry.WorkedOn)
            {
                changes.Add(new FieldChange("workedOn", before.Day.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture),
                    entry.WorkedOn.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture)));
            }

            db.TimeEntryApprovalChanges.Add(TimeEntryApprovalChange.OfBilling(entry.Id, action, entry.ApprovalStatus, changes, null, actor.Login, now, ReviewKind.Quality));
            if (entry.ResetBillingReview())
            {
                db.TimeEntryApprovalChanges.Add(TimeEntryApprovalChange.OfBilling(entry.Id, "review-reset", entry.ApprovalStatus, null, null, actor.Login, now));
            }

            foreach (var pass in passes)
            {
                db.TimeEntryCutoffUses.Add(TimeEntryCutoffUse.Of(entry.Id, action, pass.Bypass, pass.ExceptionId, pass.Permission, pass.Reason, actor.Login, now));
            }

            answers.Add([]);
        }

        return answers;
    }

    /// <summary>
    /// Billing's coverage after review edits moved entries (ADR-0045 §2): one notice per distinct (Matter, month) left and per
    /// distinct (Matter, month) reached, however many entries moved.
    /// </summary>
    internal async Task MovedAsync(IReadOnlyCollection<(Guid FromMatter, DateOnly FromDay, bool WasBillable, Guid ToMatter, DateOnly ToDay, bool Billable)> moves, string user, CancellationToken ct)
    {
        static (Guid, int, int) Month(Guid matter, DateOnly day) => (matter, day.Year, day.Month);
        foreach (var removed in moves.Where(m => m.WasBillable && Month(m.FromMatter, m.FromDay) != Month(m.ToMatter, m.ToDay))
            .GroupBy(m => Month(m.FromMatter, m.FromDay)).Select(g => g.First()))
        {
            await WorkRemovedAsync(removed.FromMatter, removed.FromDay, user, ct);
        }

        foreach (var reached in moves.Where(m => m.Billable).GroupBy(m => Month(m.ToMatter, m.ToDay)).Select(g => g.First()))
        {
            foreach (var handler in workHandlers)
            {
                try
                {
                    await handler.OnWorkRecordedAsync(reached.ToMatter, WorkKinds.Fees, reached.ToDay, user, ct);
                }
                catch (Exception e) when (e is not OperationCanceledException)
                {
                    LogHandlerFailed(logger, reached.ToMatter, e);
                }
            }
        }
    }

    public Task<Outcome<TimeEntryView>> UpdateAsync(Guid id, int version, TimeEntryInput input, Actor actor, CancellationToken ct) =>
        UpdateAsync(id, version, input, actor, ct, offer: null);

    /// <summary>A Shared Entry's colleague entry in a bulk accept (docs/specs/timesheet-productivity.md §3.10): every rule of a new entry; ids only.</summary>
    internal Task<Outcome<TimeEntryView>> CreateQuietAsync(TimeEntryInput input, Actor actor, CancellationToken ct) =>
        CreateAsync(input, actor, billableCopied: false, ct, quiet: true);

    /// <summary>
    /// A Shared Entry's sync (docs/specs/timesheet-productivity.md §3.10): the source's new time and narrative written into the
    /// colleague's entry that the accepted offer <paramref name="offerId"/> created. The accepted offer is the authority, not a User's Permissions: only
    /// that entry, never another Professional or day, and every other rule of a change (approval, Cut-off, blocked Matter, daily
    /// limits) still applies.
    /// </summary>
    internal async Task<Outcome<TimeEntryView>> UpdateForSharedSyncAsync(Guid offerId, int version, TimeEntryInput input, CancellationToken ct) =>
        await db.SharedEntries.FirstOrDefaultAsync(o => o.Id == offerId, ct) is { Status: SharedEntryStatus.Accepted, ColleagueEntryId: { } target } offer
            ? await UpdateAsync(target, version, input, SharedEntrySyncActor, ct, offer)
            : Outcome<TimeEntryView>.Missing();

    /// <summary>Who a sync is recorded as (updated by); it holds no Permission.</summary>
    private static readonly Actor SharedEntrySyncActor = new("shared-entry-sync", [], new HashSet<string>(StringComparer.Ordinal));

    private async Task<Outcome<TimeEntryView>> UpdateAsync(Guid id, int version, TimeEntryInput input, Actor actor, CancellationToken ct, SharedEntry? offer)
    {
        var entry = await db.TimeEntries.FirstOrDefaultAsync(e => e.Id == id, ct);
        if (entry is null || (offer is null && !await MaySeeAsync(actor, entry.ProfessionalId, entry.WorkedOn, ct, entry.CreatedBy)))
        {
            return Outcome<TimeEntryView>.Missing();
        }

        // The sync's narrow path: the offer's own entry, same Professional and day.
        if (offer is not null && (input.ProfessionalId != entry.ProfessionalId || input.WorkedOn != entry.WorkedOn))
        {
            return Forbidden();
        }

        if (entry.Version != version)
        {
            return Outcome<TimeEntryView>.Conflict();
        }

        var before = (entry.MatterId, entry.WorkedOn, entry.Billable && entry.BillingStatus == BillingStatus.Unbilled);
        if (!entry.Locked && entry.Approved)
        {
            return Outcome<TimeEntryView>.Invalid("id", EntryApproved, EntryApprovedMessage);
        }

        if (input.Response?.Trim().Length > TimeEntryApprovalChange.TextMaxLength)
        {
            return Outcome<TimeEntryView>.Invalid("response", "too-long", $"At most {TimeEntryApprovalChange.TextMaxLength} characters.");
        }

        // Changing needs the right on the stored day and, when the day moves, on the new one too (a sync has the offer instead).
        if (offer is null && await RefusalAsync(actor, WorkGroupRight.Change, entry.ProfessionalId, entry.WorkedOn, ct) is { } refused)
        {
            return refused;
        }

        if (input.WorkedOn is { } newDay && newDay != entry.WorkedOn && (input.ProfessionalId ?? entry.ProfessionalId) == entry.ProfessionalId
            && await RefusalAsync(actor, WorkGroupRight.Change, entry.ProfessionalId, newDay, ct) is { } refusedOn)
        {
            return refusedOn;
        }

        // Moving an entry to another Professional records time for them.
        if (input.ProfessionalId is { } p && p != entry.ProfessionalId && await RefusalAsync(actor, WorkGroupRight.Record, p, input.WorkedOn ?? entry.WorkedOn, ct) is { } refusedFor)
        {
            return refusedFor.Problems[0].Code == "time-entries-not-permitted" ? Forbidden() : refusedFor;
        }

        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await LockProfessionalsAsync([entry.ProfessionalId, input.ProfessionalId], ct); // see CreateAsync
        var (data, problems) = await ValidateAsync(input, entry, actor, ct);
        if (problems.Count > 0)
        {
            return Outcome<TimeEntryView>.Invalid(problems);
        }

        var rejected = entry.ApprovalStatus == ApprovalStatus.Rejected;
        var recordBefore = RecordOf(entry);
        var clearedProductive = entry.Update(data!, actor.Login, clock.Now);
        if (clearedProductive is not null)
        {
            // The Worked Time went below a set Productive Time, which follows it again (prebill-review.md §3.11): a history row.
            db.TimeEntryApprovalChanges.Add(TimeEntryApprovalChange.OfBilling(entry.Id, "productive-time", entry.ApprovalStatus,
                [new FieldChange("productiveMinutes", clearedProductive, null)], null, actor.Login, clock.Now));
        }

        if (RecordOf(entry) != recordBefore && entry.ResetBillingReview())
        {
            // The record changed (anything but the internal note): the billing reviewer saw other facts (ADR-0053 §4).
            db.TimeEntryApprovalChanges.Add(TimeEntryApprovalChange.OfBilling(entry.Id, "review-reset", entry.ApprovalStatus, null, null, actor.Login, clock.Now));
        }

        if (rejected)
        {
            // Saving a Rejected entry sends it back to its reviewer (ADR-0042 §5; LegalDesk 12 TimesheetViewsController.cs:239-260).
            entry.Resubmit(input.Response, clock.Now);
            db.TimeEntryApprovalChanges.Add(TimeEntryApprovalChange.Of(entry.Id, "resubmit", entry.ApprovalStatus, null, entry.ApprovalResponse, actor.Login, clock.Now));
        }

        AuditPasses(entry.Id, "update", actor);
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
        await dataIssues.ResolveAsync(TimeExpenseDataIssues.TimeEntry, entry.Id,
            clearedProductive is null ? TimeExpenseDataIssues.TimeEntryRecordCodes : [.. TimeExpenseDataIssues.TimeEntryRecordCodes, .. TimeExpenseDataIssues.TimeEntryProductiveCodes],
            actor.Login, ct);
        await ChangedAsync(h => h.UpdatedAsync(entry, before.WorkedOn, ct), entry.Id); // Shared Entries follow their source (spec §3.10)

        return Outcome<TimeEntryView>.Ok(Shown(await SavedViewAsync(entry, actor.Login, ct, before), await BillingVisibilityAsync(actor, ct)));
    }

    /// <summary>
    /// The record a billing reviewer saw (ADR-0053 §4): everything but the internal note; a change of any of these sends a
    /// Reviewed entry back to Pending.
    /// </summary>
    private static string RecordOf(TimeEntry e) =>
        $"{e.ProfessionalId}|{e.MatterId}|{e.ActivityTypeId}|{e.WorkedOn:yyyy-MM-dd}|{e.WorkedMinutes}|{e.Narrative}|{e.EbillingCodeSet}|{e.EbillingPhase}|{e.EbillingTask}|{e.EbillingActivity}";


    /// <summary>
    /// Deletes an entry that is not locked. Deleting is a physical removal, as in LegalDesk 12; billing will refuse it once the
    /// entry is on a pre-bill. A Matter with time entries blocked refuses deletes too (RN-137).
    /// </summary>
    public Task<Outcome<TimeEntryView>> DeleteAsync(Guid id, int? version, Actor actor, CancellationToken ct) => DeleteAsync(id, version, actor, ct, vacationId: null);

    private async Task<Outcome<TimeEntryView>> DeleteAsync(Guid id, int? version, Actor actor, CancellationToken ct, Guid? vacationId)
    {
        var entry = await db.TimeEntries.FirstOrDefaultAsync(e => e.Id == id, ct);
        if (entry is null || (vacationId is not null && entry.ScheduledVacationId != vacationId)
            || !(await MaySeeAsync(actor, entry.ProfessionalId, entry.WorkedOn, ct, entry.CreatedBy)
                || (vacationId is not null && await workGroups.CanAsync(actor.Login, WorkGroupRight.See, entry.ProfessionalId, WorkGroupPurpose.Vacation, entry.WorkedOn, ct))))
        {
            return Outcome<TimeEntryView>.Missing();
        }

        if (await RefusalAsync(actor, WorkGroupRight.Delete, entry.ProfessionalId, entry.WorkedOn, ct, vacation: vacationId is not null) is { } refused)
        {
            return refused;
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

        if (entry.Approved)
        {
            return Outcome<TimeEntryView>.Invalid("id", EntryApproved, EntryApprovedMessage);
        }

        if (await CutoffAsync(actor, [entry.ProfessionalId], ct) is { } cutoff && cutoff.Check(entry.ProfessionalId, entry.WorkedOn) is var (closed, found) && closed is not null)
        {
            var pass = found;
            if (pass is null && cutoff.InGrace(entry))
            {
                // The Grace Window is the worker's (or whoever records for them), never the reviewer's who rejected it.
                if (IsRejecter(entry, actor))
                {
                    return Outcome<TimeEntryView>.Invalid([GraceNotForReviewer()]);
                }

                pass = CutoffCheck.GracePass;
            }

            if (pass is null)
            {
                return Outcome<TimeEntryView>.Invalid([ClosedProblem(closed, cutoff.Calendars.Tenant, stored: true)]);
            }

            _passes.Add(pass);
        }

        var matter = (await matters.GetAsync([entry.MatterId], ct)).GetValueOrDefault(entry.MatterId);
        if (matter?.TimeEntriesBlocked == true)
        {
            return Outcome<TimeEntryView>.Invalid("matterId", "matter-time-entries-blocked", "Time entries are blocked on this Matter.");
        }

        var view = (await ViewsAsync([entry], ct))[0];
        db.TimeEntries.Remove(entry);
        if (vacationId is { } fromVacation
            && await db.ScheduledVacationDays.FirstOrDefaultAsync(d => d.VacationId == fromVacation && d.Day == entry.WorkedOn, ct) is { } made)
        {
            db.ScheduledVacationDays.Remove(made); // the vacation took the day back: extending it again remakes it
        }

        AuditPasses(entry.Id, "delete", actor);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Outcome<TimeEntryView>.Conflict();
        }

        await dataIssues.ResolveAsync(TimeExpenseDataIssues.TimeEntry, entry.Id, null, actor.Login, ct);
        await ChangedAsync(h => h.DeletedAsync(entry.Id, ct), entry.Id);

        if (entry.Billable && entry.BillingStatus == BillingStatus.Unbilled)
        {
            await WorkRemovedAsync(entry.MatterId, entry.WorkedOn, actor.Login, ct);
        }

        return Outcome<TimeEntryView>.Ok(Shown(view, await BillingVisibilityAsync(actor, ct)));
    }

    /// <summary>How far back Narrative Suggestions look, and how many they offer (docs/specs/timesheet-productivity.md §3.5).</summary>
    public const int SuggestionDays = 180;
    public const int MaxSuggestions = 10;

    /// <summary>
    /// Narrative Suggestions (glossary): the distinct narratives <paramref name="professionalId"/> wrote on the Matter in the last
    /// 180 days, newest first (at most 10), and the Activity Type's Default Narrative. Only the Professional's own narratives,
    /// never colleagues' (LegalDesk 12 offered anyone's on the Matter, TimesheetViewsController.cs:107-137). Empty for a
    /// Professional the actor may not record for, and only the days they may see. Reads at most 200 rows on <c>(professional_id, worked_on)</c>.
    /// </summary>
    public async Task<NarrativeSuggestions> SuggestionsAsync(Guid? professionalId, Guid? matterId, Guid? activityTypeId, Actor actor, CancellationToken ct)
    {
        var today = clock.Today;
        var defaultNarrative = activityTypeId is { } typeId
            ? await db.ActivityTypes.AsNoTracking().Where(t => t.Id == typeId && t.Active).Select(t => t.DefaultNarrative).FirstOrDefaultAsync(ct)
            : null;
        var who = professionalId ?? await OwnProfessionalIdAsync(actor, ct);
        // Suggestions are for recording: only for a Professional the actor may record for today.
        if (who is not { } pid || matterId is not { } mid
            || !(actor.Can(Permissions.TimeEntriesRecord) || actor.Can(Permissions.TimeEntriesRecordForOthers))
            || await RefusalAsync(actor, WorkGroupRight.Record, pid, today, ct) is not null)
        {
            return new NarrativeSuggestions([], defaultNarrative);
        }

        var from = today.AddDays(-SuggestionDays);
        var recent = await db.TimeEntries.AsNoTracking()
            .Where(e => e.ProfessionalId == pid && e.WorkedOn >= from && e.MatterId == mid && e.Narrative != null)
            .OrderByDescending(e => e.WorkedOn).ThenByDescending(e => e.CreatedAt)
            .Select(e => new { e.WorkedOn, e.Narrative }).Take(200).ToListAsync(ct);
        // Only the days the actor may see (a Leader's membership covers some days only); one check per distinct day, from the
        // directory's per-request cache.
        var visible = new Dictionary<DateOnly, bool>();
        var items = new List<string>();
        foreach (var row in recent)
        {
            if (!visible.TryGetValue(row.WorkedOn, out var sees))
            {
                visible[row.WorkedOn] = sees = await MaySeeAsync(actor, pid, row.WorkedOn, ct);
            }

            var text = row.Narrative!.Trim();
            if (sees && text.Length > 0 && !items.Contains(text, StringComparer.Ordinal))
            {
                items.Add(text);
                if (items.Count == MaxSuggestions)
                {
                    break;
                }
            }
        }

        return new NarrativeSuggestions(items, defaultNarrative);
    }

    /// <summary>
    /// A new entry with the same Professional, Matter, Activity Type, time, narrative, note and billable flag, on
    /// <paramref name="workedOn"/> (default today), with every rule of a new entry (LegalDesk 12 "Replicar").
    /// </summary>
    public async Task<Outcome<TimeEntryView>> DuplicateAsync(Guid id, DateOnly? workedOn, Actor actor, CancellationToken ct)
    {
        var source = await SourceAsync(id, actor, ct);
        return source is null ? Outcome<TimeEntryView>.Missing() : await CopyAsync(source, workedOn ?? clock.Today, actor, ct);
    }

    /// <summary>An entry the actor may see, to copy from; null otherwise (404 either way).</summary>
    internal async Task<TimeEntry?> SourceAsync(Guid id, Actor actor, CancellationToken ct)
    {
        var source = await db.TimeEntries.AsNoTracking().FirstOrDefaultAsync(e => e.Id == id, ct);
        return source is not null && await MaySeeAsync(actor, source.ProfessionalId, source.WorkedOn, ct, source.CreatedBy) ? source : null;
    }

    /// <summary>
    /// The entries of a Professional on a day range (a week) that the actor may see, oldest first, at most <paramref name="limit"/> + 1
    /// (the caller refuses more than the limit). Seeing is checked per day, as Work Group memberships cover day ranges.
    /// </summary>
    internal async Task<IReadOnlyList<TimeEntry>> SourcesAsync(Guid professionalId, DateOnly from, DateOnly to, int limit, Actor actor, CancellationToken ct)
    {
        var entries = await db.TimeEntries.AsNoTracking().Where(e => e.ProfessionalId == professionalId && e.WorkedOn >= from && e.WorkedOn <= to)
            .OrderBy(e => e.WorkedOn).ThenBy(e => e.CreatedAt).ThenBy(e => e.Id).Take(limit + 1).ToListAsync(ct);
        var seenDays = new Dictionary<DateOnly, bool>();
        var seen = new List<TimeEntry>(entries.Count);
        foreach (var e in entries)
        {
            if (!seenDays.TryGetValue(e.WorkedOn, out var sees))
            {
                seenDays[e.WorkedOn] = sees = await MaySeeAsync(actor, professionalId, e.WorkedOn, ct);
            }

            // Entries the actor recorded for others are theirs to see with record-for-others (ADR-0036 §11): no query per entry.
            if (sees || (e.CreatedBy == actor.Login && TimeEntryScope.SeesRecorded(actor.Permissions)))
            {
                seen.Add(e);
            }
        }

        return seen;
    }

    /// <summary>
    /// A copy of <paramref name="source"/> on another Matter (copy to Matters, docs/specs/timesheet-productivity.md §3.4): its day,
    /// Activity Type, note and billable flag; the time and narrative given or the source's; the e-billing codes given. Quiet (ids only).
    /// </summary>
    internal Task<Outcome<TimeEntryView>> CopyToMatterAsync(
        TimeEntry source, Guid matterId, int? minutes, string? narrative, EbillingInput? ebilling, Actor actor, CancellationToken ct, string? copyKey = null) =>
        CreateAsync(new TimeEntryInput(source.ProfessionalId, matterId, source.ActivityTypeId, source.WorkedOn,
            minutes ?? source.WorkedMinutes, string.IsNullOrWhiteSpace(narrative) ? source.Narrative : narrative, source.Note, source.Billable, Ebilling: ebilling),
            actor, billableCopied: true, ct, copiedFrom: source.Id, quiet: true, copyKey: copyKey);

    /// <summary>
    /// A new entry with <paramref name="source"/>'s Professional, Matter, Activity Type, time, narrative, note, billable flag and
    /// e-billing codes on <paramref name="workedOn"/>, under every rule of a new entry, marked as its copy. Billed-as, Billable
    /// Time and every review start fresh, as LegalDesk 12's copy resets them (TimesheetViewsController.cs:593-603).
    /// </summary>
    /// <param name="quiet">In a batch: answers the new id only (<see cref="IdOnly"/>).</param>
    /// <param name="copyKey">In a batch sent with an Idempotency-Key: this copy's <see cref="CopyRequestKey"/>.</param>
    internal Task<Outcome<TimeEntryView>> CopyAsync(TimeEntry source, DateOnly workedOn, Actor actor, CancellationToken ct, bool quiet = false, string? copyKey = null) =>
        CreateAsync(new TimeEntryInput(source.ProfessionalId, source.MatterId, source.ActivityTypeId, workedOn,
            source.WorkedMinutes, source.Narrative, source.Note, source.Billable, Ebilling: EbillingInput.Of(source.Ebilling)), actor, billableCopied: true, ct,
            copiedFrom: source.Id, quiet: quiet, copyKey: copyKey);

    /// <summary>
    /// One entry of a Scheduled Vacation (docs/specs/timesheet-productivity.md §3.9), under every rule of a new entry; ids only.
    /// A Leader of a Work Group with the vacation purpose and <c>time-entries.edit-team</c> may record it (only this path: the
    /// vacation purpose gives no right over other time). Under the Professional's lock, a day that already has time on
    /// <paramref name="internalClientId"/> (the Complementary Time Client) is refused <c>already-recorded</c>, as LegalDesk 12 skipped it.
    /// The billable flag is <paramref name="input"/>'s, as the vacation sets it (not billable, "Effect").
    /// </summary>
    internal Task<Outcome<TimeEntryView>> CreateForVacationAsync(TimeEntryInput input, Guid vacationId, Guid? internalClientId, Actor actor, CancellationToken ct) =>
        CreateAsync(input, actor, billableCopied: true, ct, quiet: true, vacationId: vacationId, vacationClientId: internalClientId);

    /// <summary>
    /// Deletes an entry of the vacation <paramref name="vacationId"/> (its dates changed or it was canceled): the rules of
    /// <see cref="DeleteAsync(Guid, int?, Actor, CancellationToken)"/>, with the vacation purpose's Leaders allowed as in
    /// <see cref="CreateForVacationAsync"/>. Another entry is not found.
    /// </summary>
    internal Task<Outcome<TimeEntryView>> DeleteForVacationAsync(Guid id, int version, Guid vacationId, Actor actor, CancellationToken ct) =>
        DeleteAsync(id, version, actor, ct, vacationId);

    /// <summary>Whether the actor sees <paramref name="professionalId"/>'s time on <paramref name="day"/> (for views built elsewhere).</summary>
    internal Task<bool> SeesAsync(Actor actor, Guid professionalId, DateOnly day, CancellationToken ct) => MaySeeAsync(actor, professionalId, day, ct);

    private async Task<(TimeEntryData? Data, List<FieldProblem> Problems)> ValidateAsync(
        TimeEntryInput input, TimeEntry? existing, Actor actor, CancellationToken ct, bool billableCopied = false)
    {
        var problems = new List<FieldProblem>();
        var policy = await TimeEntryPolicy.ReadAsync(settings, ct);
        if (existing?.Locked == true)
        {
            problems.Add(new("id", "entry-locked", "This time entry is billed, written off, reviewed or on a pre-bill, and can't be changed."));
            return (null, problems);
        }

        if (existing?.Approved == true)
        {
            problems.Add(new("id", EntryApproved, EntryApprovedMessage));
            return (null, problems);
        }

        // The Professional: active (any end date stops new or changed time, LancamentoProfissionalInativo.cs:28-43).
        var professional = input.ProfessionalId is { } pid
            ? await Memo($"professional:{pid}", () => db.Professionals.AsNoTracking().FirstOrDefaultAsync(p => p.Id == pid, ct))
            : null;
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

        // The Matter (ADR-0031 §4): blocked refuses (CasoBloqueado.cs:26-72); closed refuses days after its close date
        // (CasoEncerrado.cs:41-48, tolerance QTD_DIAS_ENCERRAMENTO_CASO default 0), unless the User's Active Profile grants the
        // exemption time-entries.closed-matter (LegalDesk 12 switched CasoEncerrado off per profile, SIS_PERFIL_RULE; ADR-0036).
        var matterIds = new[] { input.MatterId, existing?.MatterId }.OfType<Guid>().Distinct().ToList();
        var found = await Memo($"matters:{string.Join(',', matterIds)}", () => matters.GetAsync(matterIds, ct));
        var matter = input.MatterId is { } mid ? found.GetValueOrDefault(mid) : null;
        if (matter is null)
        {
            problems.Add(new("matterId", "required", "Choose the Matter."));
        }
        else if (matter.TimeEntriesBlocked)
        {
            problems.Add(new("matterId", "matter-time-entries-blocked", "Time entries are blocked on this Matter."));
        }
        else if (matter.Closed && workedOn is { } day && matter.ClosedOn is { } closedOn && day > closedOn // no close date: accepted, as in the legacy
            && !actor.Can(Permissions.TimeEntriesClosedMatter))
        {
            problems.Add(new("matterId", "matter-closed", "This Matter is closed: it accepts time only up to its close date."));
        }

        // The Cut-off (ADR-0042 §3): the new day, and on an edit the stored day too, must be open: an entry can't be moved out
        // of, or into, a closed period. Profiles with time-entries.closed-period are exempt (ADR-0036); a Cut-off Unlock reopens
        // a Professional's days; a Reclassification Window lets a closed entry change Matter, Activity Type, Narrative, note and
        // billable flag only (ADR-0042 §4).
        _passes.Clear();
        if (await CutoffAsync(actor, [existing?.ProfessionalId, input.ProfessionalId], ct) is { } cutoff)
        {
            var storedClosed = false;
            if (existing is not null && cutoff.Check(existing.ProfessionalId, existing.WorkedOn) is var (stored, storedPass) && stored is not null)
            {
                storedClosed = true;
                var clientId = found.GetValueOrDefault(existing.MatterId)?.ClientId ?? Guid.Empty;
                var window = ReclassifiesOnly(existing, input)
                    ? cutoff.Windows.FirstOrDefault(w => w.Covers(actor.Login, existing.ProfessionalId, existing.WorkedOn, existing.MatterId, clientId, cutoff.Now))
                    : null;
                // A Rejected entry's Grace Window opens its own day (ADR-0042 §4): any change that keeps its Professional and day,
                // so it never moves the entry out of the closed period; never for the reviewer who rejected it.
                FieldProblem? graceRefusal = null;
                var pass = storedPass;
                if (pass is null && cutoff.InGrace(existing))
                {
                    if (IsRejecter(existing, actor))
                    {
                        graceRefusal = GraceNotForReviewer();
                    }
                    else if (input.ProfessionalId == existing.ProfessionalId && input.WorkedOn == existing.WorkedOn)
                    {
                        pass = CutoffCheck.GracePass;
                    }
                }

                pass ??= window is null ? null : new CutoffPass(CutoffBypass.ReclassificationWindow, window.Id, null, window.Reason);
                if (pass is null)
                {
                    problems.Add(graceRefusal ?? ClosedProblem(stored, cutoff.Calendars.Tenant, stored: true));
                }
                else
                {
                    _passes.Add(pass);
                }
            }

            if (problems.All(p => p.Code != "period-closed") && workedOn is { } newDay && input.ProfessionalId is { } worker
                && (existing is null || worker != existing.ProfessionalId || newDay != existing.WorkedOn || !storedClosed)
                && cutoff.Check(worker, newDay) is var (closed, newPass) && closed is not null)
            {
                if (newPass is null)
                {
                    problems.Add(ClosedProblem(closed, cutoff.Calendars.Tenant, stored: false));
                }
                else if (!_passes.Contains(newPass))
                {
                    _passes.Add(newPass);
                }
            }
        }

        // No future day, except on the Complementary Time Client's Matters (TimesheetFuturo.cs:55-72, CLIENTE_TEMPOCOMP).
        if (workedOn > clock.Today && !(matter is not null && policy.AcceptsFutureDays(matter.ClientId)))
        {
            problems.Add(new("workedOn", "future-date", "Time can't be recorded for a future day."));
        }

        if (existing is not null && existing.MatterId != input.MatterId && found.GetValueOrDefault(existing.MatterId)?.TimeEntriesBlocked == true)
        {
            problems.Add(new("matterId", "matter-time-entries-blocked", "Time entries are blocked on the entry's current Matter: it can't be moved."));
        }

        var activity = input.ActivityTypeId is { } aid
            ? await Memo($"activity:{aid}", () => db.ActivityTypes.AsNoTracking().FirstOrDefaultAsync(a => a.Id == aid, ct))
            : null;
        if (activity is null)
        {
            problems.Add(new("activityTypeId", "required", "Choose the Activity Type."));
        }
        else if (!activity.Active)
        {
            problems.Add(new("activityTypeId", "activity-type-inactive", "This Activity Type is inactive and can't be used."));
        }

        // Unchanged time keeps its value: a migrated entry's legacy minutes are not re-rounded by an edit of another field (ADR-0034 §3).
        var minutes = existing is not null && input.Minutes == existing.WorkedMinutes ? existing.WorkedMinutes : policy.RoundUp(input.Minutes ?? 0);
        if (input.Minutes is not > 0 || minutes > TimeEntryRules.MinutesPerDay)
        {
            problems.Add(new("minutes", "invalid-duration", "Enter a time worked of more than zero and at most 24 hours."));
        }
        else if (professional is not null && workedOn is { } date && AddsTimeToDay(existing, professional.Id, date, minutes))
        {
            // Every other entry of the Professional's calendar day, the edited one excluded (ADR-0034 §5).
            var excluded = existing?.Id ?? Guid.Empty;
            var recorded = await db.TimeEntries.AsNoTracking()
                .Where(e => e.ProfessionalId == professional.Id && e.WorkedOn == date && e.Id != excluded).SumAsync(e => e.WorkedMinutes, ct);

            // At most 24 hours per Professional per calendar day (RN-187, Timesheet24Horas.cs:34-43; the legacy compares instants).
            if (recorded + minutes > TimeEntryRules.MinutesPerDay)
            {
                problems.Add(new("minutes", "day-over-24h", $"This day would have more than 24 hours for this Professional ({recorded} minutes already recorded)."));
            }
            else if (await DailyLimitOfAsync(professional, date, ct) is { } limit && recorded + minutes > limit.Minutes && !IsExemptFromDailyHourLimit(actor))
            {
                // The Category's Daily Hour Limit, in the Category of the entry's month (ADR-0044; LegalDesk 12 TimesheetEstagiario
                // reads the Professional's current Category instead, which misclassifies past months).
                problems.Add(new("minutes", "over-daily-hour-limit",
                    $"Professionals of the Category {limit.CategoryCode} record at most {limit.Minutes} minutes a day ({recorded} minutes already recorded on this day)."));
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

        // The billable flag and the billed-as Professional change only through billing actions (ADR-0053 §7): a new entry is
        // billable and billed as its worker, an edit keeps them, a Duplicate copies its source's flag.
        var billable = existing?.Billable ?? (billableCopied ? input.Billable ?? TimeEntryRules.DefaultBillable : TimeEntryRules.DefaultBillable);
        if (!billableCopied && input.Billable is { } askedBillable && askedBillable != billable)
        {
            problems.Add(new("billable", BillableOnReview, "Whether time is billable is decided on Revisão por caso, not on the timesheet."));
        }

        var billedAsNow = existing is null || existing.BilledAsProfessionalId == existing.ProfessionalId ? input.ProfessionalId : existing.BilledAsProfessionalId;
        if (input.BilledAsProfessionalId is { } askedBilledAs && askedBilledAs != billedAsNow)
        {
            problems.Add(new("billedAsProfessionalId", BilledAsOnReview, "Who time is billed as is changed on Revisão por caso, not on the timesheet."));
        }

        // E-billing codes against the Matter's effective Profile (ADR-0037 §5); not sent on an edit keeps the stored ones.
        var ebilling = matter is null ? null
            : await ebillingCheck.CheckAsync(matter.Id, input.Ebilling ?? (existing is null ? null : EbillingInput.Of(existing.Ebilling)), problems, ct);

        return problems.Count > 0
            ? (null, problems)
            : (new TimeEntryData(professional!.Id, matter!.Id, activity!.Id, workedOn!.Value, minutes, narrative, input.Note, billable, ebilling), problems);
    }

    /// <summary>
    /// Whether a save can make the day's total grow: a new entry, a moved one (another Professional or day) or a longer one. An
    /// edit that adds no time (a narrative fixed on a migrated day already over a limit) isn't refused by the daily checks.
    /// </summary>
    private static bool AddsTimeToDay(TimeEntry? existing, Guid professionalId, DateOnly day, int minutes) =>
        existing is null || existing.ProfessionalId != professionalId || existing.WorkedOn != day || minutes > existing.WorkedMinutes;

    /// <summary>The Daily Hour Limit of the Category in the Professional Period of <paramref name="day"/>'s month, if it has one.</summary>
    private async Task<(int Minutes, string CategoryCode)?> DailyLimitOfAsync(Professional professional, DateOnly day, CancellationToken ct)
    {
        var categoryId = professional.PeriodFor(day).CategoryId;
        return await Memo<(int Minutes, string CategoryCode)?>($"category:{categoryId}", async () =>
        {
            var category = await db.Categories.AsNoTracking().Where(c => c.Id == categoryId).Select(c => new { c.Code, c.DailyLimitMinutes }).FirstOrDefaultAsync(ct);
            return category?.DailyLimitMinutes is { } minutes ? (minutes, category.Code) : null;
        });
    }

    /// <summary>
    /// Whether <paramref name="actor"/> may record past the Daily Hour Limit: their Active Profile grants the exemption
    /// <c>time-entries.over-daily-cap</c> (ADR-0036; LegalDesk 12 switched <c>TimesheetEstagiario</c> off per profile). The 24-hour
    /// day has no exemption.
    /// </summary>
    private static bool IsExemptFromDailyHourLimit(Actor actor) => actor.Can(Permissions.TimeEntriesOverDailyCap);

    /// <summary>
    /// Locks the Professionals' rows until the transaction ends, in id order so two saves never wait on each other in a cycle.
    /// A no-op UPDATE takes the row lock the same way on PostgreSQL and Oracle (SELECT … FOR UPDATE can't be run portably
    /// through EF here). Unknown ids lock nothing; validation reports them.
    /// </summary>
    /// <summary>Whether the Professional already has time on the day on a Matter of <paramref name="clientId"/> (read under their lock).</summary>
    private async Task<bool> OnInternalClientAsync(TimeEntryInput input, Guid clientId, CancellationToken ct)
    {
        var onDay = await db.TimeEntries.AsNoTracking().Where(e => e.ProfessionalId == input.ProfessionalId && e.WorkedOn == input.WorkedOn)
            .Select(e => e.MatterId).Distinct().ToListAsync(ct);
        if (onDay.Count == 0)
        {
            return false;
        }

        var found = await matters.GetAsync(onDay, ct);
        return onDay.Any(m => found.GetValueOrDefault(m)?.ClientId == clientId);
    }

    private async Task LockProfessionalsAsync(IEnumerable<Guid?> ids, CancellationToken ct)
    {
        foreach (var id in ids.OfType<Guid>().Distinct().Order())
        {
            await db.Database.ExecuteSqlAsync($"UPDATE professional SET open_data_issues = open_data_issues WHERE id = {id}", ct);
        }
    }

    /// <summary>
    /// The Cut-off in force, with every calendar, the Professional Periods of <paramref name="professionalIds"/> (whose Office
    /// gives each day its calendar, ADR-0054 §4), now, the Unlocks and Windows in force, and whether the actor's Active Profile
    /// grants <c>time-entries.closed-period</c>; null when no period kind is on.
    /// </summary>
    private Task<CutoffCheck?> CutoffAsync(Actor actor, IEnumerable<Guid?> professionalIds, CancellationToken ct)
    {
        var ids = professionalIds.OfType<Guid>().Distinct().Order().ToList();
        return Memo($"cutoff:{string.Join(',', ids)}", () => ReadCutoffAsync(actor, ids, ct));
    }

    private async Task<CutoffCheck?> ReadCutoffAsync(Actor actor, List<Guid> ids, CancellationToken ct)
    {
        var rules = await CutoffPolicy.ReadAsync(settings, ct);
        if (rules.Count == 0)
        {
            return null;
        }

        var now = clock.Now;
        var unlocks = await db.CutoffUnlocks.AsNoTracking().Where(u => u.EndedAt == null && u.Until > now).ToListAsync(ct);
        var windows = await db.ReclassificationWindows.AsNoTracking().Where(w => w.EndedAt == null && w.Until > now).ToListAsync(ct);
        var professionals = await db.Professionals.AsNoTracking().Where(p => ids.Contains(p.Id)).ToDictionaryAsync(p => p.Id, ct);
        return new CutoffCheck(rules, await businessDays.GetAllAsync(ct), professionals, now, unlocks, windows, actor.Can(Permissions.TimeEntriesClosedPeriod),
            await GraceWindow.DaysAsync(settings, ct));
    }

    /// <summary>Records every way through a closed period this save used, with the entry, the action, who and when.</summary>
    private void AuditPasses(Guid entryId, string action, Actor actor)
    {
        foreach (var pass in _passes)
        {
            db.TimeEntryCutoffUses.Add(TimeEntryCutoffUse.Of(entryId, action, pass.Bypass, pass.ExceptionId, pass.Permission, pass.Reason, actor.Login, clock.Now));
        }

        _passes.Clear();
    }

    /// <summary>
    /// A change a Reclassification Window allows: the same Professional, day, minutes and billed-as Professional; only the
    /// Matter, Activity Type, Narrative, internal note and billable flag may differ (ADR-0042 §4).
    /// </summary>
    private static bool ReclassifiesOnly(TimeEntry existing, TimeEntryInput input) =>
        input.ProfessionalId == existing.ProfessionalId && input.WorkedOn == existing.WorkedOn && input.Minutes == existing.WorkedMinutes;

    private static FieldProblem ClosedProblem(CutoffPeriod period, BusinessCalendar calendar, bool stored)
    {
        var closedAt = TimeZoneInfo.ConvertTime(period.ClosesAt, calendar.TimeZone);
        var which = stored ? "This entry's day is" : "This day is";
        var iso = System.Globalization.CultureInfo.InvariantCulture;
        return new("workedOn", "period-closed",
            $"{which} in a closed period ({period.From:yyyy-MM-dd} to {period.To:yyyy-MM-dd}, closed on {closedAt:yyyy-MM-dd HH:mm}).",
            new Dictionary<string, string>
            {
                ["from"] = period.From.ToString("yyyy-MM-dd", iso),
                ["to"] = period.To.ToString("yyyy-MM-dd", iso),
                ["closedAt"] = closedAt.ToString("yyyy-MM-dd'T'HH:mm:sszzz", iso),
            });
    }

    /// <summary>
    /// The Cut-off's status for the Timesheet: the last closed day and period, the next close, and whether the actor is exempt,
    /// on the calendar of the Office this month of the asked Professional (one the actor may see) or the actor's own (ADR-0054 §4), or the Tenant calendar when they have
    /// none; the Office is named.
    /// </summary>
    public async Task<CutoffStatus> CutoffStatusAsync(Actor actor, Guid? professionalId, CancellationToken ct)
    {
        var rules = await CutoffPolicy.ReadAsync(settings, ct);
        var calendars = await businessDays.GetAllAsync(ct);
        var now = clock.Now;
        var me = await OwnProfessionalIdAsync(actor, ct);
        // Another Professional's calendar only when the User may see their time today or records for others (the secretary
        // recording for a partner sees the partner's closes and unlocks, access-by-permission §3.4); otherwise the User's own.
        var recordsFor = actor.Can(Permissions.TimeEntriesRecordForOthers);
        var asked = professionalId is { } pid && pid != me && (recordsFor || await MaySeeAsync(actor, pid, calendars.Tenant.DayOf(now), ct)) ? pid : me;
        var professional = asked is { } askedId ? await db.Professionals.AsNoTracking().FirstOrDefaultAsync(p => p.Id == askedId, ct) : null;
        var officeId = professional?.PeriodFor(calendars.Tenant.DayOf(now)).OfficeId;
        var calendar = calendars.For(officeId);
        var officeName = officeId is { } oid ? calendars.Names.GetValueOrDefault(oid) : null;
        var own = SeesAll(actor) ? null : me;
        var team = SeesAll(actor) ? null : await directory.AuthorityAsync(actor.Login, WorkGroupPurpose.TimeEntries, ct);
        var unlocks = await db.CutoffUnlocks.AsNoTracking().Where(u => u.EndedAt == null && u.Until > now)
            .Select(u => new CutoffUnlockRef(u.ProfessionalId, u.From, u.To, u.Until)).ToListAsync(ct);
        if (!SeesAll(actor))
        {
            // The User's own, and their team's where they see some of the unlocked days (ADR-0043 amendment).
            // With record-for-others, also the asked Professional's: the form checks the closed days of whoever it records for.
            unlocks = unlocks.Where(u => u.ProfessionalId == own || (recordsFor && asked is not null && u.ProfessionalId == asked)
                || team!.Periods.GetValueOrDefault(u.ProfessionalId)?.Any(p => p.From <= u.To && (p.To is null || u.From < p.To)) == true).ToList();
        }

        var windows = await db.ReclassificationWindows.AsNoTracking().Where(w => w.EndedAt == null && w.Until > now).ToListAsync(ct);
        var login = actor.Login.Trim().ToLowerInvariant();
        return new CutoffStatus(rules.Count > 0, actor.Can(Permissions.TimeEntriesClosedPeriod), CutoffRules.ClosedThrough(rules, now, calendar),
            CutoffRules.LastClosedPeriod(rules, now, calendar), CutoffRules.NextClose(rules, now, calendar), rules.Select(r => r.Kind).ToList(),
            unlocks, windows.Any(w => w.AppliesTo(login)), officeName is null ? null : officeId, officeName);
    }

    /// <summary>Whether the actor is the reviewer who rejected the entry (ADR-0042 §5 amendment: the Grace Window isn't theirs).</summary>
    private static bool IsRejecter(TimeEntry entry, Actor actor) =>
        entry.RejectedBy is { } by && string.Equals(by, actor.Login, StringComparison.OrdinalIgnoreCase);

    private static FieldProblem GraceNotForReviewer() =>
        new("workedOn", "grace-not-for-reviewer",
            "This entry's day is closed. The time to fix a rejected entry is its timekeeper's, not the reviewer's who rejected it.");

    private const string EntryApproved = "entry-approved";
    private const string EntryApprovedMessage = "This time entry is approved and can't be changed or deleted. Ask its reviewer to undo the approval.";
    private const string BillableOnReview = "billable-on-review";
    private const string BilledAsOnReview = "billed-as-on-review";

    /// <summary>
    /// Why the actor may not do <paramref name="right"/> (record, change, delete) with <paramref name="professionalId"/>'s time,
    /// or null when they may: <c>time-entries.record-for-others</c> for anyone; with <c>time-entries.record</c>, their own
    /// Professional, and, with <c>time-entries.edit-team</c> too, their team's through Work Groups with the time-entries purpose
    /// and that right (ADR-0043, amendment 2026-12-01: leading is scope, the Permission is authority). A Leader without
    /// <c>edit-team</c> is told <c>team-edit-not-permitted</c>; one who sees the time but lacks the group's right
    /// <c>not-your-professional</c>; anyone else <c>time-entries-not-permitted</c>.
    /// </summary>
    /// <param name="vacation">
    /// An entry of a Scheduled Vacation (docs/specs/timesheet-productivity.md §3.9): a Work Group with the vacation purpose and that
    /// right counts as the time-entries purpose does, still with <c>edit-team</c>. Only the vacation paths pass it.
    /// </param>
    private async Task<Outcome<TimeEntryView>?> RefusalAsync(Actor actor, WorkGroupRight right, Guid professionalId, DateOnly? day, CancellationToken ct, bool vacation = false)
    {
        if (actor.Can(Permissions.TimeEntriesRecordForOthers))
        {
            return null;
        }

        if (!actor.Can(Permissions.TimeEntriesRecord))
        {
            return NotPermitted();
        }

        if (await OwnProfessionalIdAsync(actor, ct) == professionalId)
        {
            return null; // own time
        }

        if (await workGroups.CanAsync(actor.Login, right, professionalId, WorkGroupPurpose.TimeEntries, day, ct)
            || (vacation && await workGroups.CanAsync(actor.Login, right, professionalId, WorkGroupPurpose.Vacation, day, ct)))
        {
            return actor.Can(Permissions.TimeEntriesEditTeam) ? null : TeamEditNotPermitted(); // the team's with that right
        }

        return right == WorkGroupRight.Record || await workGroups.CanAsync(actor.Login, WorkGroupRight.See, professionalId, WorkGroupPurpose.TimeEntries, day, ct)
            ? Forbidden()
            : NotPermitted();
    }

    /// <summary>
    /// Whether the actor may record time for <paramref name="professionalId"/> on <paramref name="day"/> (own Professional,
    /// <c>record-for-others</c> or a Work Group's record right): the check a Timer makes before it is saved as an entry.
    /// </summary>
    internal async Task<bool> MayRecordForAsync(Actor actor, Guid professionalId, DateOnly day, CancellationToken ct) =>
        (actor.Can(Permissions.TimeEntriesRecord) || actor.Can(Permissions.TimeEntriesRecordForOthers))
        && await RefusalAsync(actor, WorkGroupRight.Record, professionalId, day, ct) is null;

    /// <summary>The User's own Professional (null when they are no Professional).</summary>
    internal Task<Guid?> OwnProfessionalAsync(Actor actor, CancellationToken ct) => OwnProfessionalIdAsync(actor, ct);

    /// <summary>Everyone's time is visible with <c>time-entries.view-all</c> or <c>time-entries.approve-any</c> (not <c>record-for-others</c>, ADR-0036 §11).</summary>
    private static bool SeesAll(Actor actor) => TimeEntryScope.SeesAll(actor.Permissions);

    /// <summary>The User's own Professional (null when they are no Professional).</summary>
    internal Task<Guid?> OwnProfessionalOfAsync(Actor actor, CancellationToken ct) => OwnProfessionalIdAsync(actor, ct);

    private async Task<bool> MaySeeAsync(Actor actor, Guid professionalId, DateOnly day, CancellationToken ct, string? createdBy = null) =>
        SeesAll(actor) || (createdBy is not null && createdBy == actor.Login && TimeEntryScope.SeesRecorded(actor.Permissions)) || await workGroups.CanAsync(actor.Login, WorkGroupRight.See, professionalId, WorkGroupPurpose.TimeEntries, day, ct);

    private Task<Guid?> OwnProfessionalIdAsync(Actor actor, CancellationToken ct) => TimeEntryScope.OwnProfessionalIdAsync(db, actor.Login, ct);

    private static Outcome<TimeEntryView> NotPermitted() =>
        new(default, [new("professionalId", "time-entries-not-permitted", "Your profile doesn't allow recording or changing this time.")], Forbidden: true);

    private static Outcome<TimeEntryView> TeamEditNotPermitted() =>
        new(default, [new("professionalId", "team-edit-not-permitted", "Your profile doesn't allow recording or changing your team's time. Ask a Tenant Admin for a profile that does.")], Forbidden: true);

    private static Outcome<TimeEntryView> Forbidden() =>
        new(default, [new("professionalId", "not-your-professional", "You can record time only for the Professional linked to your sign-in, or for your team as your Work Groups allow.")], Forbidden: true);

    /// <summary>Views for a billing reviewer of these entries' Matter: Billable Time always shown (their route is their right to see it).</summary>
    internal Task<IReadOnlyList<TimeEntryView>> ReviewerViewsAsync(IReadOnlyList<TimeEntry> entries, CancellationToken ct) => ViewsAsync(entries, ct);

    /// <summary>The entries as the screens show them (a page at most), with their Matters, Professionals and approval.</summary>
    public async Task<IReadOnlyList<TimeEntryView>> ViewsOfAsync(IReadOnlyList<TimeEntry> entries, Actor actor, CancellationToken ct) =>
        Shown(await ViewsAsync(entries, ct), await BillingVisibilityAsync(actor, ct));

    /// <summary>
    /// Whether the actor sees every billing detail (<c>time-entries.view-billing</c>, <see cref="BillingVisibility"/>): the one rule
    /// for totals, list filters and sorts, exports and the Dataset fields.
    /// </summary>
    public Task<bool> SeesBillableTimeAsync(Actor actor, CancellationToken _) => Task.FromResult(BillingVisibility.SeesAll(actor.Permissions));

    /// <summary>What of each entry's billing the actor sees (views): everything, their own Billable Time, or only the billable flag.</summary>
    public async Task<BillingVisibility> BillingVisibilityAsync(Actor actor, CancellationToken ct) =>
        BillingVisibility.Of(actor.Permissions,
            actor.Can(Permissions.TimeEntriesViewOwnBillableTime) && !BillingVisibility.SeesAll(actor.Permissions) ? await OwnProfessionalIdAsync(actor, ct) : null);

    /// <summary>
    /// A list request that filters or sorts by a billing detail from a User who doesn't see them: refused, never silently ignored
    /// (LegalDesk 12's sensitive fields do the same).
    /// </summary>
    public async Task<IReadOnlyList<ListProblem>> BillableFieldProblemsAsync(ListCriteria<TimeEntry> criteria, Actor actor, CancellationToken ct)
    {
        var used = criteria.Sort.Select(k => k.Field.Name).Concat(criteria.Conditions.Select(c => c.Field.Name)).Where(BillingFields.Contains).Distinct().ToList();
        return used.Count == 0 || await SeesBillableTimeAsync(actor, ct)
            ? []
            : [.. used.Select(f => new ListProblem(f, "field-not-permitted", "Your profile doesn't show how time is billed, so the list can't be filtered or sorted by it."))];
    }

    /// <summary>The list fields that are billing details (<c>time-entries.view-billing</c>); the plain billable flag isn't one.</summary>
    private static readonly HashSet<string> BillingFields = ["billableMinutes", "billingStatus", "reviewed", "onPreBill", "productiveMinutes", "deferredUntil"];

    private static TimeEntryView Shown(TimeEntryView view, BillingVisibility visibility) =>
        visibility.All ? view : view with
        {
            BillableMinutes = visibility.SeesBillableTimeOf(view.Professional.Id) ? view.BillableMinutes : null,
            BillableMinutesSet = visibility.SeesBillableTimeOf(view.Professional.Id) ? view.BillableMinutesSet : null,
            ProductiveMinutes = visibility.SeesBillableTimeOf(view.Professional.Id) ? view.ProductiveMinutes : null,
            ProductiveMinutesSet = visibility.SeesBillableTimeOf(view.Professional.Id) ? view.ProductiveMinutesSet : null,
            DeferredUntil = null,
            BilledAs = null,
            BillingStatus = null,
            Reviewed = null,
            OnPreBill = null,
        };

    private static IReadOnlyList<TimeEntryView> Shown(IReadOnlyList<TimeEntryView> views, BillingVisibility visibility) =>
        visibility.All ? views : [.. views.Select(v => Shown(v, visibility))];

    private async Task<IReadOnlyList<TimeEntryView>> ViewsAsync(IReadOnlyList<TimeEntry> entries, CancellationToken ct)
    {
        if (entries.Count == 0)
        {
            return [];
        }

        // The reasons of rejected (or resubmitted) entries only; the Grace Window from the cached calendar.
        var withReasons = entries.Where(e => e.ApprovalStatus == ApprovalStatus.Rejected || e.ResubmittedAt is not null).Select(e => e.Id).ToList();
        var reasons = withReasons.Count == 0
            ? []
            : await db.TimeEntryRejectionReasons.AsNoTracking().WhereIn(r => r.TimeEntryId, withReasons)
                .Join(db.RejectionReasons, l => l.RejectionReasonId, r => r.Id, (l, r) => new { l.TimeEntryId, r.Id, r.Name }).ToListAsync(ct);
        var reasonsOf = reasons.ToLookup(r => r.TimeEntryId, r => new RejectionReasonRef(r.Id, r.Name));
        var rejected = entries.Where(e => e.ApprovalStatus == ApprovalStatus.Rejected).Select(e => e.ProfessionalId).Distinct().ToList();
        var calendars = rejected.Count > 0 ? await businessDays.GetAllAsync(ct) : null;
        var workers = rejected.Count > 0 ? await db.Professionals.AsNoTracking().Where(p => rejected.Contains(p.Id)).ToDictionaryAsync(p => p.Id, ct) : new Dictionary<Guid, Professional>();
        var graceDays = calendars is null ? 0 : await GraceWindow.DaysAsync(settings, ct);
        // The Grace Window counts the worker's business days: the Office of the entry's month (ADR-0054 §5).
        BusinessCalendar GraceCalendar(TimeEntry e) => calendars!.For(workers.TryGetValue(e.ProfessionalId, out var w) ? w.PeriodFor(e.WorkedOn).OfficeId : null);
        ApprovalView Approval(TimeEntry e) => new(e.ApprovalStatus, e.ApprovedBy, e.ApprovedAt, e.RejectedBy, e.RejectedAt,
            reasonsOf[e.Id].OrderBy(r => r.Name, StringComparer.CurrentCulture).ToList(), e.RejectionNote, e.ResubmittedAt, e.ApprovalResponse,
            e.ApprovalStatus == ApprovalStatus.Rejected && e.RejectedAt is { } at ? GraceWindow.Ends(at, graceDays, GraceCalendar(e)) : null);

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
                    m?.Closed ?? false, m?.ClosedOn, m?.TimeEntriesBlocked ?? false, m?.Code ?? ""),
                new ActivityTypeRef(e.ActivityTypeId, types.GetValueOrDefault(e.ActivityTypeId)?.Name ?? ""),
                e.WorkedOn, e.WorkedMinutes, e.BillableMinutes, e.BillableMinutesSet is not null, e.Narrative, e.Note, e.Billable, e.BillingStatus, e.FixedFeeReviewed, e.OnPreBill, e.Locked, e.OpenDataIssues,
                e.CreatedBy, e.CreatedAt, e.UpdatedBy, e.UpdatedAt, Approval(e), Ebilling: e.Ebilling,
                BillingReview: new BillingReviewView(e.BillingReviewStatus, e.BillingReviewedBy, e.BillingReviewedAt), Copied: e.CopiedFromId is not null,
                ProductiveMinutes: e.ProductiveMinutes, ProductiveMinutesSet: e.ProductiveMinutesSet is not null, DeferredUntil: e.DeferredUntil);
        }).ToList();
    }
}

internal static class TimeEntryQueries
{
    /// <summary>Entries on any of these Matters (chunked for Oracle, <see cref="QueryableIn"/>).</summary>
    public static IQueryable<TimeEntry> WhereMatterIn(this IQueryable<TimeEntry> query, IReadOnlyCollection<Guid> matterIds) =>
        query.WhereIn(e => e.MatterId, matterIds);

    /// <summary>Entries of any of these Professionals (chunked for Oracle, <see cref="QueryableIn"/>).</summary>
    public static IQueryable<TimeEntry> WhereProfessionalIn(this IQueryable<TimeEntry> query, IReadOnlyCollection<Guid> professionalIds) =>
        query.WhereIn(e => e.ProfessionalId, professionalIds);
}

/// <summary>What the User sends; null fields are reported as required.</summary>
/// <remarks><see cref="Response"/>: the worker's response when saving a Rejected entry (it resubmits it).</remarks>
public sealed record TimeEntryInput(
    Guid? ProfessionalId, Guid? MatterId, Guid? ActivityTypeId, DateOnly? WorkedOn, int? Minutes, string? Narrative, string? Note, bool? Billable,
    Guid? BilledAsProfessionalId = null, string? Response = null, EbillingInput? Ebilling = null, bool OnReview = false);

public sealed record TimeEntryQuery(
    Guid? ProfessionalId, Guid? MatterId, Guid? ClientId, DateOnly? From, DateOnly? To, bool? WithIssues, string? After, int PageSize, bool? Team = null,
    bool Count = true);

/// <summary>Narrative Suggestions: the Professional's own recent narratives on a Matter, newest first, and the Activity Type's Default Narrative.</summary>
public sealed record NarrativeSuggestions(IReadOnlyList<string> Items, string? DefaultNarrative);

public sealed record ProfessionalRef(Guid Id, string Initials, string Name);

/// <summary><paramref name="Code"/>: the Matter Code (ADR-0049), how the Timesheet writes the Matter.</summary>
public sealed record MatterRef(
    Guid Id, string Number, string Title, Guid ClientId, string ClientCode, string ClientName, bool Closed, DateOnly? ClosedOn, bool TimeEntriesBlocked,
    string Code = "");

public sealed record ActivityTypeRef(Guid Id, string Name);

/// <summary>
/// A Time Entry as the screens show it. <paramref name="Minutes"/> is the Worked Time; <paramref name="BillableMinutes"/> the
/// Billable Time billing reads, which follows the Worked Time unless <paramref name="BillableMinutesSet"/> (ADR-0053 §1); both
/// null for a User who doesn't see Billable Time.
/// </summary>
public sealed record TimeEntryView(
    Guid Id, int Version, ProfessionalRef Professional, ProfessionalRef? BilledAs, MatterRef Matter, ActivityTypeRef ActivityType, DateOnly WorkedOn,
    int Minutes, int? BillableMinutes, bool? BillableMinutesSet, string? Narrative, string? Note, bool Billable, BillingStatus? BillingStatus, bool? Reviewed, bool? OnPreBill, bool Locked, int OpenIssues,
    string CreatedBy, DateTimeOffset CreatedAt, string UpdatedBy, DateTimeOffset UpdatedAt, ApprovalView Approval, IReadOnlyList<string>? Warnings = null, EbillingCodes? Ebilling = null,
    BillingReviewView? BillingReview = null, bool Copied = false, int? ProductiveMinutes = null, bool? ProductiveMinutesSet = null, DateOnly? DeferredUntil = null);

/// <summary>An entry's Billing Review (ADR-0053 §2): Pending or Reviewed, and who marked it and when (a migrated one: "migration", no instant).</summary>
public sealed record BillingReviewView(BillingReviewStatus Status, string? ReviewedBy, DateTimeOffset? ReviewedAt);

public sealed record RejectionReasonRef(Guid Id, string Name);

/// <summary>
/// An entry's Time Approval (ADR-0042 §5): its status, who approved or rejected it and when, the rejection's reasons and note,
/// the resubmission and the worker's response, and, for a Rejected entry, when its Grace Window ends (<paramref name="GraceUntil"/>, an instant).
/// </summary>
public sealed record ApprovalView(
    ApprovalStatus Status, string? ApprovedBy, DateTimeOffset? ApprovedAt, string? RejectedBy, DateTimeOffset? RejectedAt, IReadOnlyList<RejectionReasonRef> Reasons,
    string? Note, DateTimeOffset? ResubmittedAt, string? Response, DateTimeOffset? GraceUntil);

/// <summary>
/// Worked Time of every entry matching the filters, and the Billable Time of the billable ones (ADR-0053 §1: a reviewer's
/// Billable Time where set, the Worked Time otherwise); null for a User who doesn't see Billable Time.
/// </summary>
public sealed record TimeEntryTotals(long Minutes, long? BillableMinutes);

/// <summary>Minutes recorded on one day (returned when the date range spans at most 62 days).</summary>
public sealed record TimeEntryDay(DateOnly Date, long Minutes);

/// <summary>
/// A page of the time entries list: <paramref name="Next"/> is the cursor of the next page (<c>after=</c>), null on the last one;
/// <paramref name="Total"/>, <paramref name="Totals"/> and <paramref name="Days"/> only when counted (the first page, or
/// <c>count=true</c>), null otherwise.
/// </summary>
public sealed record TimeEntryPage(
    IReadOnlyList<TimeEntryView> Items, int? Total, string? Next, int PageSize, TimeEntryTotals? Totals, IReadOnlyList<TimeEntryDay>? Days);

/// <summary>
/// The Cut-off rules with every calendar, the Professionals whose days are checked and the instant a save is checked at. A
/// Professional's day is counted on the calendar of the Office of that month's Professional Period; with none (or an unknown
/// Professional), on the Tenant calendar (ADR-0054 §4).
/// </summary>
internal sealed record CutoffCheck(
    IReadOnlyList<CutoffRule> Rules, BusinessCalendars Calendars, IReadOnlyDictionary<Guid, Professional> Professionals, DateTimeOffset Now,
    IReadOnlyList<CutoffUnlock> Unlocks, IReadOnlyList<ReclassificationWindow> Windows, bool Exempt, int GraceDays)
{
    /// <summary>The calendar <paramref name="professionalId"/>'s <paramref name="day"/> is counted on.</summary>
    public BusinessCalendar CalendarOf(Guid professionalId, DateOnly day) =>
        Calendars.For(Professionals.TryGetValue(professionalId, out var p) ? p.PeriodFor(day).OfficeId : null);

    /// <summary>The way through a closed day a Rejected entry's Grace Window gives (ADR-0042 §4), audited like the others.</summary>
    public static readonly CutoffPass GracePass = new(CutoffBypass.GraceWindow, null, null, null);

    /// <summary>Whether a Rejected entry's Grace Window still lasts (ADR-0042 §4).</summary>
    public bool InGrace(TimeEntry entry) =>
        entry.ApprovalStatus == ApprovalStatus.Rejected && entry.RejectedAt is { } at
        && Now < GraceWindow.Ends(at, GraceDays, CalendarOf(entry.ProfessionalId, entry.WorkedOn));

    /// <summary>
    /// The period that closed <paramref name="day"/> (null while open) and, when closed, the way through it: a Cut-off Unlock
    /// of <paramref name="professionalId"/> covering the day, else the exemption Permission; null when there is none.
    /// </summary>
    public (CutoffPeriod? Closed, CutoffPass? Pass) Check(Guid professionalId, DateOnly day)
    {
        if (CutoffRules.ClosedPeriodOf(Rules, day, Now, CalendarOf(professionalId, day)) is not { } closed)
        {
            return (null, null);
        }

        if (Unlocks.FirstOrDefault(u => u.Opens(professionalId, day, Now)) is { } unlock)
        {
            return (closed, new CutoffPass(CutoffBypass.Unlock, unlock.Id, null, unlock.Reason));
        }

        return (closed, Exempt ? new CutoffPass(CutoffBypass.Permission, null, Permissions.TimeEntriesClosedPeriod, null) : null);
    }
}

/// <summary>A way through a closed period a save used: which kind, which Unlock or Window (or Permission), and its reason.</summary>
internal sealed record CutoffPass(CutoffBypass Bypass, Guid? ExceptionId, string? Permission, string? Reason);

/// <summary>A Cut-off Unlock in force: whose days, which, and until when.</summary>
public sealed record CutoffUnlockRef(Guid ProfessionalId, DateOnly From, DateOnly To, DateTimeOffset Until);

/// <summary>
/// The Cut-off for the Timesheet: whether any kind is on, whether the User is exempt, the last closed day and the period that
/// closed it, and the next period to close (ADR-0042; docs/specs/timesheet-policies.md, "Checks").
/// </summary>
/// <remarks><see cref="Unlocks"/> are the Cut-off Unlocks in force; <see cref="Reclassification"/> says a Reclassification Window lets the User reclassify some closed entries.</remarks>
/// <remarks><see cref="OfficeId"/> and <see cref="OfficeName"/>: the Office whose calendar the dates are on; null for the Tenant calendar (whole-firm and national holidays).</remarks>
public sealed record CutoffStatus(
    bool Enabled, bool Exempt, DateOnly? ClosedThrough, CutoffPeriod? LastClosed, CutoffPeriod? Next, IReadOnlyList<CutoffKind> Kinds,
    IReadOnlyList<CutoffUnlockRef> Unlocks, bool Reclassification, Guid? OfficeId = null, string? OfficeName = null);
