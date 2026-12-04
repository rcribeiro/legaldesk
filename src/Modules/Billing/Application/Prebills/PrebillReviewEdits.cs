using System.Text.Json;
using LegalDesk.Modules.Billing.Contracts;
using LegalDesk.Modules.Billing.Domain;
using LegalDesk.Modules.Billing.Infrastructure;
using LegalDesk.Modules.Legal.Contracts;
using LegalDesk.Modules.TimeExpense.Contracts;
using LegalDesk.Platform.Configuration.Contracts;
using LegalDesk.Platform.Identity.Contracts;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace LegalDesk.Modules.Billing.Application.Prebills;

/// <summary>
/// A review edit as sent: the action, the lines (≤ 500), each line's section <c>content_version</c> as read (by Matter), the action's
/// value, an optional justification, and optionally each line's entry version to check too. <paramref name="Fields"/>, with
/// <c>restore-original</c> only: the fields to put back (<see cref="PrebillRestoreFields"/>; the grid's per-field ↺, ux-v2 §2.4); all when null.
/// </summary>
public sealed record ReviewEditRequest(
    string? Action, IReadOnlyList<Guid>? LineIds, IReadOnlyDictionary<Guid, int>? SectionVersions, int? Minutes = null, bool? Billable = null,
    string? Narrative = null, Guid? ProfessionalId = null, DateOnly? Day = null, Guid? ActivityTypeId = null, string? Justification = null,
    IReadOnlyDictionary<Guid, int>? EntryVersions = null, IReadOnlyList<string>? Fields = null);

/// <summary>One line's answer: done, or refused with a code (prebill-review §3.4: each line is answered on its own).</summary>
public sealed record ReviewLineOutcome(Guid LineId, bool Ok, string? Code, string? Message, IReadOnlyList<string>? Kept = null);

/// <summary>
/// A section after the act: both versions, state, lines and minutes, and its edited lines (the navigator's count, ux-v2 §8); its amounts
/// only with <c>billing.view-amounts</c>.
/// </summary>
public sealed record ReviewSectionView(
    Guid MatterId, int Position, int ContentVersion, int AmountsVersion, PrebillSectionState State, int Lines, int Minutes, decimal? FeesGross, decimal? Discounts,
    decimal? FeesNet, bool SpreadPending, int? EditedLines = null);

/// <summary>The Pre-bill's totals after the act (amounts only with <c>billing.view-amounts</c>).</summary>
public sealed record ReviewTotalsView(decimal? FeesGross, decimal? Discounts, decimal? FeesNet, decimal? Total, int Lines, int Minutes, bool Recalculating);

/// <summary>
/// The act's answer (prebill-review §3.8.2 step 9): per-line outcomes, the lines as they are now, the touched sections, the header totals
/// and the Payor totals that changed. Never another section.
/// </summary>
public sealed record ReviewEditResult(
    IReadOnlyList<ReviewLineOutcome> Results, int Done, IReadOnlyList<PrebillLineView> Lines, IReadOnlyList<ReviewSectionView> Sections, ReviewTotalsView? Totals,
    IReadOnlyList<PayorTotalChange> Payors);

public enum ReviewEditStatus
{
    Ok,
    NotFound,
    Forbidden,
    Conflict,
    Invalid,
}

/// <summary>How an act ended: its result, or a code (409 <c>stale</c> names the section and its version now).</summary>
public sealed record ReviewEditOutcome(ReviewEditStatus Status, ReviewEditResult? Result = null, string? Code = null, string? Message = null, string? Path = null,
    Guid? MatterId = null, int? ContentVersion = null)
{
    /// <summary>With 409 <c>edit-total-refused</c> and <c>undo-conflict</c>: the lines and why (nothing was saved).</summary>
    public IReadOnlyList<ReviewLineOutcome>? Lines { get; init; }
}

/// <summary>
/// An all-or-nothing time act on the review pipeline (Edit Total, undo; prebill-review §3.5, §3.8.7): each line's Billable Time by line
/// id (null follows the Worked Time), the source written in the history (<c>edit-total</c>, <c>undo</c>), the entries' versions to check
/// (undo), a short detail for the event, how to record the answer for a replay, and the other sections of the act's scope
/// (<see cref="Guard"/>: Matter and position), locked and checked against their versions too though none of their lines changes, since
/// their protected lines fed the act's amounts (§3.5 rule 2); they are check-only (<see cref="SectionEdit.CheckOnly"/>): nothing of them
/// is written, so their versions stay as they are.
/// </summary>
public sealed record TimePlan(
    IReadOnlyDictionary<Guid, int?> Minutes, string Source, bool Preview, IReadOnlyDictionary<Guid, int>? EntryVersions = null, object? Detail = null,
    Func<PlannedAct, string>? Record = null, IReadOnlyList<(Guid MatterId, int Position)>? Guard = null);

/// <summary>A line an all-or-nothing act changed: minutes and value before and after, its rounding group (null when out of the totals) and its entry's version after.</summary>
public sealed record PlannedLine(
    Guid LineId, Guid EntryId, Guid MatterId, int MinutesBefore, int MinutesAfter, decimal ValueBefore, decimal ValueAfter, decimal Factor, PrebillGroupKey? Group, int EntryVersion);

/// <summary>What an applied all-or-nothing act gives its caller to record (the request's stored answer).</summary>
public sealed record PlannedAct(
    IReadOnlyList<ReviewSectionView> Sections, ReviewTotalsView Totals, IReadOnlyList<PayorTotalChange> Payors, IReadOnlyList<PlannedLine> Lines, Guid EventId);

