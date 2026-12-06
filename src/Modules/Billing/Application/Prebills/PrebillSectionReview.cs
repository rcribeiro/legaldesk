using System.Text.Json;
using LegalDesk.Modules.Billing.Domain;
using LegalDesk.Modules.Billing.Infrastructure;
using LegalDesk.Modules.TimeExpense.Contracts;
using LegalDesk.Platform.Identity.Contracts;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace LegalDesk.Modules.Billing.Application.Prebills;

/// <summary>What a section act does (docs/specs/prebill-review.md §3.2).</summary>
public enum SectionAction
{
    Conclude,
    Reopen,
    Return,
    Delegate,
    NextReviewer,
    PreviousReviewer,
    Assume,

    /// <summary><i>Pedir segunda revisão</i> (owner decision 2026-12-04): another reviewer reviews the section after the current one.</summary>
    SecondReview,
}

/// <summary>What the User sent with a section act. <paramref name="ContentVersion"/>: the section's version as read (null: don't check).</summary>
public sealed record SectionActRequest(int? ContentVersion = null, string? Restriction = null, string? Instruction = null, Guid? ProfessionalId = null, string? Reason = null);

/// <summary>How a section act ended, for the HTTP answer.</summary>
public enum SectionActStatus
{
    Ok,
    NotFound,
    Forbidden,
    Conflict,
    Invalid,
}

/// <summary>One section's answer: its row after the act and the Pre-bill's state, or a code (prebill-review §3.14).</summary>
public sealed record SectionActResult(Guid MatterId, SectionActStatus Status, string? Code, string? Message, PrebillSectionReviewView? Review, PrebillState? PrebillState, int? ContentVersion = null)
{
    public bool Ok => Status == SectionActStatus.Ok;
}

/// <summary>The sections a bulk act names: ids (≤ 500), or the Casos tab's filter with the count the User saw.</summary>
public sealed record SectionSelection(IReadOnlyList<Guid>? MatterIds, string? State, string? Reviewer, int? ExpectedCount);

/// <summary>A bulk act's answer: one result per section, in position order.</summary>
public sealed record SectionBulkResult(IReadOnlyList<SectionActResult> Items, int Done, int Refused);

