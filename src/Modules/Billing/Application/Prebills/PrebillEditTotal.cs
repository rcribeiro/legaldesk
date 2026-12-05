using System.Text.Json;
using LegalDesk.Modules.Billing.Domain;
using LegalDesk.Modules.Billing.Infrastructure;
using LegalDesk.Modules.Legal.Contracts;
using LegalDesk.Modules.TimeExpense.Contracts;
using LegalDesk.Platform.Configuration.Contracts;
using LegalDesk.Platform.Identity.Contracts;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Modules.Billing.Application.Prebills;

/// <summary>
/// An Edit Total as sent (docs/specs/prebill-review.md §3.5, §3.14): the scope (<c>line</c>, <c>section</c>, <c>professional</c>,
/// <c>prebill</c>, <c>selection</c>) and what narrows it, the target in the Pre-bill's currency, the sections' versions the preview
/// returned (to apply), a justification, and whether it is only a preview.
/// </summary>
public sealed record EditTotalRequest(
    string? Scope, decimal? Target, Guid? MatterId = null, Guid? ProfessionalId = null, Guid? CategoryId = null, decimal? Rate = null,
    IReadOnlyList<Guid>? LineIds = null, IReadOnlyDictionary<Guid, int>? SectionVersions = null, string? Justification = null, bool Preview = false);

/// <summary>A line Edit Total changes: its time and value before and after.</summary>
public sealed record EditTotalChange(
    Guid LineId, Guid MatterId, string? MatterCode, Guid? ProfessionalId, string? ProfessionalName, DateOnly Day, int MinutesBefore, int MinutesAfter, decimal ValueBefore,
    decimal ValueAfter);

/// <summary>A line Edit Total keeps as it is, and why (§3.5 rule 1).</summary>
public sealed record EditTotalProtectedLine(
    Guid LineId, Guid MatterId, string? MatterCode, string? ProfessionalName, DateOnly Day, int Minutes, decimal Value, string Reason);

/// <summary>
/// Edit Total's answer, the same for a preview and an applied act: the scope's time fees gross before and after, the target and the
/// residue (after − target: time moves in whole increments, §3.5 rule 4), <i>P</i> and <i>V</i>, the changed and the protected lines,
/// the sections' versions to send back to apply, and, as for a review edit, the touched sections, the Pre-bill's totals and the Payor
/// totals that changed. <see cref="EventId"/> names the applied act for its undo.
/// </summary>
public sealed record EditTotalView(
    bool Preview, string Currency, decimal Target, decimal GrossBefore, decimal GrossAfter, decimal Residue, decimal ProtectedAmount, decimal AdjustableAmount,
    int Increment, int Adjusted, int ProtectedCount, string Direction, bool JustificationRequired, IReadOnlyList<EditTotalChange> Changes,
    IReadOnlyList<EditTotalProtectedLine> Protected, IReadOnlyDictionary<Guid, int> SectionVersions, IReadOnlyList<ReviewSectionView> Sections, ReviewTotalsView? Totals,
    IReadOnlyList<PayorTotalChange> Payors, Guid? EventId);

/// <summary>
/// A scope's time fees gross before any change (<c>POST …/edit-total/current</c>): what the dialog shows as it opens. <see cref="Gross"/>
/// is null when the scope has more than 500 lines (<see cref="TooMany"/>), which Edit Total refuses; <see cref="Lines"/> is then its
/// stored count, or 501 when only the lines' read found it too large.
/// </summary>
public sealed record EditTotalCurrentView(string Scope, string Currency, int Lines, bool TooMany, decimal? Gross);

/// <summary>
/// The synchronous Edit Total's size limit (docs/specs/prebill-review.md §3.5 rule 9): a scope above it is refused with
/// <c>too-many-lines</c>. 500 in production, the limit of the review path it runs through (<see cref="PrebillReviewEdits.MaxLines"/>);
/// only tests change it (a small limit to reach the refusal, the performance case a larger one to measure it).
/// </summary>
public sealed record EditTotalLimits(int SyncMaxLines = PrebillReviewEdits.MaxLines);

/// <summary>How an Edit Total or an undo ended.</summary>
public sealed record EditTotalOutcome(
    ReviewEditStatus Status, EditTotalView? View = null, ReviewEditResult? Undone = null, string? Code = null, string? Message = null, string? Path = null,
    Guid? MatterId = null, int? ContentVersion = null, IReadOnlyList<ReviewLineOutcome>? Lines = null);

