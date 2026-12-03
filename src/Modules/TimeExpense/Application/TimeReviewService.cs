using LegalDesk.Modules.Legal.Contracts;
using LegalDesk.Modules.TimeExpense.Contracts;
using LegalDesk.Modules.TimeExpense.Domain;
using LegalDesk.Modules.TimeExpense.Infrastructure;
using LegalDesk.Platform.Configuration.Contracts;
using LegalDesk.Platform.Identity.Contracts;
using LegalDesk.Platform.Tenancy.Contracts;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Modules.TimeExpense.Application;

/// <summary>
/// Billing Review and the billing actions (ADR-0053 §3-§7; docs/specs/time-review-by-matter.md §3.4): mark reviewed, undo,
/// Billable Time, Productive Time, billable flag, Narrative and, until the Pre-bill review ships, the billed-as Professional. Who: a User whose
/// Professional is on the entry's Matter route (Responsible Partner, Matter Reviewer or Other Reviewer, read from the Matter
/// now through <see cref="IMatterDirectory.ReviewersAsync"/>), or whose Active Profile holds <c>billing-review-any</c>; each
/// action needs its own Permission. One's own time: only through the Matter route, and never the billed-as. Never Cut-off
/// checked. Each entry is answered on its own; the ones that pass are saved in one transaction.
/// </summary>
internal sealed class TimeReviewService(
    TimeExpenseDbContext db, IMatterDirectory matters, WorkGroupDirectory directory, TimeEntryService entries, TimeExpenseClock clock, ITenantSettings settings,
    LegalDesk.Platform.DataIssues.Contracts.IDataIssues dataIssues)
{
    /// <summary>At most this many entries per request (a page of the review screen is ≤ 200).</summary>
    public const int MaxBulk = 500;

    /// <summary>At most this many entries marked in one matter-wide action (owner, 2026-12-01).</summary>
    public const int MaxMatterWide = 2_000;

    public const int JustificationMaxLength = TimeEntryApprovalChange.TextMaxLength;

    /// <summary>
    /// The billed-as action on entries: on for good, since billed-as stays on the entry (ADR-0057 §3 supersedes the "target" half of
    /// ADR-0053 §7; <c>time-review-by-matter.md</c> plan step 9 is cancelled). The Pre-bill review changes it through the same entry field.
    /// </summary>
    public const bool BilledAsOnEntries = true;

    public static readonly IReadOnlyDictionary<string, string> PermissionOf = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        [BillingReviewActions.MarkReviewed] = Permissions.TimeEntriesBillingReview,
        [BillingReviewActions.Undo] = Permissions.TimeEntriesBillingReview,
        [BillingReviewActions.SetBillableTime] = Permissions.TimeEntriesEditBillableTime,
        [BillingReviewActions.SetBillable] = Permissions.TimeEntriesSetBillable,
        [BillingReviewActions.EditNarrative] = Permissions.TimeEntriesEditNarrative,
        [BillingReviewActions.SetBilledAs] = Permissions.TimeEntriesChangeBilledAs,
        [BillingReviewActions.SetProductiveTime] = Permissions.TimeEntriesEditProductiveTime,
    };

    public async Task<Outcome<BillingReviewResult>> ActAsync(BillingReviewInput input, Actor actor, CancellationToken ct)
    {
        if (input.Action is not { } action || !PermissionOf.ContainsKey(action))
        {
            return Outcome<BillingReviewResult>.Invalid("action", "required",
                "Choose mark-reviewed, undo, set-billable-time, set-productive-time, set-billable, edit-narrative or set-billed-as.");
        }

        var items = input.Items ?? [];
        if (items.Count == 0)
        {
            return Outcome<BillingReviewResult>.Invalid("items", "required", "Choose the entries.");
        }

        if (items.Count > MaxBulk)
        {
            return Outcome<BillingReviewResult>.Invalid("items", "too-many", $"At most {MaxBulk} entries at once.");
        }

        if (action == BillingReviewActions.SetBilledAs && !BilledAsOnEntries)
        {
            return Outcome<BillingReviewResult>.Invalid("action", "billed-as-on-prebill", "Who time is billed as is changed on the pre-bill.");
        }

        var justification = input.Justification?.Trim();
        if (justification?.Length > JustificationMaxLength)
        {
            return Outcome<BillingReviewResult>.Invalid("justification", "too-long", $"At most {JustificationMaxLength} characters.");
        }

        var values = await settings.GetAsync(ct);
        var increment = (await TimeEntryPolicy.ReadAsync(settings, ct)).IncrementMinutes;
        var justifyCuts = values.Boolean(TimeExpenseSettings.JustifyBillableCuts);

        // The billed-as targets: active Professionals (one query for the request).
        var targets = action == BillingReviewActions.SetBilledAs
            ? await db.Professionals.AsNoTracking().WhereIn(p => p.Id, items.Select(i => i.BilledAsProfessionalId).OfType<Guid>().Distinct().ToList())
                .ToDictionaryAsync(p => p.Id, p => p.Status, ct)
            : [];

        var now = clock.Now;
        var wanted = items.GroupBy(i => i.Id).Select(g => g.First()).ToList();
        for (var attempt = 0; ; attempt++)
        {
            var ids = wanted.Select(i => i.Id).ToList();
            var loaded = await db.TimeEntries.WhereIn(e => e.Id, ids).ToDictionaryAsync(e => e.Id, ct);
            var who = await WhoAsync(actor, loaded.Values, ct);
            var results = new List<BillingReviewItemResult>(wanted.Count);
            var done = new List<(TimeEntry Entry, bool WasBillable)>();
            foreach (var item in wanted)
            {
                var entry = loaded.GetValueOrDefault(item.Id);
                var wasBillable = entry?.Billable ?? false; // before the action changes it
                var refusal = who.Refusal(entry, item, action);
                if (refusal is null && entry is not null)
                {
                    refusal = Apply(entry, item, action, justification, justifyCuts, increment, targets, actor.Login, now);
                }

                if (refusal is not null)
                {
                    results.Add(refusal);
                    continue;
                }

                done.Add((entry!, wasBillable));
                results.Add(new BillingReviewItemResult(item.Id, true, null, null, null));
            }

            try
            {
                await using var transaction = await db.Database.BeginTransactionAsync(ct);
                await db.SaveChangesAsync(ct);
                await transaction.CommitAsync(ct);
            }
            catch (DbUpdateConcurrencyException)
            {
                db.ChangeTracker.Clear();
                if (attempt < 2)
                {
                    continue;
                }

                return Outcome<BillingReviewResult>.Conflict();
            }

            db.ChangeTracker.Clear();
            var versions = done.Count == 0
                ? new Dictionary<Guid, int>()
                : await db.TimeEntries.AsNoTracking().WhereIn(e => e.Id, done.Select(d => d.Entry.Id).ToList()).ToDictionaryAsync(e => e.Id, e => e.Version, CancellationToken.None);
            results = results.Select(r => r.Ok ? r with { Version = versions.GetValueOrDefault(r.Id) } : r).ToList();
            if (action == BillingReviewActions.SetBillable)
            {
                // Billing's coverage follows the billable flag as for any save (ADR-0045 §2): once per Matter, day and change.
                foreach (var change in done.Where(d => d.WasBillable != d.Entry.Billable)
                    .GroupBy(d => (d.Entry.MatterId, d.Entry.WorkedOn, d.WasBillable)).Select(g => g.First()))
                {
                    await entries.BillableChangedAsync(change.Entry, change.WasBillable, actor.Login, CancellationToken.None);
                }
            }

            if (action == BillingReviewActions.SetProductiveTime)
            {
                // A migrated Productive Time's Data Issues are settled by setting it: its codes only, for the batch at once.
                var flagged = done.Where(d => d.Entry.OpenDataIssues > 0).Select(d => d.Entry.Id).ToList();
                await dataIssues.ResolveAsync(TimeExpenseDataIssues.TimeEntry, flagged, TimeExpenseDataIssues.TimeEntryProductiveCodes, actor.Login, CancellationToken.None);
            }

            return Outcome<BillingReviewResult>.Ok(new BillingReviewResult(results, done.Count));
        }
    }

    /// <summary>
    /// Marks Reviewed every Pending, unlocked, not Rejected entry of a Matter in a period (§3.9): at most <see cref="MaxMatterWide"/>,
    /// refused with <c>counts-changed</c> when the Pending count isn't the one the User confirmed. The actor's own entries are
    /// included only through the Matter route (ADR-0053 §6). One transaction, in batches of 500.
    /// </summary>
    public async Task<Outcome<MatterWideResult>> MarkMatterAsync(MatterWideInput input, Actor actor, CancellationToken ct)
    {
        if (input.MatterId is not { } matterId || input.From is not { } from || input.To is not { } to)
        {
            return Outcome<MatterWideResult>.Invalid("matterId", "required", "Choose the Matter and the period.");
        }

        if (to < from || to.DayNumber - from.DayNumber >= TimeApprovalService.MaxPeriodDays)
        {
            return Outcome<MatterWideResult>.Invalid("to", "invalid-period", $"Choose a period of at most {TimeApprovalService.MaxPeriodDays} days.");
        }

        if (!actor.Can(Permissions.TimeEntriesBillingReview))
        {
            return new(default, [new("matterId", "billing-review-not-permitted", "Your profile doesn't allow reviewing time by matter.")], Forbidden: true);
        }

        var route = (await matters.ReviewersAsync([matterId], ct)).GetValueOrDefault(matterId);
        if (route is null)
        {
            return Outcome<MatterWideResult>.Missing();
        }

        var own = await TimeEntryScope.OwnProfessionalIdAsync(db, actor.Login, ct);
        var onRoute = own is { } me && route.RoleOf(me) is not null;
        if (!onRoute && !actor.Can(Permissions.TimeEntriesBillingReviewAny))
        {
            return new(default, [new("matterId", "not-your-matter", "You review only the time of the matters you are a reviewer of.")], Forbidden: true);
        }

        var pending = db.TimeEntries.Where(e => e.MatterId == matterId && e.BillingReviewStatus == BillingReviewStatus.Pending
            && e.WorkedOn >= from && e.WorkedOn <= to && e.BillingStatus == BillingStatus.Unbilled && !e.OnPreBill && !e.FixedFeeReviewed
            && e.ApprovalStatus != ApprovalStatus.Rejected);
        if (!onRoute && own is { } self)
        {
            pending = pending.Where(e => e.ProfessionalId != self); // billing-review-any never reviews one's own time
        }

        var ids = await pending.OrderBy(e => e.Id).Select(e => e.Id).Take(MaxMatterWide + 1).ToListAsync(ct);
        if (ids.Count > MaxMatterWide)
        {
            return Outcome<MatterWideResult>.Invalid("to", "too-many", $"More than {MaxMatterWide} entries: choose a shorter period.");
        }

        if (input.ExpectedPending is { } expected && expected != ids.Count)
        {
            return new(default, [new("expectedPending", "counts-changed", $"{ids.Count} entries are pending now, not {expected}. Check them again.")], Stale: true);
        }

        static Outcome<MatterWideResult> CountsChanged() =>
            new(default, [new("expectedPending", "counts-changed", "Some entries changed while they were being marked. Check them again.")], Stale: true);

        var now = clock.Now;
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        foreach (var chunk in ids.Chunk(500))
        {
            // The same filter again, inside the transaction: an entry that changed since the count makes the counts differ.
            var list = chunk.ToList();
            var current = await pending.Where(e => list.Contains(e.Id)).ToListAsync(ct);
            if (current.Count != chunk.Length)
            {
                return CountsChanged();
            }

            try
            {
                foreach (var entry in current)
                {
                    entry.MarkBillingReviewed(actor.Login, now);
                    db.TimeEntryApprovalChanges.Add(TimeEntryApprovalChange.OfBilling(entry.Id, "mark-reviewed", entry.ApprovalStatus, null, null, actor.Login, now));
                }

                await db.SaveChangesAsync(ct);
            }
            catch (Exception e) when (e is DbUpdateConcurrencyException or DomainException)
            {
                db.ChangeTracker.Clear();
                return CountsChanged();
            }

            db.ChangeTracker.Clear();
        }

        await transaction.CommitAsync(ct);
        return Outcome<MatterWideResult>.Ok(new MatterWideResult(ids.Count));
    }

    /// <summary>
    /// Transfers up to <see cref="MaxBulk"/> entries to another Matter (docs/specs/time-review-by-matter.md §3.6; LegalDesk 12
    /// <c>TransferirCaso</c>): <c>time-entries.transfer</c> and the Matter route on each entry's current Matter (the route on the
    /// new one is not required); the rules of an edit of the record, per entry; the passing ones saved in one transaction.
    /// </summary>
    public async Task<Outcome<BillingReviewResult>> TransferAsync(TransferInput input, Actor actor, CancellationToken ct)
    {
        if (input.MatterId is not { } target)
        {
            return Outcome<BillingReviewResult>.Invalid("matterId", "required", "Choose the Matter to transfer the entries to.");
        }

        return await ReviewEditsAsync(input.Items ?? [], Permissions.TimeEntriesTransfer, "transfer", input.Ebilling, actor, ct,
            entry => entry.MatterId == target ? (null, null, new FieldProblem("matterId", "same-matter", "The entry is already on this Matter.")) : (target, null, null));
    }

    /// <summary>Changes an entry's day on the Matter route (<c>time-entries.edit-day</c>; LegalDesk 12 <c>EditarData</c>): both days Cut-off checked.</summary>
    public async Task<Outcome<BillingReviewResult>> EditDayAsync(Guid id, int? version, DateOnly? workedOn, Actor actor, CancellationToken ct)
    {
        if (version is not { } v || workedOn is not { } day)
        {
            return Outcome<BillingReviewResult>.Invalid("workedOn", "required", "Send the version read and the new day.");
        }

        return await ReviewEditsAsync([new ReviewEditItem(id, v)], Permissions.TimeEntriesEditDay, "edit-day", null, actor, ct,
            entry => entry.WorkedOn == day ? (null, null, new FieldProblem("workedOn", "same-day", "The entry is already on this day.")) : (null, day, null));
    }

    /// <summary>
    /// The review edits' common path. The entries' Professionals are locked in id order before the entries are read again under
    /// the lock, so a version is checked against what is saved and two batches never deadlock each other; a deadlock the
    /// database still reports answers 409 (retry), never 500. Then who (Matter route and the Permission) and the version per
    /// entry, and the edits in one batch (<see cref="TimeEntryService.ApplyReviewEditsAsync"/>); one transaction; Billing's
    /// coverage once per (Matter, month).
    /// </summary>
    private async Task<Outcome<BillingReviewResult>> ReviewEditsAsync(
        IReadOnlyList<ReviewEditItem> items, string permission, string action, EbillingInput? ebilling, Actor actor, CancellationToken ct,
        Func<TimeEntry, (Guid? MatterId, DateOnly? WorkedOn, FieldProblem? Refusal)> plan)
    {
        if (items.Count == 0)
        {
            return Outcome<BillingReviewResult>.Invalid("items", "required", "Choose the entries.");
        }

        if (items.Count > MaxBulk)
        {
            return Outcome<BillingReviewResult>.Invalid("items", "too-many", $"At most {MaxBulk} entries at once.");
        }

        var wanted = items.GroupBy(i => i.Id).Select(g => g.First()).ToList();
        var ids = wanted.Select(i => i.Id).ToList();
        try
        {
            var professionalIds = await db.TimeEntries.AsNoTracking().WhereIn(e => e.Id, ids).Select(e => e.ProfessionalId).Distinct().ToListAsync(ct);
            await using var transaction = await db.Database.BeginTransactionAsync(ct);
            await entries.LockForReviewAsync(professionalIds, ct);
            var loaded = await db.TimeEntries.WhereIn(e => e.Id, ids).ToDictionaryAsync(e => e.Id, ct);
            var routes = await matters.ReviewersAsync(loaded.Values.Select(e => e.MatterId).Distinct().ToList(), ct);
            var own = await TimeEntryScope.OwnProfessionalIdAsync(db, actor.Login, ct);
            var seesAll = TimeEntryScope.SeesAll(actor.Permissions);
            var results = new Dictionary<Guid, BillingReviewItemResult>();
            var edits = new List<TimeEntryService.ReviewEdit>();
            var before = new Dictionary<Guid, (Guid MatterId, DateOnly Day, bool Billable)>();
            foreach (var item in wanted)
            {
                var entry = loaded.GetValueOrDefault(item.Id);
                var onRoute = entry is not null && own is { } me && routes.GetValueOrDefault(entry.MatterId)?.RoleOf(me) is not null;
                if (entry is null || (!onRoute && !seesAll && entry.ProfessionalId != own))
                {
                    results[item.Id] = Refused(item.Id, "not-found", "This time entry no longer exists.");
                }
                else if (!onRoute)
                {
                    results[item.Id] = Refused(item.Id, "not-your-matter", "You edit entries in review only on the matters you review.", forbidden: true);
                }
                else if (!actor.Can(permission))
                {
                    results[item.Id] = Refused(item.Id, "review-edit-not-permitted", "Your profile doesn't allow this review edit. Ask a Tenant Admin for a profile that does.", forbidden: true);
                }
                else if (entry.Version != item.Version)
                {
                    results[item.Id] = Refused(item.Id, "stale", "This time entry changed since you loaded it. Reload and try again.");
                }
                else
                {
                    var (matterId, workedOn, refusal) = plan(entry);
                    if (refusal is not null)
                    {
                        results[item.Id] = Refused(item.Id, refusal.Code, refusal.Message);
                    }
                    else
                    {
                        before[entry.Id] = (entry.MatterId, entry.WorkedOn, entry.Billable && entry.BillingStatus == BillingStatus.Unbilled);
                        edits.Add(new TimeEntryService.ReviewEdit(entry, matterId, workedOn));
                    }
                }
            }

            var answers = edits.Count == 0 ? [] : await entries.ApplyReviewEditsAsync(edits, ebilling, action, actor, ct);
            var moved = new List<TimeEntry>();
            for (var k = 0; k < edits.Count; k++)
            {
                var entry = edits[k].Entry;
                if (answers[k] is [var first, ..])
                {
                    results[entry.Id] = Refused(entry.Id, first.Code, first.Message);
                }
                else
                {
                    moved.Add(entry);
                    results[entry.Id] = new BillingReviewItemResult(entry.Id, true, null, null, null);
                }
            }

            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
            db.ChangeTracker.Clear();
            var versions = moved.Count == 0
                ? new Dictionary<Guid, int>()
                : await db.TimeEntries.AsNoTracking().WhereIn(e => e.Id, moved.Select(m => m.Id).ToList()).ToDictionaryAsync(e => e.Id, e => e.Version, CancellationToken.None);
            await entries.MovedAsync(moved.Select(m => (before[m.Id].MatterId, before[m.Id].Day, before[m.Id].Billable, m.MatterId, m.WorkedOn,
                m.Billable && m.BillingStatus == BillingStatus.Unbilled)).ToList(), actor.Login, CancellationToken.None);
            return Outcome<BillingReviewResult>.Ok(new BillingReviewResult(
                wanted.Select(i => results[i.Id] is { Ok: true } ok ? ok with { Version = versions.GetValueOrDefault(i.Id) } : results[i.Id]).ToList(), moved.Count));
        }
        catch (Exception e) when (e is DbUpdateConcurrencyException || DbErrors.IsDeadlock(e))
        {
            // A save racing ours on one of these entries, or the database breaking a lock cycle: nothing was saved; retry.
            db.ChangeTracker.Clear();
            return Outcome<BillingReviewResult>.Conflict();
        }
    }

    private BillingReviewItemResult? Apply(
        TimeEntry entry, BillingReviewItem item, string action, string? justification, bool justifyCuts, int increment,
        IReadOnlyDictionary<Guid, ProfessionalStatus> targets, string user, DateTimeOffset now)
    {
        try
        {
            switch (action)
            {
                case BillingReviewActions.MarkReviewed:
                    entry.MarkBillingReviewed(user, now);
                    History(entry, "mark-reviewed", null, null, user, now);
                    break;
                case BillingReviewActions.Undo:
                    entry.UndoBillingReview(user, now);
                    History(entry, "undo-review", null, null, user, now);
                    break;
                case BillingReviewActions.SetBillableTime:
                    var before = entry.BillableMinutes;
                    var beforeSet = entry.BillableMinutesSet;
                    entry.SetBillableMinutes(item.BillableMinutes, increment, user, now);
                    if (justifyCuts && entry.BillableMinutes < entry.WorkedMinutes && entry.BillableMinutes < before && string.IsNullOrEmpty(justification))
                    {
                        // LegalDesk 12 JUSTIFICA_CORTE_HORAS: lowering below the Worked Time needs a reason, logged with the cut.
                        db.Entry(entry).Reload();
                        return Refused(item.Id, "justification-required", "Explain why the billable time is cut below the time worked.");
                    }

                    History(entry, "billable-time", [new FieldChange("billableMinutes", beforeSet, entry.BillableMinutesSet)], justification, user, now);
                    break;
                case BillingReviewActions.SetProductiveTime:
                    // Productive Time (docs/specs/prebill-review.md §3.11): never above the Worked Time; it never changes an amount.
                    var productiveBefore = entry.ProductiveMinutesSet;
                    entry.SetProductiveMinutes(item.ProductiveMinutes, increment, user, now);
                    History(entry, "productive-time", [new FieldChange("productiveMinutes", productiveBefore, entry.ProductiveMinutesSet)], null, user, now);
                    break;
                case BillingReviewActions.SetBillable:
                    if (item.Billable is not { } billable)
                    {
                        return Refused(item.Id, "required", "Say whether the time is billable.");
                    }

                    var was = entry.Billable;
                    entry.SetBillable(billable, user, now);
                    History(entry, "billable", [new FieldChange("billable", was, billable)], null, user, now);
                    break;
                case BillingReviewActions.EditNarrative:
                    var text = item.Narrative?.Trim() ?? "";
                    if (text.Length == 0)
                    {
                        return Refused(item.Id, "required", "Describe the work done.");
                    }

                    if (text.Length > TimeEntry.NarrativeMaxLength)
                    {
                        return Refused(item.Id, "too-long", $"At most {TimeEntry.NarrativeMaxLength} characters.");
                    }

                    var old = entry.Narrative;
                    entry.EditNarrative(text, user, now);
                    History(entry, "edit-narrative", [new FieldChange("narrative", old, entry.Narrative)], null, user, now);
                    break;
                default:
                    if (item.BilledAsProfessionalId is not { } target || !targets.TryGetValue(target, out var status))
                    {
                        return Refused(item.Id, "required", "Choose the Professional the time is billed as.");
                    }

                    if (status != ProfessionalStatus.Active)
                    {
                        return Refused(item.Id, "professional-inactive", "This Professional is inactive: time can't be billed as them.");
                    }

                    var previous = entry.BilledAsProfessionalId;
                    entry.SetBilledAs(target, user, now);
                    History(entry, "billed-as", [new FieldChange("billedAsProfessionalId", previous, target)], null, user, now);
                    break;
            }

            return null;
        }
        catch (DomainException e)
        {
            return Refused(item.Id, e.Code, e.Message);
        }
    }

    private void History(TimeEntry entry, string action, IReadOnlyList<FieldChange>? changes, string? text, string user, DateTimeOffset now) =>
        db.TimeEntryApprovalChanges.Add(TimeEntryApprovalChange.OfBilling(entry.Id, action, entry.ApprovalStatus, changes, text, user, now));

    private static BillingReviewItemResult Refused(Guid id, string code, string message, bool forbidden = false) => new(id, false, code, message, null, forbidden);

    /// <summary>Everything a request's checks read, once: the actor's Professional, the routes of the entries' Matters, the team.</summary>
    private async Task<Who> WhoAsync(Actor actor, IEnumerable<TimeEntry> loaded, CancellationToken ct)
    {
        var list = loaded.ToList();
        var routes = await matters.ReviewersAsync(list.Select(e => e.MatterId).Distinct().ToList(), ct);
        var own = await TimeEntryScope.OwnProfessionalIdAsync(db, actor.Login, ct);
        var seesAll = TimeEntryScope.SeesAll(actor.Permissions);
        var team = seesAll ? null : await directory.AuthorityAsync(actor.Login, WorkGroupPurpose.TimeEntries, ct);
        return new Who(actor, own, routes, seesAll, team);
    }

    /// <summary>The per-entry checks of who may act (ADR-0053 §3, §6).</summary>
    private sealed record Who(Actor Actor, Guid? Own, IReadOnlyDictionary<Guid, MatterReviewers> Routes, bool SeesAll, TeamAuthority? Team)
    {
        public BillingReviewItemResult? Refusal(TimeEntry? entry, BillingReviewItem item, string action)
        {
            if (entry is null)
            {
                return Refused(item.Id, "not-found", "This time entry no longer exists.");
            }

            var onRoute = Own is { } me && Routes.GetValueOrDefault(entry.MatterId)?.RoleOf(me) is not null;
            var any = Actor.Can(Permissions.TimeEntriesBillingReviewAny);
            var mine = Own is { } self && entry.ProfessionalId == self;
            var sees = onRoute || any || SeesAll || mine || Team?.On(entry.ProfessionalId, entry.WorkedOn) is not null;
            if (!sees)
            {
                return Refused(item.Id, "not-found", "This time entry no longer exists.");
            }

            if (mine && action == BillingReviewActions.SetBilledAs)
            {
                return Refused(item.Id, "billed-as-own-time", "You can't change who your own time is billed as. Ask another reviewer.", forbidden: true);
            }

            if (mine && !onRoute)
            {
                // One's own time is billing-reviewed only on the Matters one reviews (ADR-0053 §6); billing-review-any doesn't lift it.
                return action is BillingReviewActions.SetBillableTime or BillingReviewActions.SetBillable or BillingReviewActions.SetProductiveTime
                    ? Refused(item.Id, "billable-own-time", "You decide how your own time is billed only on the matters you review.", forbidden: true)
                    : Refused(item.Id, "cannot-review-own", "You review your own time only on the matters you review.", forbidden: true);
            }

            if (!onRoute && !any)
            {
                return Refused(item.Id, "not-your-matter", "You review only the time of the matters you are a reviewer of.", forbidden: true);
            }

            if (!Actor.Can(PermissionOf[action]))
            {
                return Refused(item.Id, "billing-review-not-permitted", "Your profile doesn't allow this review action. Ask a Tenant Admin for a profile that does.", forbidden: true);
            }

            return entry.Version != item.Version ? Refused(item.Id, "stale", "This time entry changed since you loaded it. Reload and try again.") : null;
        }
    }
}