/// <summary>
/// The section review of a Pre-bill (docs/specs/prebill-review.md §3.2, §3.3): conclude (with or without restrictions), reopen, return
/// to the reviewer, delegate, take over (<i>Assumir</i>), and move along the reviewer flow; one section, many, or every section matching
/// the Casos tab's filter, each in its own transaction and answered on its own; and ask for a second review of one section.
/// <para>
/// <b>Who reviews</b> (owner decision 2026-12-04): the Section Reviewer acts on their section only when their Active Profile grants
/// <c>prebills.review-own</c> (or <c>prebills.review-edit</c>), checked at each act; a delegation, <i>Assumir</i>, a second review or a
/// move along the flow goes only to a User whose Profiles grant one of them (<see cref="PrebillReviewerRights"/>).
/// </para>
/// <para>
/// <b>Locks</b> (§3.8.8). An act locks its own section (level 3) and, when it changes the open-section counters, the totals row last
/// (level 8): those counters are the one place every act meets, so exactly one act sees the last section close. The header (level 2) is
/// locked first only when the act changes the roll-up (<i>Em revisão</i> ⇄ <i>Revisada</i>); an act that found out only at level 8
/// that it does rolls back and runs again with the header. Concluding marks the section's Pending entries Reviewed (level 4) through
/// Time &amp; Expense.
/// </para>
/// </summary>
internal sealed class PrebillSectionReview(
    BillingDbContext db, IPrebillItems items, IProfessionalDirectory professionals, PrebillService reads, PrebillReviewRequests requests, BillingClock clock,
    PrebillReviewOptions options, PrebillRespreadKick kick, PrebillReviewerRights rights)
{
    /// <summary>The review state's parts as the lines keep them (<c>approval/billingReview</c>, <see cref="PrebillLine.ReviewState"/>).</summary>
    private const string PendingReview = "Pending";

    private const string ReviewedReview = "Reviewed";

    private const string RejectedApproval = "Rejected";

    public const int MaxBulk = 500;

    /// <summary>The most lines one bulk conclusion marks Reviewed in the request (<see cref="PrebillReviewOptions.MaxBulkConcludeLines"/>).</summary>
    public int MaxBulkConcludeLines => options.MaxBulkConcludeLines;
    public const int ReasonMaxLength = 500;

    public const string NotInReview = PrebillRecompute.NotInReview;
    public const string Recalculating = "recalculating";
    public const string InvalidState = "invalid-state";
    public const string Stale = "stale";

    /// <summary>The Section Reviewer's Active Profile no longer grants <c>prebills.review-own</c> (owner decision 2026-12-04).</summary>
    public const string ReviewNotPermitted = "review-not-permitted";

    /// <summary>One section; <paramref name="idempotencyKey"/> replays an answer already given (§3.8.3).</summary>
    public async Task<SectionActResult> ActAsync(Guid prebillId, Guid matterId, SectionAction action, SectionActRequest request, Actor actor, string? idempotencyKey, CancellationToken ct)
    {
        var problem = Validate(action, request);
        if (problem is not null)
        {
            return problem with { MatterId = matterId };
        }

        var hash = PrebillReviewRequests.Hash(JsonSerializer.Serialize(new { action, matterId, request }));
        if (!string.IsNullOrEmpty(idempotencyKey) && await requests.SeenAsync(prebillId, idempotencyKey, hash, ct) is { } seen)
        {
            return seen switch
            {
                ReviewRequestReplay replay => JsonSerializer.Deserialize<SectionActResult>(replay.Outcome, Json)!,
                _ => new SectionActResult(matterId, SectionActStatus.Invalid, ReviewRequestKeyReused.Code, "This Idempotency-Key was used for another request.", null, null),
            };
        }

        var me = await professionals.OfLoginAsync(actor.Login, ct);
        var target = await TargetAsync(action, request, me, ct);
        if (target.Problem is { } refused)
        {
            return refused with { MatterId = matterId };
        }

        try
        {
            var result = await RunAsync(prebillId, matterId, action, request, actor, me, target.Id, idempotencyKey, hash, ct);
            if (result.Code == Recalculating)
            {
                await kick.KickAsync(prebillId, actor.Login, ct); // the amounts it waits for always have a job (§3.8.4)
            }

            return result;
        }
        catch (DbUpdateException e) when (PrebillReviewRequests.IsDuplicate(e) && !string.IsNullOrEmpty(idempotencyKey))
        {
            // A retry of the same request committed first: answer what it answered.
            db.ChangeTracker.Clear();
            if (await requests.SeenAsync(prebillId, idempotencyKey, hash, ct) is ReviewRequestReplay replay)
            {
                return JsonSerializer.Deserialize<SectionActResult>(replay.Outcome, Json)!;
            }

            throw;
        }
    }

    /// <summary>Many sections (≤ 500, or every section matching the filter, counted first): each in its own transaction.</summary>
    public async Task<Outcome<SectionBulkResult>> BulkAsync(Guid prebillId, SectionAction action, SectionSelection selection, SectionActRequest request, Actor actor, CancellationToken ct)
    {
        if (action is not (SectionAction.Conclude or SectionAction.Delegate or SectionAction.Return or SectionAction.Reopen))
        {
            return Outcome<SectionBulkResult>.Invalid("action", "invalid-action", "Choose conclude, reopen, return or delegate.");
        }

        if (Validate(action, request) is { } problem)
        {
            return Outcome<SectionBulkResult>.Invalid(problem.Code == "professional-required" ? "professionalId" : "request", problem.Code!, problem.Message!);
        }

        if (!await db.Prebills.AsNoTracking().AnyAsync(p => p.Id == prebillId, ct))
        {
            return Outcome<SectionBulkResult>.Missing();
        }

        var me = await professionals.OfLoginAsync(actor.Login, ct);
        List<Guid> ids;
        if (selection.MatterIds is { } named)
        {
            if (named.Count is 0 or > MaxBulk)
            {
                return Outcome<SectionBulkResult>.Invalid("matterIds", "matter-ids-count", $"Choose between 1 and {MaxBulk} sections.");
            }

            ids = named.Distinct().ToList();
        }
        else
        {
            var filtered = reads.SectionFilter(prebillId, selection.State, selection.Reviewer, me);
            if (filtered.Value is not { } query)
            {
                return Outcome<SectionBulkResult>.Invalid(filtered.Problems);
            }

            ids = await query.OrderBy(s => s.Position).Select(s => s.MatterId).Take(MaxBulk + 1).ToListAsync(ct);
            if (ids.Count > MaxBulk)
            {
                return Outcome<SectionBulkResult>.Invalid("filter", "too-many", $"More than {MaxBulk} sections match: narrow the filter.");
            }

            if (selection.ExpectedCount is { } expected && expected != ids.Count)
            {
                return new(default, [new("expectedCount", "counts-changed", $"{ids.Count} sections match now, not {expected}. Check them again.")], Stale: true);
            }
        }

        var target = await TargetAsync(action, request, me, ct);
        if (target.Problem is { } refused)
        {
            return Outcome<SectionBulkResult>.Invalid("professionalId", refused.Code!, refused.Message!);
        }

        // In position order (§3.8.8: a level's rows in key order), one transaction each; the version is never checked in bulk.
        var chosen = await db.PrebillMatters.AsNoTracking().Where(s => s.PrebillId == prebillId && ids.Contains(s.MatterId))
            .Select(s => new { s.MatterId, s.Position, s.Lines }).ToListAsync(ct);
        var lines = chosen.Sum(s => (long)s.Lines);
        if (action == SectionAction.Conclude && lines > MaxBulkConcludeLines)
        {
            return Outcome<SectionBulkResult>.Invalid("matterIds", "too-many-lines",
                $"These sections have {lines} lines; conclude at most {MaxBulkConcludeLines} lines at once: choose fewer sections.");
        }

        var positions = chosen.ToDictionary(s => s.MatterId, s => s.Position);
        var results = new List<SectionActResult>(ids.Count);
        foreach (var matterId in ids.OrderBy(i => positions.GetValueOrDefault(i, int.MaxValue)))
        {
            db.ChangeTracker.Clear();
            results.Add(await RunAsync(prebillId, matterId, action, request with { ContentVersion = null }, actor, me, target.Id, null, null, ct));
        }

        if (results.Any(r => r.Code == Recalculating))
        {
            await kick.KickAsync(prebillId, actor.Login, ct);
        }

        return Outcome<SectionBulkResult>.Ok(new SectionBulkResult(results, results.Count(r => r.Ok), results.Count(r => !r.Ok)));
    }

    private async Task<SectionActResult> RunAsync(
        Guid prebillId, Guid matterId, SectionAction action, SectionActRequest request, Actor actor, Guid? me, Guid? target, string? key, string? hash, CancellationToken ct)
    {
        // Without a lock: whether the act may change the roll-up, so the header is locked first (level 2 before 3). A race that this
        // read misses is found at level 8 and the act runs again with the header.
        var pre = await (from s in db.PrebillMatters.AsNoTracking()
                         join t in db.PrebillTotals.AsNoTracking() on s.PrebillId equals t.PrebillId
                         join p in db.Prebills.AsNoTracking() on s.PrebillId equals p.Id
                         where s.PrebillId == prebillId && s.MatterId == matterId
                         select new { s.Position, s.State, t.OpenSections, Header = p.State }).FirstOrDefaultAsync(ct);
        if (pre is null)
        {
            return Missing(matterId);
        }

        var open = pre.State is PrebillSectionState.Pending or PrebillSectionState.InReview or PrebillSectionState.Returned;
        var withHeader = action switch
        {
            SectionAction.Conclude => open && pre.OpenSections <= 1,
            SectionAction.Reopen or SectionAction.Return => pre.Header != PrebillState.InReview,
            SectionAction.SecondReview => !open && pre.Header != PrebillState.InReview, // a concluded section is reopened
            _ => false,
        };

        for (var attempt = 0; ; attempt++)
        {
            db.ChangeTracker.Clear();
            try
            {
                var outcome = await AttemptAsync(prebillId, matterId, pre.Position, action, request, actor, me, target, withHeader, key, hash, ct);
                if (outcome is not null)
                {
                    return outcome;
                }
            }
            catch (PrebillBusyException)
            {
                db.ChangeTracker.Clear();
                return new SectionActResult(matterId, SectionActStatus.Conflict, PrebillBusyException.Code, "Another reviewer is saving; try again.", null, null);
            }

            if (withHeader || attempt > 0)
            {
                throw new InvalidOperationException("A section act asked for the header twice.");
            }

            withHeader = true; // the roll-up changes after all: again, with the header first
        }
    }

    /// <summary>One try in one transaction; null when it must run again with the header locked first.</summary>
    private async Task<SectionActResult?> AttemptAsync(
        Guid prebillId, Guid matterId, int position, SectionAction action, SectionActRequest request, Actor actor, Guid? me, Guid? target, bool withHeader,
        string? key, string? hash, CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        Prebill? locked = null;
        if (withHeader)
        {
            await PrebillLocks.LockTimeoutAsync(db, ct);
            await PrebillLocks.GuardAsync(() => db.Prebills.Where(p => p.Id == prebillId).ExecuteUpdateAsync(u => u.SetProperty(p => p.Version, p => p.Version), ct));
            locked = await db.Prebills.FirstAsync(p => p.Id == prebillId, ct);
        }

        await PrebillLocks.SectionsAsync(db, prebillId, [position], ct);
        var section = await db.PrebillMatters.FirstAsync(s => s.PrebillId == prebillId && s.Position == position, ct);
        // The header's state, re-read under the section's lock (READ COMMITTED): a state change that ends editing locks every section
        // after the header, so it has either committed (seen here) or waits for this act.
        var header = locked is { } h ? new { h.State, h.Number, h.Version }
            : await db.Prebills.AsNoTracking().Where(p => p.Id == prebillId).Select(p => new { p.State, p.Number, p.Version }).FirstAsync(ct);
        if (!PrebillStates.IsOpen(header.State))
        {
            return new SectionActResult(matterId, SectionActStatus.Conflict, NotInReview, "This Pre-bill is no longer in review.", null, header.State);
        }

        if (request.ContentVersion is { } read && read != section.ContentVersion)
        {
            return new SectionActResult(matterId, SectionActStatus.Conflict, Stale, "This section changed since you opened it. Reload it.", null, header.State, section.ContentVersion);
        }

        if (Refusal(action, section, actor, me, target) is { } refusal)
        {
            return refusal with { MatterId = matterId, PrebillState = header.State, ContentVersion = section.ContentVersion };
        }

        // Passing along the flow goes only to someone who may still review (§3.2): their Profile may have changed since generation.
        if (action is SectionAction.NextReviewer or SectionAction.PreviousReviewer)
        {
            var to = section.Flow()[section.ReviewerStep + (action == SectionAction.NextReviewer ? 1 : -1)];
            var person = (await professionals.GetAsync([to], clock.Today, ct)).GetValueOrDefault(to);
            if (person is null || !person.Active || person.Login is null || !await rights.MayReviewAsync(person, ct))
            {
                return new SectionActResult(matterId, SectionActStatus.Conflict, PrebillReviewerRights.NotPermitted,
                    "The reviewer at that step of the flow can no longer review prebills: delegate the section instead.", null, header.State, section.ContentVersion);
            }
        }

        var now = clock.Now;
        var before = section.State;
        var reviewerBefore = section.ReviewerProfessionalId;
        var marked = 0;
        switch (action)
        {
            case SectionAction.Conclude:
                section.Conclude(Clean(request.Restriction), actor.Login, now);
                // Its entries' Billing Review: Pending → Reviewed (§3.1 "Conclusion"; owner default 2026-12-02), level 4.
                var entries = await db.PrebillLines.AsNoTracking()
                    .Where(l => l.PrebillId == prebillId && l.MatterPosition == position && (l.Kind == PrebillLineKind.Time || l.Kind == PrebillLineKind.TimeInFixedFee))
                    .Select(l => l.SourceId).ToListAsync(ct);
                marked = entries.Count == 0 ? 0 : await items.MarkReviewedAsync(entries, $"prebill-conclude:{header.Number}", actor.Login, now, transaction.GetDbTransaction(), ct);
                if (marked > 0)
                {
                    // The lines' mirror of the entries' review state (ux-v2 §11, step 8b2a) follows in the same transaction: the same rows
                    // Time & Expense just marked (Pending and not Rejected), "approval/Pending" → "approval/Reviewed".
                    await db.PrebillLines
                        .Where(l => l.PrebillId == prebillId && l.MatterPosition == position && (l.Kind == PrebillLineKind.Time || l.Kind == PrebillLineKind.TimeInFixedFee)
                            && l.ReviewState != null && l.ReviewState.EndsWith("/" + PendingReview) && !l.ReviewState.StartsWith(RejectedApproval + "/"))
                        .ExecuteUpdateAsync(u => u.SetProperty(l => l.ReviewState, l => l.ReviewState!.Replace("/" + PendingReview, "/" + ReviewedReview)), ct);
                }

                break;
            case SectionAction.Reopen:
                section.Reopen();
                break;
            case SectionAction.Return:
                section.Return(Clean(request.Instruction)!, actor.Login, now);
                break;
            case SectionAction.Delegate:
            case SectionAction.Assume:
                section.Delegate(target!.Value);
                break;
            case SectionAction.NextReviewer:
            case SectionAction.PreviousReviewer:
                _ = section.Move(action == SectionAction.NextReviewer ? 1 : -1);
                break;
            case SectionAction.SecondReview:
                section.RequestSecondReview(target!.Value);
                break;
        }

        // A new Section Reviewer: their name goes on the section for the navigator's sort (ux-v2 §11, step 8b2c), read once here and
        // reused for the answer below, so the act reads no more than before.
        IReadOnlyDictionary<Guid, ProfessionalSummary>? names = null;
        if (section.ReviewerProfessionalId != reviewerBefore)
        {
            names = section.ReviewerProfessionalId is { } named ? await professionals.GetAsync([named], clock.Today, ct) : new Dictionary<Guid, ProfessionalSummary>();
            section.NameReviewer(section.ReviewerProfessionalId is { } who ? names.GetValueOrDefault(who)?.Name : null);
        }

        if (section.ReviewerProfessionalId is { } newReviewer && newReviewer != reviewerBefore
            && !await db.PrebillReviewers.AnyAsync(r => r.PrebillId == prebillId && r.MatterPosition == position && r.ProfessionalId == newReviewer, ct))
        {
            db.PrebillReviewers.Add(PrebillReviewer.Of(prebillId, position, newReviewer));
        }

        db.PrebillEvents.Add(PrebillEvent.Record(prebillId, EventKind(action), actor.Login, now, header.Version, EventReason(action, request),
            EventDetail(action, section, before, reviewerBefore, marked)));
        await db.SaveChangesAsync(ct);

        // Level 8, last: the open and restricted counters by difference; the roll-up when the last section closed or one reopened.
        var dOpen = (section.IsOpen ? 1 : 0) - (IsOpen(before) ? 1 : 0);
        var dRestricted = (section.State == PrebillSectionState.ConcludedWithRestrictions ? 1 : 0) - (before == PrebillSectionState.ConcludedWithRestrictions ? 1 : 0);
        if (options.BeforeTotals is { } hook)
        {
            await hook(matterId, withHeader);
        }

        var state = header.State;
        if (dOpen != 0 || dRestricted != 0)
        {
            await PrebillLocks.GuardAsync(() => db.PrebillTotals.Where(t => t.PrebillId == prebillId).ExecuteUpdateAsync(u => u
                .SetProperty(t => t.OpenSections, t => t.OpenSections + dOpen)
                .SetProperty(t => t.RestrictedSections, t => t.RestrictedSections + dRestricted), ct));
            var totals = await db.PrebillTotals.AsNoTracking().Where(t => t.PrebillId == prebillId)
                .Select(t => new { t.OpenSections, t.RestrictedSections, t.RespreadGeneration, t.CleanGeneration }).FirstAsync(ct);
            // The header's state again, now that this act holds the totals row: every roll-up writes the header while holding that row,
            // so what is read here stays true until this act commits. The read before the counters may be older: a last conclusion
            // that committed in between rolled the header up, and a reopen compared with the old state would leave it Revisada.
            state = locked?.State ?? await db.Prebills.AsNoTracking().Where(p => p.Id == prebillId).Select(p => p.State).FirstAsync(ct);
            var rolled = PrebillStates.RollUp(totals.OpenSections, totals.RestrictedSections);
            if (rolled != state)
            {
                if (locked is null)
                {
                    await transaction.RollbackAsync(ct);
                    return null;
                }

                // The roll-up waits while the amounts that span Matters are behind (§3.8.8: "refused with recalculating while dirty").
                if (rolled != PrebillState.InReview && totals.RespreadGeneration != totals.CleanGeneration)
                {
                    await transaction.RollbackAsync(ct);
                    return new SectionActResult(matterId, SectionActStatus.Conflict, Recalculating, "The amounts are being recalculated; try again in a few seconds.", null, state);
                }

                locked.RollUp(rolled);
                await db.SaveChangesAsync(ct);
                db.PrebillEvents.Add(PrebillEvent.Record(prebillId, PrebillEventKind.RolledUp, actor.Login, now, locked.Version, null,
                    JsonSerializer.Serialize(new { before = state.ToString(), after = rolled.ToString() })));
                state = rolled;
            }
        }

        names ??= section.ReviewerProfessionalId is { } r ? await professionals.GetAsync([r], clock.Today, ct) : new Dictionary<Guid, ProfessionalSummary>();
        var result = new SectionActResult(matterId, SectionActStatus.Ok, null, null, PrebillService.ReviewView(section.State, section.ReviewerProfessionalId, section.Restriction, section.ReturnInstruction, section.ContentVersion, section.ReviewerStep, section.ReviewerFlow, names), state, section.ContentVersion);
        if (key is not null && hash is not null)
        {
            requests.Record(prebillId, key, hash, 200, JsonSerializer.Serialize(result, Json));
        }

        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return result;
    }

    /// <summary>Who may do what (§3.2, §3.13), and in which section states.</summary>
    private static SectionActResult? Refusal(SectionAction action, PrebillMatter section, Actor actor, Guid? me, Guid? target)
    {
        // The Section Reviewer acts as such only while their Active Profile lets them review (owner decision 2026-12-04).
        var named = me is { } m && section.ReviewerProfessionalId == m;
        var reviewer = named && PrebillReviewerRights.ActsAsReviewer(actor);
        SectionActResult Forbidden(string code, string message) => new(section.MatterId, SectionActStatus.Forbidden, code, message, null, null);
        SectionActResult Conflict(string code, string message) => new(section.MatterId, SectionActStatus.Conflict, code, message, null, null);
        SectionActResult? NoRight() => named && !reviewer
            ? Forbidden(ReviewNotPermitted, PrebillReviewerRights.NoReviewRightMessage)
            : null;
        switch (action)
        {
            case SectionAction.Conclude:
                if (!section.IsOpen)
                {
                    return Conflict(InvalidState, "This section is already concluded.");
                }

                if (!reviewer && !actor.Can(Permissions.PrebillsReviewEdit))
                {
                    return NoRight() ?? Forbidden("not-section-reviewer", "Only this section's reviewer, or a User who may review any prebill, can conclude it.");
                }

                // A bulk job or the re-spread is updating it (§3.2: refused while Recalculando).
                return section.SpreadPending ? Conflict(Recalculating, "This section's amounts are being recalculated; try again in a few seconds.") : null;
            case SectionAction.Reopen:
                if (section.IsOpen)
                {
                    return Conflict(InvalidState, "This section is not concluded.");
                }

                return reviewer || actor.Can(Permissions.PrebillsReviewEdit) ? null
                    : NoRight() ?? Forbidden("not-section-reviewer", "Only this section's reviewer, or a User who may review any prebill, can reopen it.");
            case SectionAction.Return:
                if (section.IsOpen)
                {
                    return Conflict(InvalidState, "Only a concluded section can be returned to its reviewer.");
                }

                return actor.Can(Permissions.PrebillsRecall) ? null : Forbidden("recall-not-permitted", "Your profile doesn't allow returning sections to their reviewer.");
            case SectionAction.Delegate:
            case SectionAction.NextReviewer:
            case SectionAction.PreviousReviewer:
            case SectionAction.Assume:
                if (!section.IsOpen)
                {
                    return Conflict(InvalidState, "This section is concluded: reopen it first.");
                }

                if (action == SectionAction.Assume ? !actor.Can(Permissions.PrebillsDelegate) : !reviewer && !actor.Can(Permissions.PrebillsDelegate))
                {
                    return NoRight() ?? Forbidden("delegate-not-permitted", "Your profile doesn't allow moving sections reviewed by someone else.");
                }

                if (target is { } to && to == section.ReviewerProfessionalId)
                {
                    return new(section.MatterId, SectionActStatus.Invalid, "already-reviewer", "This Professional already reviews this section.", null, null);
                }

                if (action is SectionAction.NextReviewer or SectionAction.PreviousReviewer)
                {
                    var flow = section.Flow();
                    var step = section.ReviewerStep + (action == SectionAction.NextReviewer ? 1 : -1);
                    if (step < 0 || step >= flow.Count)
                    {
                        return Conflict(action == SectionAction.NextReviewer ? "no-next-reviewer" : "no-previous-reviewer",
                            action == SectionAction.NextReviewer ? "This section has no next reviewer in its flow." : "This section has no previous reviewer in its flow.");
                    }
                }

                return null;
            case SectionAction.SecondReview:
                // Open or concluded: "a Matter they just reviewed" (§3.2); the Pre-bill being in review is checked by the caller.
                if (!reviewer && !actor.Can(Permissions.PrebillsDelegate))
                {
                    return NoRight() ?? Forbidden("delegate-not-permitted", "Only this section's reviewer, or a User who may reassign reviews, can ask for a second review.");
                }

                if (target is { } second && second == section.ReviewerProfessionalId)
                {
                    return new(section.MatterId, SectionActStatus.Invalid, "already-reviewer", "This Professional already reviews this section.", null, null);
                }

                return section.Flow().Count >= PrebillMatter.MaxFlow && !section.Flow().Contains(target!.Value)
                    ? Conflict("flow-full", $"This section's flow already has {PrebillMatter.MaxFlow} reviewers.")
                    : null;
        }

        return null;
    }

    /// <summary>
    /// The Professional a delegation, <i>Assumir</i> or a second review hands the section to: active, with a User whose Profiles let them
    /// review (§3.2, owner decision 2026-12-04). One read of the Professional, and one of who may review.
    /// </summary>
    private async Task<(Guid? Id, SectionActResult? Problem)> TargetAsync(SectionAction action, SectionActRequest request, Guid? me, CancellationToken ct)
    {
        Guid? id = action switch
        {
            SectionAction.Delegate or SectionAction.SecondReview => request.ProfessionalId,
            SectionAction.Assume => me,
            _ => null,
        };
        if (action is not (SectionAction.Delegate or SectionAction.Assume or SectionAction.SecondReview))
        {
            return (null, null);
        }

        if (id is null)
        {
            return (null, action == SectionAction.Assume
                ? Invalid("not-a-professional", "Only a User who is a Professional can take a section over.")
                : Invalid("professional-required", "Choose who will review it."));
        }

        var found = (await professionals.GetAsync([id.Value], clock.Today, ct)).GetValueOrDefault(id.Value);
        return found switch
        {
            null => (null, Invalid("professional-not-found", "This Professional doesn't exist.")),
            { Active: false } => (null, Invalid("professional-inactive", "This Professional doesn't work for the firm any more.")),
            { Login: null } => (null, Invalid("professional-without-user", "This Professional has no User, so they can't review.")),
            _ when !await rights.MayReviewAsync(found, ct) => (null, Invalid(PrebillReviewerRights.NotPermitted,
                action == SectionAction.Assume
                    ? "Your profiles don't allow reviewing prebills, so you can't take a section over."
                    : "This Professional's profiles don't allow reviewing prebills. Choose someone who may review.")),
            _ => (id, null),
        };
    }

    private static SectionActResult? Validate(SectionAction action, SectionActRequest request)
    {
        var restriction = Clean(request.Restriction);
        var instruction = Clean(request.Instruction);
        var reason = Clean(request.Reason);
        if (action == SectionAction.Conclude && restriction?.Length > PrebillMatter.TextMaxLength)
        {
            return Invalid("restriction-too-long", $"At most {PrebillMatter.TextMaxLength} characters.");
        }

        if (action == SectionAction.Return && instruction is null)
        {
            return Invalid("instruction-required", "Say what the reviewer should change.");
        }

        if (action == SectionAction.Return && instruction!.Length > PrebillMatter.TextMaxLength)
        {
            return Invalid("instruction-too-long", $"At most {PrebillMatter.TextMaxLength} characters.");
        }

        if (action is SectionAction.Delegate or SectionAction.SecondReview && request.ProfessionalId is null)
        {
            return Invalid("professional-required", "Choose who will review it.");
        }

        return reason?.Length > ReasonMaxLength ? Invalid("reason-too-long", $"At most {ReasonMaxLength} characters.") : null;
    }

    private static SectionActResult Invalid(string code, string message) => new(Guid.Empty, SectionActStatus.Invalid, code, message, null, null);

    private static SectionActResult Missing(Guid matterId) => new(matterId, SectionActStatus.NotFound, "not-found", "This section isn't on this Pre-bill.", null, null);

    private static string? Clean(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();

    private static bool IsOpen(PrebillSectionState state) => state is PrebillSectionState.Pending or PrebillSectionState.InReview or PrebillSectionState.Returned;

    private static PrebillEventKind EventKind(SectionAction action) => action switch
    {
        SectionAction.Conclude => PrebillEventKind.SectionConcluded,
        SectionAction.Reopen => PrebillEventKind.SectionReopened,
        SectionAction.Return => PrebillEventKind.SectionReturned,
        SectionAction.SecondReview => PrebillEventKind.SecondReviewRequested,
        _ => PrebillEventKind.ReviewerChanged,
    };

    /// <summary>The event's reason: the restriction, the instruction or the delegation's reason.</summary>
    private static string? EventReason(SectionAction action, SectionActRequest request) => action switch
    {
        SectionAction.Conclude => Clean(request.Restriction),
        SectionAction.Return => Clean(request.Instruction),
        SectionAction.Delegate or SectionAction.SecondReview => Clean(request.Reason),
        _ => null,
    };

    private static string EventDetail(SectionAction action, PrebillMatter section, PrebillSectionState before, Guid? reviewerBefore, int marked) => action switch
    {
        SectionAction.Conclude => JsonSerializer.Serialize(new { matterId = section.MatterId, position = section.Position, before = before.ToString(), after = section.State.ToString(), marked }),
        SectionAction.Reopen or SectionAction.Return => JsonSerializer.Serialize(new { matterId = section.MatterId, position = section.Position, before = before.ToString(), after = section.State.ToString() }),
        SectionAction.SecondReview => JsonSerializer.Serialize(new { matterId = section.MatterId, position = section.Position, from = reviewerBefore, to = section.ReviewerProfessionalId, before = before.ToString(), after = section.State.ToString() }),
        _ => JsonSerializer.Serialize(new { matterId = section.MatterId, position = section.Position, from = reviewerBefore, to = section.ReviewerProfessionalId, how = Kebab(action) }),
    };

    public static string Kebab(SectionAction action) => action switch
    {
        SectionAction.NextReviewer => "next-reviewer",
        SectionAction.PreviousReviewer => "previous-reviewer",
        SectionAction.SecondReview => "second-review",
        _ => action.ToString().ToLowerInvariant(),
    };

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() } };
}