/// <summary>
/// Edit Total (docs/specs/prebill-review.md §3.5; LegalDesk 12 <i>Editar total do caso / da pré-fatura / dos profissionais</i>): the
/// reviewer types what a scope should come to and the difference is spread over the Billable Time of its adjustable lines in proportion
/// to their value (<see cref="EditTotalMath"/>), each line rounded to the nearest Billing Increment; values follow from the new time
/// through the valuation, as any review edit. Applying runs the review pipeline (<see cref="PrebillReviewEdits.ApplyPlanAsync"/>), so the
/// locks (§3.8.8), the entries' history with source <c>edit-total</c>, the lines' originals, the groups, the per-Professional totals and
/// the section and Pre-bill totals are those of every edit, in one transaction, all or nothing. A preview runs the same act and rolls
/// it back (§3.8.6). Synchronous up to <see cref="MaxLines"/> time lines in the scope; a larger scope is refused until the background
/// bulk of plan step 11 (§3.9).
/// </summary>
internal sealed class PrebillEditTotal(
    BillingDbContext db, IPrebillItems items, IProfessionalDirectory professionals, IMatterDirectory matters, PrebillReviewEdits edits, PrebillReviewRequests requests,
    ITenantSettings settings, EditTotalLimits limits)
{
    /// <summary>The most time lines one synchronous Edit Total takes (<see cref="EditTotalLimits"/>; 500 in production).</summary>
    public int MaxLines => limits.SyncMaxLines;
    public const string SourceEditTotal = "edit-total";
    public const string SourceUndo = PrebillEdit.UndoSource;

    /// <summary>An undo some lines refused for their own reasons (each line names its code); nothing was changed.</summary>
    public const string UndoRefused = "undo-refused";

    /// <summary>Time &amp; Expense's setting that asks a justification for a cut below the Worked Time (LegalDesk 12 <c>JUSTIFICA_CORTE_HORAS</c>).</summary>
    private const string JustifyBillableCuts = "timeExpense.justifyBillableCuts";

    public static readonly IReadOnlyList<string> Scopes = ["line", "section", "professional", "prebill", "selection"];

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() } };

    public async Task<EditTotalOutcome> EditAsync(Guid prebillId, EditTotalRequest request, Actor actor, string? idempotencyKey, CancellationToken ct)
    {
        if (Validate(request) is { } invalid)
        {
            return invalid;
        }

        if (!actor.Can(Permissions.BillingViewAmounts))
        {
            return Forbidden("amounts-not-permitted", "Editing a total needs a profile that sees billing amounts.");
        }

        if (!actor.Can(Permissions.TimeEntriesEditBillableTime) || !(actor.Can(Permissions.PrebillsLowerTotal) || actor.Can(Permissions.PrebillsRaiseTotal)))
        {
            return Forbidden("review-edit-not-permitted", "Your profile doesn't allow editing totals in review. Ask a Tenant Admin for a profile that does.");
        }

        string? key = null, hash = null;
        if (!request.Preview)
        {
            if (string.IsNullOrWhiteSpace(idempotencyKey) || idempotencyKey.Length > PrebillReviewEdits.IdempotencyKeyMaxLength)
            {
                return Problem("Idempotency-Key", "idempotency-key-required", $"Send an Idempotency-Key header of 1 to {PrebillReviewEdits.IdempotencyKeyMaxLength} characters.");
            }

            key = PrebillReviewEdits.UserKey(actor.Login, idempotencyKey);
            hash = PrebillReviewRequests.Hash("edit-total\n" + JsonSerializer.Serialize(request, Json));
            if (await requests.SeenAsync(prebillId, key, hash, ct) is { } seen)
            {
                return seen is ReviewRequestReplay replay
                    ? new(ReviewEditStatus.Ok, JsonSerializer.Deserialize<EditTotalView>(replay.Outcome, Json))
                    : Problem("Idempotency-Key", ReviewRequestKeyReused.Code, "This Idempotency-Key was used for another request.");
            }
        }

        var header = await db.Prebills.AsNoTracking().Where(p => p.Id == prebillId).Select(p => new { p.Currency, p.MathTerms, p.State }).FirstOrDefaultAsync(ct);
        if (header is null)
        {
            return new(ReviewEditStatus.NotFound);
        }

        if (!PrebillStates.IsOpen(header.State))
        {
            return new(ReviewEditStatus.Conflict, Code: PrebillRecompute.NotInReview, Message: "This prebill is no longer in review.");
        }

        if (header.MathTerms is null)
        {
            return new(ReviewEditStatus.Conflict, Code: PrebillRecompute.TermsMissing, Message: "This prebill's terms are missing: generate it again.");
        }

        // The scope's sections and size first, from the stored rows and counts (never a scan of a large Pre-bill's lines): the sections'
        // versions are read before the lines, so a change in between makes applying stale instead of pairing new versions with old lines.
        var scope = await ScopeAsync(prebillId, request, ct);
        if (scope.TooMany)
        {
            return TooMany();
        }

        List<ScopeLine> lines = scope.Sections.Count == 0 ? [] : await ScopeLines(prebillId, request, scope.Positions).Take(MaxLines + 1).Select(l => new ScopeLine(
            l.Id, l.SourceId, l.MatterId, l.MatterPosition, l.Day, l.BilledAsId, l.InvoiceCategoryId, l.Minutes ?? 0, l.Rate, l.RateCurrency, l.Value, l.Factor)).ToListAsync(ct);
        if (lines.Count > MaxLines)
        {
            return TooMany();
        }

        if (lines.Count == 0)
        {
            return Problem("scope", "nothing-to-adjust", "There is no billable time to adjust here.");
        }

        var sections = scope.Sections;
        if (lines.FirstOrDefault(l => !sections.ContainsKey(l.MatterPosition)) is not null)
        {
            // A line moved into a section after the sections were read (a transfer): read again.
            return new(ReviewEditStatus.Conflict, Code: "stale", Message: "This prebill changed while it was read. Try again.");
        }

        var terms = PrebillMathTerms.FromJson(header.MathTerms);
        var matterIds = lines.Select(l => l.MatterId).Distinct().ToList();
        var inScope = lines.Select(l => l.MatterPosition).Distinct().Select(p => sections[p]).ToList();
        var facts = await items.TotalEditFactsAsync([.. lines.Select(l => l.SourceId)], ct);
        var me = await professionals.OfLoginAsync(actor.Login, ct);
        var reviewAny = actor.Can(Permissions.PrebillsReviewEdit);

        // Rule 1: the protected lines, each with its reason.
        var reasons = new Dictionary<Guid, string>();
        foreach (var line in lines)
        {
            var section = sections[line.MatterPosition];
            var open = section.State is PrebillSectionState.Pending or PrebillSectionState.InReview or PrebillSectionState.Returned;
            var fact = facts.GetValueOrDefault(line.SourceId);
            string? reason =
                !open || (!reviewAny && (me is null || section.ReviewerProfessionalId != me || !PrebillReviewerRights.ActsAsReviewer(actor))) || fact is null
                    ? "section-not-editable"
                : fact.BillingReviewStatus == "Reviewed" ? "reviewed"
                : me is { } self && fact.ProfessionalId == self && section.ReviewerProfessionalId != self ? "own-time"
                : fact.ActivityZeroesTime ? "activity-zeroes-time"
                : fact.ActivityProtected ? "activity-protected"
                : line.Rate is not > 0m ? "no-rate"
                : null;
            if (reason is not null)
            {
                reasons[line.Id] = reason;
            }
        }

        var target = request.Target!.Value;
        var grossBefore = Gross(terms, header.Currency, lines, l => l.Value);
        if (target == grossBefore)
        {
            return Problem("target", "no-change", "The target is the current total: nothing to change.");
        }

        var direction = target < grossBefore ? "lower" : "raise";
        if (direction == "lower" && !actor.Can(Permissions.PrebillsLowerTotal))
        {
            return Forbidden("lower-total-not-permitted", "Your profile doesn't allow lowering totals in review.");
        }

        if (direction == "raise" && !actor.Can(Permissions.PrebillsRaiseTotal))
        {
            return Forbidden("raise-total-not-permitted", "Your profile doesn't allow raising totals in review.");
        }

        var increment = await items.BillingIncrementAsync(ct);
        var spread = EditTotalMath.Distribute([.. lines.Select(l => new EditTotalLine(l.Id, l.Value, l.Factor, l.Rate ?? 0m, reasons.ContainsKey(l.Id)))], target, increment);
        if (spread.Shares.Count == 0)
        {
            return Problem("scope", "nothing-to-adjust", "Every line here keeps its time (see why in the preview), so there is nothing to adjust.");
        }

        if (spread.Shares.FirstOrDefault(s => s.Minutes > Durations.MinutesPerDay) is { } tooLong)
        {
            return Problem("target", "time-out-of-range", $"The target would put more than {Durations.MinutesPerDay / 60} hours on a line. Choose a lower target.")
                with
            { Lines = [new ReviewLineOutcome(tooLong.LineId, false, "time-out-of-range", null)] };
        }

        var byId = lines.ToDictionary(l => l.Id);
        var minutes = spread.Shares.Where(s => s.Minutes != byId[s.LineId].Minutes).ToDictionary(s => s.LineId, s => (int?)(int)s.Minutes);
        var justificationRequired = (await settings.GetAsync(ct)).Boolean(JustifyBillableCuts)
            && minutes.Any(m => facts.TryGetValue(byId[m.Key].SourceId, out var f) && m.Value < f.WorkedMinutes && m.Value < byId[m.Key].Minutes);
        var justification = string.IsNullOrWhiteSpace(request.Justification) ? null : request.Justification.Trim();
        if (!request.Preview && justificationRequired && justification is null)
        {
            return Problem("justification", "justification-required", "Explain why the billable time is cut below the time worked.");
        }

        var codes = await matters.GetAsync(matterIds, ct);
        var names = await professionals.GetAsync([.. lines.Select(l => l.BilledAsId).OfType<Guid>().Distinct()], DateOnly.FromDateTime(DateTime.UtcNow), ct);
        var currentVersions = inScope.ToDictionary(s => s.MatterId, s => s.ContentVersion);

        EditTotalView Build(IReadOnlyList<PlannedLine> planned, IReadOnlyList<ReviewSectionView> touched, ReviewTotalsView? totals, IReadOnlyList<PayorTotalChange> payors,
            Guid? eventId, bool preview)
        {
            var after = planned.ToDictionary(p => p.LineId);
            var grossAfter = Gross(terms, header.Currency, lines, l => after.TryGetValue(l.Id, out var p) ? p.ValueAfter : l.Value);
            return new EditTotalView(preview, header.Currency, target, grossBefore, grossAfter, grossAfter - target, Money.Round(spread.Protected), Money.Round(spread.Adjustable),
                increment, planned.Count, reasons.Count, direction, justificationRequired,
                [.. planned.Select(p => byId[p.LineId]).OrderBy(l => l.MatterPosition).ThenBy(l => l.Day).Select(l => new EditTotalChange(l.Id, l.MatterId,
                    codes.GetValueOrDefault(l.MatterId)?.Code, l.BilledAsId, l.BilledAsId is { } b ? names.GetValueOrDefault(b)?.Name : null, l.Day, l.Minutes,
                    after[l.Id].MinutesAfter, l.Value, after[l.Id].ValueAfter))],
                [.. lines.Where(l => reasons.ContainsKey(l.Id)).OrderBy(l => l.MatterPosition).ThenBy(l => l.Day).Select(l => new EditTotalProtectedLine(l.Id, l.MatterId,
                    codes.GetValueOrDefault(l.MatterId)?.Code, l.BilledAsId is { } b ? names.GetValueOrDefault(b)?.Name : null, l.Day, l.Minutes, l.Value, reasons[l.Id]))],
                currentVersions, touched, totals, payors, eventId);
        }

        if (minutes.Count == 0)
        {
            // The target is within half an increment of the total: no line's time moves.
            return request.Preview
                ? new(ReviewEditStatus.Ok, Build([], [], null, [], null, preview: true))
                : Problem("target", "nothing-changes", $"The target is too close to the total: time moves in steps of {increment} minutes.");
        }

        IReadOnlyDictionary<Guid, int> versions;
        if (request.Preview)
        {
            versions = currentVersions;
        }
        else
        {
            // Every section of the scope, not only those whose lines change: the others' protected lines fed P (§3.5 rule 2).
            if (request.SectionVersions is not { } sent || inScope.Any(s => !sent.ContainsKey(s.MatterId)))
            {
                return Problem("sectionVersions", "section-version-required", "Preview first and send back the sections' versions it returned.");
            }

            versions = sent;
        }

        var plan = new TimePlan(minutes, SourceEditTotal, request.Preview,
            Detail: new { request.Scope, request.MatterId, request.ProfessionalId, target, grossBefore, direction },
            Record: act => JsonSerializer.Serialize(Build(act.Lines, act.Sections, act.Totals, act.Payors, act.EventId, preview: false), Json),
            Guard: [.. inScope.Select(s => (s.MatterId, s.Position))]);
        var outcome = await edits.ApplyPlanAsync(prebillId, plan, versions,
            justification ?? (request.Preview && justificationRequired ? "preview" : null), actor, key, hash, ct);
        if (outcome.Status != ReviewEditStatus.Ok)
        {
            return new(outcome.Status, Code: outcome.Code, Message: outcome.Message, Path: outcome.Path, MatterId: outcome.MatterId, ContentVersion: outcome.ContentVersion,
                Lines: outcome.Lines);
        }

        var result = outcome.Result!;
        return new(ReviewEditStatus.Ok, Build(edits.PlannedLines, result.Sections, result.Totals, result.Payors, request.Preview ? null : edits.PlannedEventId, request.Preview));
    }

    /// <summary>
    /// The scope's time fees gross before any change, for the dialog to show as it opens (docs/specs/prebill-review.md §3.5, "As built",
    /// 2026-12-05): the <c>grossBefore</c> a preview of the same scope answers, in the Pre-bill's currency, so the browser never adds
    /// amounts up. A Matter section or the whole Pre-bill reads its stored rounding groups (<c>prebill_group</c>), never its lines: each
    /// rounding group summed over its months and rounded once, as <see cref="Gross"/> rounds the lines. A line, a selection (≤ 500 ids)
    /// or a Professional's row reads its lines (≤ 501, as the preview does) and runs <see cref="Gross"/> itself. A scope above
    /// <see cref="MaxLines"/> lines answers <c>tooMany</c> and no gross (with its count when the stored rows give it): Edit Total
    /// refuses it anyway. The request's target is not read.
    /// </summary>
    public async Task<(EditTotalOutcome? Problem, EditTotalCurrentView? View)> CurrentAsync(Guid prebillId, EditTotalRequest request, Actor actor, CancellationToken ct)
    {
        if (Validate(request with { Target = 0m, Justification = null }) is { } invalid)
        {
            return (invalid, null);
        }

        if (!actor.Can(Permissions.BillingViewAmounts))
        {
            return (Forbidden("amounts-not-permitted", "Seeing a total needs a profile that sees billing amounts."), null);
        }

        var scope = request.Scope!;
        var matterId = request.MatterId;
        if (scope is "section" or "prebill")
        {
            // One query: the header's currency with the scope's row (the section's position and lines, or the Pre-bill's line count).
            var head = await db.Prebills.AsNoTracking().Where(h => h.Id == prebillId).Select(h => new
            {
                h.Currency,
                Section = db.PrebillMatters.Where(s => s.PrebillId == prebillId && s.MatterId == matterId).Select(s => new { s.Position, s.Lines }).FirstOrDefault(),
                PrebillLines = db.PrebillTotals.Where(t => t.PrebillId == prebillId).Select(t => (int?)t.LineCount).FirstOrDefault(),
            }).FirstOrDefaultAsync(ct);
            if (head is null || (scope == "section" && head.Section is null))
            {
                return (new(ReviewEditStatus.NotFound), null);
            }

            var (position, lineCount) = scope == "section" ? ((int?)head.Section!.Position, head.Section.Lines) : (null, head.PrebillLines ?? 0);
            if (lineCount > MaxLines)
            {
                return (null, new EditTotalCurrentView(scope, head.Currency, lineCount, true, null));
            }

            var groups = db.PrebillGroups.AsNoTracking().Where(g => g.PrebillId == prebillId);
            if (position is { } p)
            {
                groups = groups.Where(g => g.MatterPosition == p);
            }

            // One row per rounding group (the key without the month), at most one per line: the scope has ≤ 500 lines here.
            var sums = await groups
                .GroupBy(g => new { g.MatterId, g.BilledAsId, g.Rate, g.InvoiceCategoryId, g.RateCurrency, g.Factor, g.RoundingPeriod })
                .Select(g => new { g.Key.Factor, Value = g.Sum(x => x.ValueSum) })
                .ToListAsync(ct);
            return (null, new EditTotalCurrentView(scope, head.Currency, lineCount, false, sums.Sum(g => Money.Round(g.Value * g.Factor))));
        }

        var header = await db.Prebills.AsNoTracking().Where(h => h.Id == prebillId).Select(h => new { h.Currency, h.MathTerms }).FirstOrDefaultAsync(ct);
        if (header is null)
        {
            return (new(ReviewEditStatus.NotFound), null);
        }

        if (header.MathTerms is null)
        {
            return (new(ReviewEditStatus.Conflict, Code: PrebillRecompute.TermsMissing, Message: "This prebill's terms are missing: generate it again."), null);
        }

        // A line or a selection is ≤ 500 ids (validated): its lines by id, with no scope read first. A Professional's row needs its
        // positions and size from the stored per-Professional rows, as the preview reads them.
        IReadOnlyList<int>? positions = null;
        if (scope == "professional")
        {
            var professional = await ScopeAsync(prebillId, request, ct);
            if (professional.TooMany)
            {
                return (null, new EditTotalCurrentView(scope, header.Currency, professional.Lines ?? MaxLines + 1, true, null));
            }

            if (professional.Sections.Count == 0)
            {
                return (null, new EditTotalCurrentView(scope, header.Currency, 0, false, 0m));
            }

            positions = professional.Positions;
        }

        var lines = await ScopeLines(prebillId, request, positions).Take(MaxLines + 1).Select(l => new ScopeLine(
            l.Id, l.SourceId, l.MatterId, l.MatterPosition, l.Day, l.BilledAsId, l.InvoiceCategoryId, l.Minutes ?? 0, l.Rate, l.RateCurrency, l.Value, l.Factor)).ToListAsync(ct);
        if (lines.Count > MaxLines)
        {
            return (null, new EditTotalCurrentView(scope, header.Currency, lines.Count, true, null));
        }

        return (null, new EditTotalCurrentView(scope, header.Currency, lines.Count, false, Gross(PrebillMathTerms.FromJson(header.MathTerms), header.Currency, lines, l => l.Value)));
    }

    /// <summary>
    /// Undoes an applied Edit Total (docs/specs/prebill-review.md §3.8.7): every entry it changed gets back its Billable Time before, as a
    /// new act (source <c>undo</c>) through the same pipeline, all or nothing. Refused with <c>undo-conflict</c> when a later act changed
    /// one of its entries. Needs the Permission of the act's direction.
    /// </summary>
    public async Task<EditTotalOutcome> UndoAsync(Guid prebillId, Guid eventId, Actor actor, string? idempotencyKey, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(idempotencyKey) || idempotencyKey.Length > PrebillReviewEdits.IdempotencyKeyMaxLength)
        {
            return Problem("Idempotency-Key", "idempotency-key-required", $"Send an Idempotency-Key header of 1 to {PrebillReviewEdits.IdempotencyKeyMaxLength} characters.");
        }

        var act = await db.PrebillEvents.AsNoTracking().Where(e => e.Id == eventId && e.PrebillId == prebillId && e.Kind == PrebillEventKind.Edited)
            .Select(e => new { e.Detail, e.Reason }).FirstOrDefaultAsync(ct);
        if (act?.Detail is null)
        {
            return new(ReviewEditStatus.NotFound);
        }

        using var detail = JsonDocument.Parse(act.Detail);
        var root = detail.RootElement;
        if (root.GetProperty("action").GetString() != SourceEditTotal || root.GetProperty("requestKey").GetString() is not { } requestKey)
        {
            return Problem("eventId", "not-undoable", "Only an Edit Total can be undone here.");
        }

        var direction = root.TryGetProperty("plan", out var plan) && plan.ValueKind == JsonValueKind.Object && plan.TryGetProperty("direction", out var d) ? d.GetString() : null;
        var permission = direction == "raise" ? Permissions.PrebillsRaiseTotal : Permissions.PrebillsLowerTotal;
        if (!actor.Can(permission) || !actor.Can(Permissions.TimeEntriesEditBillableTime) || !actor.Can(Permissions.BillingViewAmounts))
        {
            return Forbidden("undo-not-permitted", "Your profile doesn't allow undoing this change of total.");
        }

        var key = PrebillReviewEdits.UserKey(actor.Login, idempotencyKey);
        var hash = PrebillReviewRequests.Hash($"undo\n{eventId}");
        if (await requests.SeenAsync(prebillId, key, hash, ct) is { } seen)
        {
            return seen is ReviewRequestReplay
                ? new(ReviewEditStatus.Ok, Undone: (await edits.ReplayAsync(prebillId, seen, actor, ct)).Result)
                : Problem("Idempotency-Key", ReviewRequestKeyReused.Code, "This Idempotency-Key was used for another request.");
        }

        // The act's history rows by its request key (which holds its author's login) and this Pre-bill's number: an Idempotency-Key is
        // unique only per Pre-bill, so a key reused on another Pre-bill never mixes the two acts.
        var number = await db.Prebills.AsNoTracking().Where(p => p.Id == prebillId).Select(p => p.Number).FirstAsync(ct);
        var entries = await items.ActEntriesAsync(number, requestKey, ct);
        if (entries.Count == 0)
        {
            return Problem("eventId", "not-undoable", "This act changed no time.");
        }

        var entryIds = entries.Select(e => e.EntryId).ToList();
        var lines = await db.PrebillLines.AsNoTracking().Where(l => l.PrebillId == prebillId && l.Kind == PrebillLineKind.Time && entryIds.Contains(l.SourceId))
            .Select(l => new { l.Id, l.SourceId, l.MatterId }).ToListAsync(ct);
        var lineOf = lines.ToDictionary(l => l.SourceId);
        var conflicts = entries.Where(e => e.ChangedSince || !lineOf.ContainsKey(e.EntryId)).ToList();
        if (conflicts.Count > 0)
        {
            return new(ReviewEditStatus.Conflict, Code: "undo-conflict", Message: "A later change touched some of these lines: undo that one first.",
                Lines: [.. conflicts.Select(c => new ReviewLineOutcome(lineOf.TryGetValue(c.EntryId, out var l) ? l.Id : c.EntryId, false, "undo-conflict", null))]);
        }

        var matterIds = lines.Select(l => l.MatterId).Distinct().ToList();
        var versions = await db.PrebillMatters.AsNoTracking().Where(s => s.PrebillId == prebillId && matterIds.Contains(s.MatterId))
            .ToDictionaryAsync(s => s.MatterId, s => s.ContentVersion, ct);

        // The undo needs no justification for a cut (it restores the time before the act, §3.8.7); the act's own reason is kept with it.
        var outcome = await edits.ApplyPlanAsync(prebillId,
            new TimePlan(entries.ToDictionary(e => lineOf[e.EntryId].Id, e => e.MinutesBefore), SourceUndo, Preview: false, Detail: new { undoes = eventId }),
            versions, act.Reason, actor, key, hash, ct);
        if (outcome.Status == ReviewEditStatus.Ok)
        {
            return new(ReviewEditStatus.Ok, Undone: outcome.Result);
        }

        // Refusals keep their own codes (a concluded section, a Permission, a valuation problem…), per line; only a later act is undo-conflict.
        return new(outcome.Status, Code: outcome.Code == PrebillReviewEdits.EditTotalRefused ? UndoRefused : outcome.Code,
            Message: outcome.Code == PrebillReviewEdits.EditTotalRefused ? "Some lines can't get their time back, so nothing was changed." : outcome.Message,
            Path: outcome.Path, MatterId: outcome.MatterId, ContentVersion: outcome.ContentVersion, Lines: outcome.Lines);
    }

    /// <summary>
    /// The scope's time fees gross: its lines grouped as the Pre-bill rounds them (the rounding group, §3.8.1), each group's Σ value ×
    /// factor rounded once (<see cref="Money.Round"/>), summed. For a Matter section or the whole Pre-bill this is its time fees gross.
    /// </summary>
    private static decimal Gross(PrebillMathTerms terms, string currency, IEnumerable<ScopeLine> lines, Func<ScopeLine, decimal> value) =>
        lines.GroupBy(l => PrebillRecompute.KeyOf(terms, l.MatterId, l.BilledAsId ?? Guid.Empty, l.Rate ?? 0m, l.InvoiceCategoryId, l.RateCurrency ?? currency, l.Factor, l.Day).Group)
            .Sum(g => Money.Round(g.Sum(value) * g.Key.Factor));

    /// <summary>
    /// The scope's billable time lines (never instalments, adjustment lines or lines out of the totals), by
    /// <c>(prebill_id, matter_position, line_ordinal)</c>: a section or a Professional reads only its sections' positions (§4).
    /// </summary>
    private IQueryable<PrebillLine> ScopeLines(Guid prebillId, EditTotalRequest r, IReadOnlyList<int>? positions)
    {
        var q = db.PrebillLines.AsNoTracking().Where(l => l.PrebillId == prebillId && l.Kind == PrebillLineKind.Time && l.State == PrebillLineState.Billable);
        if (positions is [var position])
        {
            q = q.Where(l => l.MatterPosition == position);
        }
        else if (positions is not null)
        {
            q = q.Where(l => positions.Contains(l.MatterPosition));
        }

        switch (r.Scope)
        {
            case "line":
            case "selection":
                var ids = r.LineIds!.Distinct().ToList();
                q = q.Where(l => ids.Contains(l.Id));
                break;
            case "professional":
                q = q.Where(l => l.BilledAsId == r.ProfessionalId);
                if (r.CategoryId is { } c)
                {
                    q = q.Where(l => l.CategoryId == c);
                }

                if (r.Rate is { } rate)
                {
                    q = q.Where(l => l.Rate == rate);
                }

                break;
        }

        return q.OrderBy(l => l.MatterPosition).ThenBy(l => l.LineOrdinal);
    }

    /// <summary>
    /// The scope's sections (by position, with their versions, as read before the lines) and whether the stored counts already say it
    /// has more than <see cref="MaxLines"/> lines. A section: its row. A Professional: the positions of its <c>prebill_professional_total</c>
    /// rows with the same Matter, Category and rate as the request (the Profissionais tab's row), summing their lines. The Pre-bill: its
    /// line count and every section. A line or a selection: the positions of those lines (by id).
    /// </summary>
    private async Task<EditTotalScope> ScopeAsync(Guid prebillId, EditTotalRequest r, CancellationToken ct)
    {
        IReadOnlyList<int>? positions;
        switch (r.Scope)
        {
            case "section":
                var row = await db.PrebillMatters.AsNoTracking().Where(s => s.PrebillId == prebillId && s.MatterId == r.MatterId)
                    .Select(s => new { Section = new ScopeSection(s.Position, s.MatterId, s.ContentVersion, s.ReviewerProfessionalId, s.State), s.Lines }).FirstOrDefaultAsync(ct);
                return row is null ? Empty
                    : new([row.Section.Position], new Dictionary<int, ScopeSection> { [row.Section.Position] = row.Section }, row.Lines > MaxLines);
            case "professional":
                int? only = null;
                if (r.MatterId is { } matterId)
                {
                    only = await db.PrebillMatters.AsNoTracking().Where(s => s.PrebillId == prebillId && s.MatterId == matterId).Select(s => (int?)s.Position).FirstOrDefaultAsync(ct);
                    if (only is null)
                    {
                        return Empty;
                    }
                }

                var totals = db.PrebillProfessionalTotals.AsNoTracking().Where(t => t.PrebillId == prebillId && t.BilledAsId == r.ProfessionalId);
                if (only is { } p)
                {
                    totals = totals.Where(t => t.MatterPosition == p);
                }

                if (r.CategoryId is { } c)
                {
                    totals = totals.Where(t => t.CategoryId == c);
                }

                if (r.Rate is { } rate)
                {
                    totals = totals.Where(t => t.Rate == rate);
                }

                var counts = await totals.GroupBy(t => t.MatterPosition).Select(g => new { Position = g.Key, Lines = g.Sum(t => t.Lines) }).ToListAsync(ct);
                if (counts.Sum(x => x.Lines) is var professionalLines && professionalLines > MaxLines)
                {
                    return Huge with { Lines = professionalLines };
                }

                positions = [.. counts.Select(x => x.Position).Order()];
                break;
            case "prebill":
                if (await db.PrebillTotals.AsNoTracking().Where(t => t.PrebillId == prebillId).Select(t => t.LineCount).FirstOrDefaultAsync(ct) > MaxLines)
                {
                    return Huge;
                }

                positions = null;
                break;
            default:
                var ids = r.LineIds!.Distinct().ToList();
                positions = await db.PrebillLines.AsNoTracking().Where(l => l.PrebillId == prebillId && ids.Contains(l.Id)).Select(l => l.MatterPosition).Distinct().ToListAsync(ct);
                break;
        }

        if (positions is { Count: 0 })
        {
            return Empty;
        }

        var sections = db.PrebillMatters.AsNoTracking().Where(s => s.PrebillId == prebillId);
        if (positions is not null)
        {
            sections = sections.Where(s => positions.Contains(s.Position));
        }

        var read = await sections.Select(s => new ScopeSection(s.Position, s.MatterId, s.ContentVersion, s.ReviewerProfessionalId, s.State)).ToDictionaryAsync(s => s.Position, ct);
        return new(positions, read, false);
    }

    private EditTotalOutcome TooMany() => Problem("scope", "too-many-lines",
        $"Edit Total changes at most {MaxLines} lines at once. Narrow it to a Matter, a Professional or a selection of lines.");

    private EditTotalOutcome? Validate(EditTotalRequest r)
    {
        if (r.Scope is not { } scope || !Scopes.Contains(scope))
        {
            return Problem("scope", "invalid-scope", $"Choose one of: {string.Join(", ", Scopes)}.");
        }

        if (r.Target is not { } target || target < 0m || target > 999_999_999_999.99m || decimal.Round(target, 2) != target)
        {
            return Problem("target", "invalid-target", "Type the total as an amount of 0 or more, with at most 2 decimals.");
        }

        if (r.Justification?.Trim().Length > PrebillReviewEdits.JustificationMaxLength)
        {
            return Problem("justification", "too-long", $"At most {PrebillReviewEdits.JustificationMaxLength} characters.");
        }

        return scope switch
        {
            "line" when r.LineIds is not { Count: 1 } => Problem("lineIds", "required", "Choose one line."),
            "selection" when r.LineIds is not { Count: > 0 } => Problem("lineIds", "required", "Choose the lines."),
            "selection" when r.LineIds.Distinct().Count() > MaxLines => Problem("lineIds", "too-many", $"At most {MaxLines} lines at once."),
            "section" when r.MatterId is null => Problem("matterId", "required", "Choose the Matter."),
            "professional" when r.ProfessionalId is null => Problem("professionalId", "required", "Choose the Professional."),
            _ => null,
        };
    }

    private static EditTotalOutcome Problem(string path, string code, string message) => new(ReviewEditStatus.Invalid, Code: code, Message: message, Path: path);

    private static EditTotalOutcome Forbidden(string code, string message) => new(ReviewEditStatus.Forbidden, Code: code, Message: message);

    private sealed record ScopeSection(int Position, Guid MatterId, int ContentVersion, Guid? ReviewerProfessionalId, PrebillSectionState State);

    /// <summary>The scope's section positions (null: no narrowing), its sections by position, and whether it is too large.</summary>
    private sealed record EditTotalScope(IReadOnlyList<int>? Positions, IReadOnlyDictionary<int, ScopeSection> Sections, bool TooMany, int? Lines = null);

    private static readonly EditTotalScope Empty = new([], new Dictionary<int, ScopeSection>(), false);

    private static readonly EditTotalScope Huge = Empty with { TooMany = true };

    private sealed record ScopeLine(
        Guid Id, Guid SourceId, Guid MatterId, int MatterPosition, DateOnly Day, Guid? BilledAsId, Guid? InvoiceCategoryId, int Minutes, decimal? Rate, string? RateCurrency,
        decimal Value, decimal Factor);
}