/// <summary>The billing actions' names in the API (docs/specs/time-review-by-matter.md §3.9).</summary>
public static class BillingReviewActions
{
    public const string MarkReviewed = "mark-reviewed";
    public const string Undo = "undo";
    public const string SetBillableTime = "set-billable-time";
    public const string SetBillable = "set-billable";
    public const string EditNarrative = "edit-narrative";
    public const string SetBilledAs = "set-billed-as";
    public const string SetProductiveTime = "set-productive-time";
}

/// <summary>One entry of a billing action, with the version read and the action's value.</summary>
public sealed record BillingReviewItem(
    Guid Id, int Version, int? BillableMinutes = null, bool? Billable = null, string? Narrative = null, Guid? BilledAsProfessionalId = null, int? ProductiveMinutes = null);

/// <summary>A billing action on up to 500 entries; <see cref="Justification"/> explains a cut of Billable Time.</summary>
public sealed record BillingReviewInput(string? Action, IReadOnlyList<BillingReviewItem>? Items, string? Justification);

/// <summary>One entry's answer: done (with its new version) or refused with a code.</summary>
public sealed record BillingReviewItemResult(Guid Id, bool Ok, string? Code, string? Message, int? Version, bool Forbidden = false);

public sealed record BillingReviewResult(IReadOnlyList<BillingReviewItemResult> Results, int Done);

/// <summary>An entry of a review edit, with the version read.</summary>
public sealed record ReviewEditItem(Guid Id, int Version);

/// <summary>Up to 500 entries to transfer to <see cref="MatterId"/>, with e-billing codes when its E-billing Profile requires them.</summary>
public sealed record TransferInput(IReadOnlyList<ReviewEditItem>? Items, Guid? MatterId, EbillingInput? Ebilling);

/// <summary>Mark every Pending entry of a Matter in a period reviewed; <see cref="ExpectedPending"/> is the count the User confirmed.</summary>
public sealed record MatterWideInput(Guid? MatterId, DateOnly? From, DateOnly? To, int? ExpectedPending);

public sealed record MatterWideResult(int Done);
