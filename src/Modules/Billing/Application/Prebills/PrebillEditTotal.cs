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
    ITenantSettings settings)
{
    public const int MaxLines = PrebillReviewEdits.MaxLines;
    public const string SourceEditTotal = "edit-total";
    public const string SourceUndo = "undo";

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

        // The scope's size first, from the stored counts (never a scan of a large Pre-bill's lines), then its lines.
        if (await TooManyAsync(prebillId, request, ct))
        {
            return TooMany();
        }

        var lines = await ScopeLines(prebillId, request).Take(MaxLines + 1).Select(l => new ScopeLine(
            l.Id, l.SourceId, l.MatterId, l.MatterPosition, l.Day, l.BilledAsId, l.InvoiceCategoryId, l.Minutes ?? 0, l.Rate, l.RateCurrency, l.Value, l.Factor)).ToListAsync(ct);
        if (lines.Count > MaxLines)
        {
            return TooMany();
        }

        if (lines.Count == 0)
        {
            return Problem("scope", "nothing-to-adjust", "There is no billable time to adjust here.");
        }

        var terms = PrebillMathTerms.FromJson(header.MathTerms);
        var matterIds = lines.Select(l => l.MatterId).Distinct().ToList();
        var sections = await db.PrebillMatters.AsNoTracking().Where(s => s.PrebillId == prebillId && matterIds.Contains(s.MatterId))
            .Select(s => new { s.MatterId, s.ContentVersion, s.ReviewerProfessionalId, s.State }).ToDictionaryAsync(s => s.MatterId, ct);
        var facts = await items.TotalEditFactsAsync([.. lines.Select(l => l.SourceId)], ct);
        var me = await professionals.OfLoginAsync(actor.Login, ct);
        var reviewAny = actor.Can(Permissions.PrebillsReviewEdit);

        // Rule 1: the protected lines, each with its reason.
        var reasons = new Dictionary<Guid, string>();
        foreach (var line in lines)
        {
            var section = sections[line.MatterId];
            var open = section.State is PrebillSectionState.Pending or PrebillSectionState.InReview or PrebillSectionState.Returned;
            var fact = facts.GetValueOrDefault(line.SourceId);
            string? reason =
                !open || (!reviewAny && (me is null || section.ReviewerProfessionalId != me)) || fact is null ? "section-not-editable"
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
        var currentVersions = sections.ToDictionary(s => s.Key, s => s.Value.ContentVersion);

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
            var wanted = minutes.Keys.Select(id => byId[id].MatterId).Distinct().ToList();
            if (request.SectionVersions is not { } sent || wanted.Any(m => !sent.ContainsKey(m)))
            {
                return Problem("sectionVersions", "section-version-required", "Preview first and send back the sections' versions it returned.");
            }

            versions = sent;
        }

        var plan = new TimePlan(minutes, SourceEditTotal, request.Preview,
            Detail: new { request.Scope, request.MatterId, request.ProfessionalId, target, grossBefore, direction },
            Record: act => JsonSerializer.Serialize(Build(act.Lines, act.Sections, act.Totals, act.Payors, act.EventId, preview: false), Json));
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

        var entries = await items.ActEntriesAsync(requestKey, ct);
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
        var outcome = await edits.ApplyPlanAsync(prebillId,
            new TimePlan(entries.ToDictionary(e => lineOf[e.EntryId].Id, e => e.MinutesBefore), SourceUndo, Preview: false, Detail: new { undoes = eventId }),
            versions, act.Reason, actor, key, hash, ct);
        return outcome.Status == ReviewEditStatus.Ok
            ? new(ReviewEditStatus.Ok, Undone: outcome.Result)
            : new(outcome.Status, Code: outcome.Code == PrebillReviewEdits.EditTotalRefused ? "undo-conflict" : outcome.Code, Message: outcome.Message, Path: outcome.Path,
                MatterId: outcome.MatterId, ContentVersion: outcome.ContentVersion, Lines: outcome.Lines);
    }

    /// <summary>
    /// The scope's time fees gross: its lines grouped as the Pre-bill rounds them (the rounding group, §3.8.1), each group's Σ value ×
    /// factor rounded once (<see cref="Money.Round"/>), summed. For a Matter section or the whole Pre-bill this is its time fees gross.
    /// </summary>
    private static decimal Gross(PrebillMathTerms terms, string currency, IEnumerable<ScopeLine> lines, Func<ScopeLine, decimal> value) =>
        lines.GroupBy(l => PrebillRecompute.KeyOf(terms, l.MatterId, l.BilledAsId ?? Guid.Empty, l.Rate ?? 0m, l.InvoiceCategoryId, l.RateCurrency ?? currency, l.Factor, l.Day).Group)
            .Sum(g => Money.Round(g.Sum(value) * g.Key.Factor));

    /// <summary>The scope's billable time lines (never instalments, adjustment lines or lines out of the totals).</summary>
    private IQueryable<PrebillLine> ScopeLines(Guid prebillId, EditTotalRequest r)
    {
        var q = db.PrebillLines.AsNoTracking().Where(l => l.PrebillId == prebillId && l.Kind == PrebillLineKind.Time && l.State == PrebillLineState.Billable);
        switch (r.Scope)
        {
            case "line":
            case "selection":
                var ids = r.LineIds!.Distinct().ToList();
                q = q.Where(l => ids.Contains(l.Id));
                break;
            case "section":
                q = q.Where(l => l.MatterId == r.MatterId);
                break;
            case "professional":
                q = q.Where(l => l.BilledAsId == r.ProfessionalId);
                if (r.MatterId is { } m)
                {
                    q = q.Where(l => l.MatterId == m);
                }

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

    /// <summary>Whether the stored counts already say the scope has more than <see cref="MaxLines"/> lines (sections, Professionals, the Pre-bill).</summary>
    private async Task<bool> TooManyAsync(Guid prebillId, EditTotalRequest r, CancellationToken ct) => r.Scope switch
    {
        "section" => await db.PrebillMatters.AsNoTracking().Where(s => s.PrebillId == prebillId && s.MatterId == r.MatterId).Select(s => s.Lines).FirstOrDefaultAsync(ct) > MaxLines,
        "prebill" => await db.PrebillTotals.AsNoTracking().Where(t => t.PrebillId == prebillId).Select(t => t.LineCount).FirstOrDefaultAsync(ct) > MaxLines,
        "professional" when r.MatterId is null => await db.PrebillProfessionalTotals.AsNoTracking()
            .Where(t => t.PrebillId == prebillId && t.BilledAsId == r.ProfessionalId).SumAsync(t => t.Lines, ct) > MaxLines,
        _ => false,
    };

    private static EditTotalOutcome TooMany() => Problem("scope", "too-many-lines",
        $"Edit Total changes at most {MaxLines} lines at once. Narrow it to a Matter, a Professional or a selection of lines.");

    private static EditTotalOutcome? Validate(EditTotalRequest r)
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

    private sealed record ScopeLine(
        Guid Id, Guid SourceId, Guid MatterId, int MatterPosition, DateOnly Day, Guid? BilledAsId, Guid? InvoiceCategoryId, int Minutes, decimal? Rate, string? RateCurrency,
        decimal Value, decimal Factor);
}