/// <summary>
/// Review edits written to the Time Entry (docs/specs/prebill-review.md §3.1, §3.4, §3.8.2; ADR-0057 §1-§3; plan step 8): Billable Time
/// (0 = <i>Zerar</i>), Productive Time, Narrative, billed-as, day, Activity Type, the billable flag, mark reviewed and its undo, and back
/// to original, on up to 500 lines of one Pre-bill. The bulk by filter, preview and undo are plan step 11.
/// <para>
/// One request, one transaction, in the global lock order (§3.8.8): the lines' sections (level 3, each <c>content_version</c> compared),
/// the header's state re-read without a lock, the entries through Time &amp; Expense (level 4), the valuations and lines, groups and
/// section rows (5), Payor totals (6, only without arrangement-level steps) and the totals row (8) by <see cref="PrebillRecompute"/>.
/// Never the header, never another section. The edited entries are valued synchronously by the valuation engine (the code the
/// revaluation worker runs); a line whose new valuation has a problem is refused with its Billing Issue code and nothing of it is saved
/// (the act runs once more without it). Who: the section's reviewer while it is open, or <c>prebills.review-edit</c>, each with the
/// action's <c>time-entries.*</c> Permission.
/// </para>
/// </summary>
internal sealed class PrebillReviewEdits(
    BillingDbContext db, IPrebillItems items, IProfessionalDirectory professionals, IMatterDirectory matters, PrebillRecompute recompute, PrebillReviewRequests requests,
    PrebillService reads, RateContextLoader loader, IProfessionalPeriods periods, ITenantSettings settings, BillingClock clock)
{
    public const int MaxLines = 500;
    public const int JustificationMaxLength = 2000;
    public const string Cause = "prebill-review";
    public const int IdempotencyKeyMaxLength = 100;
    private const int MaxAttempts = 3;

    /// <summary>
    /// The fields <i>Voltar ao original</i> puts back, each only with the Permission that changes it (coordinator decision 2026-12-03):
    /// the others stay as they are and the line's answer names them.
    /// </summary>
    public static readonly IReadOnlyDictionary<string, string> RestorePermissionOf = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        [PrebillRestoreFields.BillableMinutes] = Permissions.TimeEntriesEditBillableTime,
        [PrebillRestoreFields.Billable] = Permissions.TimeEntriesSetBillable,
        [PrebillRestoreFields.BilledAs] = Permissions.TimeEntriesChangeBilledAs,
        [PrebillRestoreFields.Day] = Permissions.TimeEntriesEditDay,
        [PrebillRestoreFields.ActivityType] = Permissions.TimeEntriesChangeActivityType,
        [PrebillRestoreFields.Narrative] = Permissions.TimeEntriesEditNarrative,
        [PrebillRestoreFields.ProductiveMinutes] = Permissions.TimeEntriesEditProductiveTime,
    };

    /// <summary>The action's Permission; back to original needs any one of its fields' (each field is then checked on its own).</summary>
    private static bool MayAct(string action, Actor actor) =>
        action == PrebillEditActions.RestoreOriginal ? RestorePermissionOf.Values.Any(actor.Can) : actor.Can(PermissionOf[action]);

    /// <summary>The stored request key: the User's login and their key, hashed to the column's 64 characters (§3.8.3, per User).</summary>
    public static string UserKey(string login, string key) => PrebillReviewRequests.Hash($"{login}\n{key}");

    /// <summary>The <c>time-entries.*</c> Permission each action needs (prebill-review §3.13), on the Pre-bill as on <i>Revisão por caso</i>.</summary>
    public static readonly IReadOnlyDictionary<string, string> PermissionOf = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        [PrebillEditActions.MarkReviewed] = Permissions.TimeEntriesBillingReview,
        [PrebillEditActions.UndoReview] = Permissions.TimeEntriesBillingReview,
        [PrebillEditActions.SetBillableTime] = Permissions.TimeEntriesEditBillableTime,
        [PrebillEditActions.SetProductiveTime] = Permissions.TimeEntriesEditProductiveTime,
        [PrebillEditActions.EditNarrative] = Permissions.TimeEntriesEditNarrative,
        [PrebillEditActions.SetBilledAs] = Permissions.TimeEntriesChangeBilledAs,
        [PrebillEditActions.SetDay] = Permissions.TimeEntriesEditDay,
        [PrebillEditActions.SetActivityType] = Permissions.TimeEntriesChangeActivityType,
        [PrebillEditActions.SetBillable] = Permissions.TimeEntriesSetBillable,
        [PrebillEditActions.RestoreOriginal] = Permissions.TimeEntriesEditBillableTime,
    };

    /// <summary>The actions that may change an amount: the entries are valued again and the layers recomputed.</summary>
    private static readonly HashSet<string> Valued =
    [
        PrebillEditActions.SetBillableTime, PrebillEditActions.SetBilledAs, PrebillEditActions.SetDay, PrebillEditActions.SetActivityType,
        PrebillEditActions.SetBillable, PrebillEditActions.RestoreOriginal,
    ];

    public async Task<ReviewEditOutcome> EditAsync(Guid prebillId, ReviewEditRequest request, Actor actor, string? idempotencyKey, CancellationToken ct)
    {
        if (Validate(request) is { } invalid)
        {
            return invalid;
        }

        // Every write carries an Idempotency-Key (§3.8.3), kept per User: another User's request with the same key is another act.
        if (string.IsNullOrWhiteSpace(idempotencyKey) || idempotencyKey.Length > IdempotencyKeyMaxLength)
        {
            return Problem("Idempotency-Key", "idempotency-key-required", $"Send an Idempotency-Key header of 1 to {IdempotencyKeyMaxLength} characters.");
        }

        var action = request.Action!;
        if (!MayAct(action, actor))
        {
            return new(ReviewEditStatus.Forbidden, Code: "review-edit-not-permitted",
                Message: "Your profile doesn't allow this review action. Ask a Tenant Admin for a profile that does.");
        }

        var key = UserKey(actor.Login, idempotencyKey);
        var lineIds = request.LineIds!.Distinct().ToList();
        var hash = PrebillReviewRequests.Hash(JsonSerializer.Serialize(request, Json));
        if (await requests.SeenAsync(prebillId, key, hash, ct) is { } seen)
        {
            return await ReplayAsync(prebillId, seen, actor, ct);
        }

        // Which sections the lines are in (read without a lock: a line never changes section in these acts; it is read again under the lock).
        var placed = await db.PrebillLines.AsNoTracking().Where(l => l.PrebillId == prebillId && lineIds.Contains(l.Id))
            .Select(l => new { l.Id, l.MatterId, l.MatterPosition, l.Kind }).ToListAsync(ct);
        if (placed.Count == 0 && !await db.Prebills.AsNoTracking().AnyAsync(p => p.Id == prebillId, ct))
        {
            return new(ReviewEditStatus.NotFound);
        }

        var refused = new Dictionary<Guid, (string Code, string Message)>();
        foreach (var id in lineIds.Where(id => placed.All(p => p.Id != id)))
        {
            refused[id] = ("not-found", "This line isn't on this prebill.");
        }

        foreach (var line in placed.Where(l => l.Kind != PrebillLineKind.Time))
        {
            refused[line.Id] = ("not-a-time-line", "Only time lines are edited this way.");
        }

        var versions = request.SectionVersions ?? new Dictionary<Guid, int>();
        var missing = placed.Where(l => !refused.ContainsKey(l.Id)).Select(l => l.MatterId).Distinct().Where(m => !versions.ContainsKey(m)).ToList();
        if (missing.Count > 0)
        {
            return Problem("sectionVersions", "section-version-required", "Send the version of every section you edit, as you read it.");
        }

        var me = await professionals.OfLoginAsync(actor.Login, ct);
        for (var attempt = 0; ; attempt++)
        {
            db.ChangeTracker.Clear();
            try
            {
                var outcome = await AttemptAsync(prebillId, action, request, lineIds, placed.Where(l => !refused.ContainsKey(l.Id)).Select(l => (l.Id, l.MatterId, l.MatterPosition)).ToList(),
                    refused, versions, actor, me, key, hash, ct);
                if (outcome is not null)
                {
                    return outcome;
                }
            }
            catch (PrebillBusyException)
            {
                db.ChangeTracker.Clear();
                return new(ReviewEditStatus.Conflict, Code: PrebillBusyException.Code, Message: "Another reviewer is saving; try again.");
            }
            catch (DbUpdateConcurrencyException)
            {
                // A valuation written by the revaluation worker at the same moment: nothing was saved.
                db.ChangeTracker.Clear();
                return new(ReviewEditStatus.Conflict, Code: PrebillBusyException.Code, Message: "Another reviewer is saving; try again.");
            }
            catch (DbUpdateException e) when (PrebillReviewRequests.IsDuplicate(e))
            {
                db.ChangeTracker.Clear(); // a retry of the same request committed first: answer what it answered
                if (await requests.SeenAsync(prebillId, key, hash, ct) is { } replay)
                {
                    return await ReplayAsync(prebillId, replay, actor, ct);
                }

                throw;
            }

            if (attempt >= MaxAttempts - 1)
            {
                // Each try refused lines whose valuation the one before had passed: the rates are changing under this act.
                return new(ReviewEditStatus.Conflict, Code: PrebillBusyException.Code, Message: "The rates changed while saving; try again.");
            }
        }
    }

    /// <summary>
    /// One try in one transaction; null when lines were refused for their valuation after the entries were written, which rolls the
    /// try back: the next try runs without them (they are in <paramref name="refused"/>).
    /// </summary>
    private async Task<ReviewEditOutcome?> AttemptAsync(
        Guid prebillId, string action, ReviewEditRequest request, IReadOnlyList<Guid> lineIds, IReadOnlyList<(Guid Id, Guid MatterId, int Position)> wanted,
        Dictionary<Guid, (string Code, string Message)> refused, IReadOnlyDictionary<Guid, int> versions, Actor actor, Guid? me, string? key, string? hash, CancellationToken ct,
        TimePlan? plan = null)
    {
        var amounts = actor.Can(Permissions.BillingViewAmounts);
        kept.Clear();
        planned.Clear();
        PlannedEventId = null;
        if (wanted.Count == 0)
        {
            return Done(lineIds, refused, [], [], null, [], amounts);
        }

        await using var transaction = await db.Database.BeginTransactionAsync(ct);

        // Level 3 and the header's state (§3.8.8): stale, not in review.
        var matterAt = wanted.Select(w => (w.MatterId, w.Position)).Concat(plan?.Guard ?? []).DistinctBy(w => w.Position).ToDictionary(w => w.Position, w => w.MatterId);
        var acting = wanted.Select(w => w.Position).ToHashSet();
        var edits = matterAt.Select(p => new SectionEdit(p.Key, versions[p.Value], CheckOnly: !acting.Contains(p.Key))).ToList();
        switch (await recompute.LockAsync(prebillId, edits, ct))
        {
            case RecomputeStale stale:
                var matterId = matterAt[stale.Position];
                return new(ReviewEditStatus.Conflict, Code: "stale", Message: "This section changed since you opened it. Reload it.", MatterId: matterId,
                    ContentVersion: stale.ContentVersion);
            case RecomputeRefused r:
                return new(ReviewEditStatus.Conflict, Code: r.Code, Message: r.Code == PrebillRecompute.NotInReview
                    ? "This prebill is no longer in review." : "This prebill's terms are missing: generate it again.");
        }

        // Who may act on each section (§3.2): its reviewer while it is open and their Profile grants prebills.review-own, or prebills.review-edit.
        var sections = recompute.Sections.ToDictionary(s => s.Position);
        var reviewAny = actor.Can(Permissions.PrebillsReviewEdit);
        var allowed = new List<(Guid Id, Guid MatterId, int Position)>();
        foreach (var w in wanted)
        {
            var section = sections[w.Position];
            if (!section.IsOpen)
            {
                refused[w.Id] = ("section-concluded", "This Matter's review is concluded: reopen it to change its lines.");
            }
            else if (!reviewAny && me is not null && section.ReviewerProfessionalId == me && !PrebillReviewerRights.ActsAsReviewer(actor))
            {
                // Still its reviewer on record, but the Profile no longer lets them review (owner decision 2026-12-04).
                refused[w.Id] = (PrebillSectionReview.ReviewNotPermitted, PrebillReviewerRights.NoReviewRightMessage);
            }
            else if (!reviewAny && (me is null || section.ReviewerProfessionalId != me))
            {
                refused[w.Id] = ("not-section-reviewer", "Only this Matter's reviewer, or a User who may review any prebill, can change its lines.");
            }
            else
            {
                allowed.Add(w);
            }
        }

        var header = recompute.Header!;
        var ids = allowed.Select(a => a.Id).ToList();
        var lines = await db.PrebillLines.Where(l => l.PrebillId == prebillId && ids.Contains(l.Id)).ToDictionaryAsync(l => l.Id, ct);
        if (action == PrebillEditActions.SetDay)
        {
            await DayRefusalsAsync(header.ArrangementId, header.FeesFrom, header.FeesTo, request.Day!.Value, lines.Values, refused, actor, ct);
        }

        if (action == PrebillEditActions.SetBillable && request.Billable == false && lines.Count > 0
            && !await db.PrebillLines.AsNoTracking().AnyAsync(l => l.PrebillId == prebillId && l.State == PrebillLineState.Billable
                && (l.Kind == PrebillLineKind.Time || l.Kind == PrebillLineKind.Instalment) && !ids.Contains(l.Id), ct))
        {
            // At least one billable line stays (LegalDesk 12 TSCTRL:786-799): the whole act is refused, as there.
            foreach (var id in lines.Keys)
            {
                refused[id] = ("last-billable-line", "This would leave the prebill with nothing to bill: cancel the prebill instead.");
            }
        }

        if (action == PrebillEditActions.RestoreOriginal)
        {
            foreach (var line in lines.Values.Where(l => !l.Edited))
            {
                refused[line.Id] = ("already-original", "This line already has its original values.");
            }
        }

        var editable = lines.Values.Where(l => !refused.ContainsKey(l.Id)).OrderBy(l => l.SourceId).ToList();
        if (plan is not null && refused.Count > 0)
        {
            await transaction.RollbackAsync(ct);
            return PlanRefused(refused);
        }

        if (editable.Count == 0)
        {
            await transaction.RollbackAsync(ct);
            return Done(lineIds, refused, [], [], null, [], amounts);
        }

        // Level 4: the entries, through Time & Expense, in its transaction.
        var ownMatters = me is { } self ? allowed.Where(a => sections[a.Position].ReviewerProfessionalId == self).Select(a => a.MatterId).ToHashSet() : [];
        var now = clock.Now;
        var edit = new PrebillEdit(action,
            [.. editable.Select(l => new PrebillEditItem(l.SourceId, request.EntryVersions?.GetValueOrDefault(l.Id) is { } v and > 0 ? v : null,
                l.HasOriginals ? new PrebillEntryOriginal(l.OriginalMinutes, l.OriginalBillable ?? true, l.OriginalBilledAsId ?? l.BilledAsId!.Value, l.OriginalDay ?? l.Day,
                    l.OriginalActivityTypeId ?? Guid.Empty, header.GeneratedAt) : null)
            {
                Minutes = plan?.Minutes.GetValueOrDefault(l.Id),
                SetsMinutes = plan is not null,
            })],
            header.Number, key ?? Guid.NewGuid().ToString(), actor.Login, now, me, ownMatters, Clean(request.Justification), request.Minutes, request.Billable,
            request.Narrative, request.ProfessionalId, request.Day, request.ActivityTypeId)
        {
            RestoreFields = RestorePermissionOf.Where(p => actor.Can(p.Value)).Select(p => p.Key).ToHashSet(),
            OnlyFields = request.Fields is { Count: > 0 } only ? only.ToHashSet(StringComparer.Ordinal) : null,
            Source = plan?.Source,
        };
        var answers = (await items.ReviewEditAsync(edit, transaction.GetDbTransaction(), ct)).ToDictionary(a => a.EntryId);
        var done = new List<(PrebillLine Line, PrebillEntryFacts Before, PrebillEntryFacts After)>();
        var backToOriginal = new HashSet<Guid>();
        foreach (var line in editable)
        {
            var answer = answers[line.SourceId];
            if (answer.Ok)
            {
                done.Add((line, answer.Before!, answer.After!));
                if (answer.BackToOriginal)
                {
                    backToOriginal.Add(line.Id);
                }

                if (answer.Kept is { Count: > 0 } k)
                {
                    kept[line.Id] = k;
                }
            }
            else
            {
                refused[line.Id] = (answer.Code!, answer.Message!);
            }
        }

        if (plan is not null && refused.Count > 0)
        {
            // Edit Total and undo are all or nothing: a total reached on some lines only would be neither the target nor the past.
            await transaction.RollbackAsync(ct);
            return PlanRefused(refused);
        }

        // Levels 5-8: the valuations, the lines, and the layers.
        var terms = PrebillMathTerms.FromJson(header.MathTerms!);
        var changes = new List<(GroupedLine? Before, GroupedLine? After)>();
        var professionalChanges = new List<(ProfessionalLine? Before, ProfessionalLine? After)>();
        var acted = ActedOn(action);
        var editedLines = new Dictionary<int, int>(); // by section position: lines edited now minus before (ux-v2 §8)
        void Count(PrebillLine line, bool was) =>
            editedLines[line.MatterPosition] = editedLines.GetValueOrDefault(line.MatterPosition) + (line.Edited ? 1 : 0) - (was ? 1 : 0);
        if (Valued.Contains(action) && done.Count > 0)
        {
            var valued = await ValueAsync(done.Select(d => (d.Line.SourceId, d.After)).ToList(), ct);
            var problems = done.Where(d => Problem(valued[d.Line.SourceId].Result, d.Line, header.Currency) is not null).ToList();
            if (problems.Count > 0 && plan is not null)
            {
                foreach (var p in problems)
                {
                    refused[p.Line.Id] = Problem(valued[p.Line.SourceId].Result, p.Line, header.Currency)!.Value;
                }

                await transaction.RollbackAsync(ct);
                return PlanRefused(refused);
            }

            if (problems.Count > 0)
            {
                // Nothing of a line with an unrated valuation is saved (§3.1): roll the act back and run it again without them.
                foreach (var p in problems)
                {
                    refused[p.Line.Id] = Problem(valued[p.Line.SourceId].Result, p.Line, header.Currency)!.Value;
                }

                await transaction.RollbackAsync(ct);
                return null;
            }

            await SaveValuationsAsync(valued, now, ct);
            foreach (var (line, before, after) in done)
            {
                var result = valued[line.SourceId].Result;
                var currency = result.Currency ?? line.RateCurrency ?? header.Currency;
                var counted = ProfessionalLine.Of(line);
                var old = line.State == PrebillLineState.Billable
                    ? new GroupedLine(PrebillRecompute.KeyOf(terms, line.MatterId, line.BilledAsId ?? Guid.Empty, line.Rate ?? 0m, line.InvoiceCategoryId, line.RateCurrency ?? header.Currency, line.Factor, line.Day), line.Minutes ?? 0, line.Value)
                    : null;
                var (minutesWere, valueWas) = (line.Minutes ?? 0, line.Value);
                var was = line.Revise(FactsOf(before), FactsOf(after), acted, backToOriginal.Contains(line.Id), result.CategoryId, result.InvoiceCategoryId,
                    result.Rate, currency, result.Value, result.Fingerprint, after.ReviewState);
                if (plan is not null)
                {
                    planned.Add(new PlannedLine(line.Id, line.SourceId, line.MatterId, minutesWere, line.Minutes ?? 0, valueWas, line.Value, line.Factor,
                        line.State == PrebillLineState.Billable ? PrebillRecompute.KeyOf(terms, line.MatterId, line.BilledAsId!.Value, line.Rate!.Value, line.InvoiceCategoryId, currency, line.Factor, line.Day).Group : null,
                        after.Version));
                }

                Count(line, was);

                var @new = line.State == PrebillLineState.Billable
                    ? new GroupedLine(PrebillRecompute.KeyOf(terms, line.MatterId, line.BilledAsId!.Value, line.Rate!.Value, line.InvoiceCategoryId, currency, line.Factor, line.Day), line.Minutes ?? 0, line.Value)
                    : null;
                if (old != @new)
                {
                    changes.Add((old, @new));
                }

                if (ProfessionalLine.Of(line) is var countedNow && countedNow != counted)
                {
                    professionalChanges.Add((counted, countedNow));
                }
            }
        }
        else
        {
            foreach (var (line, before, after) in done)
            {
                Count(line, line.Touch(FactsOf(before), FactsOf(after), acted, backToOriginal.Contains(line.Id), after.ReviewState));
            }
        }

        if (done.Count == 0)
        {
            await transaction.RollbackAsync(ct);
            return Done(lineIds, refused, [], [], null, [], amounts);
        }

        var befores = sections.Values.ToDictionary(s => s.MatterId, s => new { s.FeesGross, s.Discounts, s.FeesNet });
        // The per-Professional totals by difference, under the sections' locks, saved with the lines (ux-v2 §3.1).
        await ProfessionalTotalWrites.ApplyAsync(db, prebillId, professionalChanges, now, ct);
        await db.SaveChangesAsync(ct);
        var applied = changes.Count > 0 ? await recompute.ApplyAsync(prebillId, changes, ct, editedLines) : await recompute.TouchAsync(prebillId, ct, editedLines);
        if (applied is not RecomputeDone recomputed)
        {
            throw new InvalidOperationException("The recompute refused after the lock.");
        }

        // The first edit starts the section's review (§3.2: Pendente → Em revisão, as LegalDesk 12 RevisaoIniciada).
        var touched = done.Select(d => d.Line.MatterPosition).Distinct().ToList();
        await db.PrebillMatters.Where(s => s.PrebillId == prebillId && touched.Contains(s.Position) && s.State == PrebillSectionState.Pending)
            .ExecuteUpdateAsync(u => u.SetProperty(s => s.State, PrebillSectionState.InReview), ct);
        var states = sections.Values.ToDictionary(s => s.Position, s => s.State == PrebillSectionState.Pending && touched.Contains(s.Position) ? PrebillSectionState.InReview : s.State);

        // Step 7: the act's event (the counts, and each touched section's totals before → after) and the request's answer.
        // The detail column holds 2,000 characters: the first sections only (an act over many Matters names how many).
        var recorded = PrebillEvent.Record(prebillId, PrebillEventKind.Edited, actor.Login, now, header.Version, Clean(request.Justification),
            JsonSerializer.Serialize(new
            {
                action = plan?.Source ?? action,
                lines = done.Count,
                refused = refused.Count,
                matters = recomputed.Sections.Count,
                requestKey = key,
                plan = plan?.Detail,
                sections = recomputed.Sections.Take(EventSections).Select(s => new
                {
                    s.MatterId,
                    before = befores.GetValueOrDefault(s.MatterId),
                    after = s.SpreadPending ? null : new { s.FeesGross, s.Discounts, s.FeesNet },
                }),
            }, Json));
        db.PrebillEvents.Add(recorded);
        PlannedEventId = recorded.Id;
        var lineIdsDone = done.Select(d => d.Line.Id).ToList();
        var sectionViews = recomputed.Sections.Select(s => new ReviewSectionView(s.MatterId, s.Position, s.ContentVersion, s.AmountsVersion, states[s.Position], s.Lines, s.Minutes,
            amounts ? s.FeesGross : null, amounts ? s.Discounts : null, amounts ? s.FeesNet : null, s.SpreadPending, s.EditedLines)).ToList();
        var totals = recomputed.Totals;
        var totalsView = new ReviewTotalsView(amounts ? totals.FeesGross : null, amounts ? totals.Discounts : null, amounts ? totals.FeesNet : null, amounts ? totals.Total : null,
            totals.Lines, totals.Minutes, totals.Recalculating);
        var payors = amounts ? recomputed.Payors : [];
        if (plan is { Preview: true })
        {
            // A preview runs the act and rolls it back: the same code computes what applying would give, and nothing is kept (§3.8.6).
            await transaction.RollbackAsync(ct);
            db.ChangeTracker.Clear();
            return Done(lineIds, refused, [], sectionViews, totalsView, payors, amounts);
        }

        if (plan?.Record is { } record && key is not null && hash is not null)
        {
            requests.Record(prebillId, key, hash, 200, record(new PlannedAct(sectionViews, totalsView, [.. payors], [.. planned], recorded.Id)));
        }
        else if (key is not null && hash is not null)
        {
            // The replay answers the outcomes and amounts as they were; the lines are read again when it is replayed.
            requests.Record(prebillId, key, hash, 200, JsonSerializer.Serialize(new Recorded(Outcomes(lineIds, refused), lineIdsDone, sectionViews, totalsView, [.. payors]), Json));
        }

        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        await recompute.AfterCommitAsync(prebillId, recomputed, actor.Login, CancellationToken.None);
        var views = await reads.LinesByIdAsync(prebillId, lineIdsDone, actor, CancellationToken.None);
        return Done(lineIds, refused, views, sectionViews, totalsView, payors, amounts);
    }

    /// <summary>The day's guards (§3.4 "Day"): inside the Pre-bill's fees period, a month this arrangement covers for the Matter, and the Matter's close date.</summary>
    private async Task DayRefusalsAsync(Guid arrangementId, DateOnly? from, DateOnly to, DateOnly day, IEnumerable<PrebillLine> lines, Dictionary<Guid, (string, string)> refused, Actor actor, CancellationToken ct)
    {
        var list = lines.ToList();
        var notInPeriod = ("not-in-period", "Choose a day inside this prebill's period, in a month its billing arrangement covers for the Matter.");
        if (day > to || (from is { } f && day < f))
        {
            foreach (var line in list)
            {
                refused[line.Id] = notInPeriod;
            }

            return;
        }

        var month = Months.Start(day);
        var matterIds = list.Select(l => l.MatterId).Distinct().ToList();
        var covered = await db.Coverage.AsNoTracking()
            .Where(c => c.ArrangementId == arrangementId && matterIds.Contains(c.MatterId) && c.ItemKind == ItemKind.Fees && c.FromMonth <= month && (c.ToMonth == null || c.ToMonth >= month))
            .Select(c => c.MatterId).Distinct().ToListAsync(ct);
        var summaries = await matters.GetAsync(matterIds, ct);
        foreach (var line in list)
        {
            if (!covered.Contains(line.MatterId))
            {
                refused[line.Id] = notInPeriod;
            }
            else if (summaries.GetValueOrDefault(line.MatterId) is { Closed: true, ClosedOn: { } closedOn } && day > closedOn && !actor.Can(Permissions.TimeEntriesClosedMatter))
            {
                refused[line.Id] = ("matter-closed", "This Matter is closed: it accepts time only up to its close date.");
            }
        }
    }

    /// <summary>Values the edited entries with the engine, from their facts after the edit (the inputs the worker reads), in memory.</summary>
    private async Task<Dictionary<Guid, (ValuationResult Result, bool Billable)>> ValueAsync(IReadOnlyList<(Guid EntryId, PrebillEntryFacts Facts)> entries, CancellationToken ct)
    {
        var rounding = BillingSettings.Of(await settings.GetAsync(ct));
        var context = await loader.LoadAsync([.. entries.Select(e => e.Facts.MatterId).Distinct()], ct);
        var history = await periods.CategoriesAsync([.. entries.Select(e => e.Facts.BilledAsProfessionalId).Distinct()], ct);
        var valued = new Dictionary<Guid, (ValuationResult, bool)>(entries.Count);
        foreach (var (id, f) in entries)
        {
            var category = history.TryGetValue(f.BilledAsProfessionalId, out var ps) ? PeriodCategory.For(ps, f.Day) : null;
            valued[id] = (ValuationEngine.Evaluate(new(f.BilledAsProfessionalId, category, f.MatterId, f.Day, f.BillableMinutes, f.Billable), context, rounding), f.Billable);
        }

        return valued;
    }

    /// <summary>
    /// The new current valuations and their history rows (ADR-0041 §2), in the act's transaction. Unlike the revaluation worker this takes
    /// no arrangement lock (level 1, below the sections this act holds): these entries are on this Pre-bill, so no unit can be building
    /// them, and the Pre-bill's "values changed" is not raised for its own edit. The worker's message for the entry change then finds the
    /// fingerprint unchanged and does nothing.
    /// </summary>
    private async Task SaveValuationsAsync(Dictionary<Guid, (ValuationResult Result, bool Billable)> valued, DateTimeOffset now, CancellationToken ct)
    {
        var ids = valued.Keys.ToList();
        var stored = await db.Valuations.Where(v => ids.Contains(v.TimeEntryId)).ToDictionaryAsync(v => v.TimeEntryId, ct);
        foreach (var (id, (result, _)) in valued)
        {
            if (!stored.TryGetValue(id, out var current))
            {
                db.Valuations.Add(TimeEntryValuation.From(id, result, ValuationState.Current, Cause, now));
            }
            else if (current.Fingerprint != result.Fingerprint)
            {
                db.ValuationChanges.Add(TimeEntryValuationChange.Of(current, Cause, now));
                current.Apply(result, ValuationState.Current, Cause, now);
            }
        }
    }

    /// <summary>A valuation the line can't take, as a Billing Issue code (§3.1): no rate, no Professional Period, another currency.</summary>
    /// <remarks>A line keeps the Exchange Rate frozen for its currency as its factor (billing-methods-m3b.md §3.4): a change of currency,
    /// a stated one or the Pre-bill's (no currency), is refused, so no line is ever billed at another currency's factor.</remarks>
    private static (string Code, string Message)? Problem(ValuationResult result, PrebillLine line, string prebillCurrency) => result switch
    {
        { Problem: "no-category" } => ("missing-professional-period", "The Professional has no Category for that month, so the time can't be valued."),
        { Problem: "no-rate-terms" } => ("missing-rate-table", "The Matter has no rate table, so the time can't be valued."),
        { Problem: not null } => ("missing-rate", "No rate applies to this Professional on this Matter, so the time can't be valued."),
        _ when (line.RateCurrency ?? prebillCurrency) != (result.Currency ?? prebillCurrency) =>
            ("rate-currency-changed", "This change would bill the line in another currency: generate the prebill again instead."),
        _ => null,
    };

    /// <summary>An entry's facts as a line keeps and compares them (its originals at its first edit, ux-v2 §8).</summary>
    private static PrebillLineFacts FactsOf(PrebillEntryFacts f) => new(
        f.BillableMinutesSet, f.BillableMinutes, f.ProductiveMinutesSet, f.WorkedMinutes, f.Billable, f.BilledAsProfessionalId, f.Day, f.ActivityTypeId, PrebillLineFacts.HashOf(f.Narrative));

    /// <summary>The fields an act changes that a line can't compare when its originals predate the Narrative's hash.</summary>
    private static PrebillLineChanges ActedOn(string action) => action switch
    {
        PrebillEditActions.EditNarrative => PrebillLineChanges.Narrative,
        PrebillEditActions.SetProductiveTime => PrebillLineChanges.ProductiveMinutes,
        _ => PrebillLineChanges.None,
    };

    private static ReviewEditOutcome? Validate(ReviewEditRequest request)
    {
        if (request.Action is not { } action || !PermissionOf.ContainsKey(action))
        {
            return Problem("action", "invalid-action", $"Choose one of: {string.Join(", ", PrebillEditActions.All)}.");
        }

        if (request.LineIds is not { Count: > 0 } ids)
        {
            return Problem("lineIds", "required", "Choose the lines.");
        }

        if (ids.Distinct().Count() > MaxLines)
        {
            return Problem("lineIds", "too-many", $"At most {MaxLines} lines at once.");
        }

        if (request.Justification?.Trim().Length > JustificationMaxLength)
        {
            return Problem("justification", "too-long", $"At most {JustificationMaxLength} characters.");
        }

        if (request.Fields is { Count: > 0 } fields
            && (action != PrebillEditActions.RestoreOriginal || fields.Any(f => !RestorePermissionOf.ContainsKey(f))))
        {
            return Problem("fields", "invalid-fields", $"Fields go only with {PrebillEditActions.RestoreOriginal}, among: {string.Join(", ", RestorePermissionOf.Keys)}.");
        }

        return action switch
        {
            PrebillEditActions.EditNarrative when request.Narrative is null => Problem("narrative", "required", "Describe the work done."),
            PrebillEditActions.SetBilledAs when request.ProfessionalId is null => Problem("professionalId", "required", "Choose the Professional the time is billed as."),
            PrebillEditActions.SetDay when request.Day is null => Problem("day", "required", "Choose the day."),
            PrebillEditActions.SetActivityType when request.ActivityTypeId is null => Problem("activityTypeId", "required", "Choose the activity type."),
            PrebillEditActions.SetBillable when request.Billable is null => Problem("billable", "required", "Say whether the time is billable."),
            PrebillEditActions.SetBillableTime or PrebillEditActions.SetProductiveTime when request.Minutes is < 0 or > Durations.MinutesPerDay =>
                Problem("minutes", "out-of-range", $"From 0 to {Durations.MinutesPerDay} minutes."),
            _ => null,
        };
    }

    /// <summary>A retried request (§3.8.3): the outcomes and amounts it answered, and its lines as they are now.</summary>
    public async Task<ReviewEditOutcome> ReplayAsync(Guid prebillId, ReviewRequestSeen seen, Actor actor, CancellationToken ct)
    {
        if (seen is not ReviewRequestReplay replay)
        {
            return Problem("Idempotency-Key", ReviewRequestKeyReused.Code, "This Idempotency-Key was used for another request.");
        }

        var recorded = JsonSerializer.Deserialize<Recorded>(replay.Outcome, Json)!;
        var lines = await reads.LinesByIdAsync(prebillId, recorded.Done, actor, ct);
        return new(ReviewEditStatus.Ok, new ReviewEditResult(recorded.Results, recorded.Done.Count, lines, recorded.Sections, recorded.Totals, recorded.Payors));
    }

    private ReviewEditOutcome Done(
        IReadOnlyList<Guid> lineIds, IReadOnlyDictionary<Guid, (string Code, string Message)> refused, IReadOnlyList<PrebillLineView> lines, IReadOnlyList<ReviewSectionView> sections,
        ReviewTotalsView? totals, IReadOnlyList<PayorTotalChange> payors, bool amounts)
    {
        var outcomes = Outcomes(lineIds, refused);
        return new(ReviewEditStatus.Ok, new ReviewEditResult(outcomes, outcomes.Count(o => o.Ok), lines, sections, totals, amounts ? payors : []));
    }

    private List<ReviewLineOutcome> Outcomes(IReadOnlyList<Guid> lineIds, IReadOnlyDictionary<Guid, (string Code, string Message)> refused) =>
        [.. lineIds.Select(id => refused.TryGetValue(id, out var r) ? new ReviewLineOutcome(id, false, r.Code, r.Message)
            : new ReviewLineOutcome(id, true, null, null, kept.GetValueOrDefault(id)))];

    private static ReviewEditOutcome Problem(string path, string code, string message) => new(ReviewEditStatus.Invalid, Code: code, Message: message, Path: path);

    private static string? Clean(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();

    /// <summary>How many touched sections an act's event names (its detail column holds 2,000 characters).</summary>
    private const int EventSections = 8;

    /// <summary>
    /// Edit Total's and undo's act (§3.5, §3.8.7) through this pipeline, all or nothing: each line gets its own Billable Time
    /// (<see cref="TimePlan.Minutes"/>, by line id; null follows the Worked Time), with <c>set-billable-time</c>'s Permission, locks,
    /// history, valuation and recompute. A refusal of any line rolls everything back (409 <c>edit-total-refused</c> with the lines);
    /// <see cref="TimePlan.Preview"/> rolls back at the end and answers what applying would give.
    /// </summary>
    public async Task<ReviewEditOutcome> ApplyPlanAsync(
        Guid prebillId, TimePlan plan, IReadOnlyDictionary<Guid, int> sectionVersions, string? justification, Actor actor, string? key, string? hash, CancellationToken ct)
    {
        var lineIds = plan.Minutes.Keys.ToList();
        var placed = await db.PrebillLines.AsNoTracking().Where(l => l.PrebillId == prebillId && lineIds.Contains(l.Id))
            .Select(l => new { l.Id, l.MatterId, l.MatterPosition, l.Kind }).ToListAsync(ct);
        var refused = new Dictionary<Guid, (string Code, string Message)>();
        foreach (var id in lineIds.Where(id => placed.All(p => p.Id != id)))
        {
            refused[id] = ("not-found", "This line isn't on this prebill.");
        }

        if (refused.Count > 0)
        {
            return PlanRefused(refused);
        }

        if (placed.Select(p => p.MatterId).Concat(plan.Guard?.Select(g => g.MatterId) ?? []).Distinct().FirstOrDefault(m => !sectionVersions.ContainsKey(m)) is var missing
            && missing != Guid.Empty)
        {
            return Problem("sectionVersions", "section-version-required", "Send the version of every section you edit, as you read it.");
        }

        var request = new ReviewEditRequest(PrebillEditActions.SetBillableTime, lineIds, sectionVersions, Justification: justification,
            EntryVersions: plan.EntryVersions);
        var me = await professionals.OfLoginAsync(actor.Login, ct);
        db.ChangeTracker.Clear();
        try
        {
            return await AttemptAsync(prebillId, PrebillEditActions.SetBillableTime, request, lineIds, [.. placed.Select(l => (l.Id, l.MatterId, l.MatterPosition))],
                refused, sectionVersions, actor, me, key, hash, ct, plan) ?? throw new InvalidOperationException("An all-or-nothing act doesn't retry.");
        }
        catch (Exception e) when (e is PrebillBusyException or DbUpdateConcurrencyException)
        {
            db.ChangeTracker.Clear();
            return new(ReviewEditStatus.Conflict, Code: PrebillBusyException.Code, Message: "Another reviewer is saving; try again.");
        }
    }

    /// <summary>The lines an all-or-nothing act changed (preview or applied), as the last <see cref="ApplyPlanAsync"/> left them.</summary>
    public IReadOnlyList<PlannedLine> PlannedLines => planned;

    /// <summary>The event the last applied <see cref="ApplyPlanAsync"/> recorded (undo names it).</summary>
    public Guid? PlannedEventId { get; private set; }

    private readonly List<PlannedLine> planned = [];

    private static ReviewEditOutcome PlanRefused(IReadOnlyDictionary<Guid, (string Code, string Message)> refused) =>
        new(ReviewEditStatus.Conflict, Code: EditTotalRefused, Message: "Some lines can't take their share, so nothing was changed.")
        {
            Lines = [.. refused.Select(r => new ReviewLineOutcome(r.Key, false, r.Value.Code, r.Value.Message))],
        };

    public const string EditTotalRefused = "edit-total-refused";

    /// <summary>Per line, the fields <i>Voltar ao original</i> left as they were for want of a Permission (this act only).</summary>
    private readonly Dictionary<Guid, IReadOnlyList<string>> kept = [];

    private sealed record Recorded(
        IReadOnlyList<ReviewLineOutcome> Results, IReadOnlyList<Guid> Done, IReadOnlyList<ReviewSectionView> Sections, ReviewTotalsView Totals, IReadOnlyList<PayorTotalChange> Payors);

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() } };
}
