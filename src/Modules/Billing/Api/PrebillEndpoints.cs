using LegalDesk.Modules.Billing.Application;
using LegalDesk.Modules.Billing.Application.Prebills;
using LegalDesk.Modules.Billing.Domain;
using LegalDesk.Modules.Billing.Infrastructure;
using LegalDesk.Platform.Identity.Contracts;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace LegalDesk.Modules.Billing.Api;

/// <summary>
/// Pre-bills and Pre-bill Batches (docs/specs/prebill-emission.md §3.10-3.12; ADR-0047 §14). Reads of Pre-bills need
/// <c>prebills.view</c>, cancel <c>prebills.cancel</c>; batches are started with <c>prebill-batches.run</c> and seen by their owner or
/// with <c>prebill-batches.view-all</c>. Amounts need <c>billing.view-amounts</c>.
/// </summary>
internal static class PrebillEndpoints
{
    public static void Map(IEndpointRouteBuilder endpoints)
    {
        var prebills = endpoints.MapGroup("/api/prebills").WithTags("Pre-bills");
        // A Section Reviewer without prebills.view lists only the Pre-bills they review (prebill-review §3.2 "Visibility").
        // f and sort: the number (number:eq:98, number:between:90,120; sort=number or -number), PrebillService.Fields.
        prebills.MapGet("/", async (PrebillState? state, Guid? clientId, Guid? arrangementId, Guid? batchId, Guid? billingAttorneyId, DateOnly? feesTo,
            string? after, int? pageSize, string? tab, string? sort, string[]? f, PrebillService service, HttpContext http, CancellationToken ct) =>
            !PrebillService.Fields.TryParse(sort, f, out var criteria, out var problems)
                ? ListResults.Problems(problems)
                : Results.Ok(await service.ListAsync(new PrebillQuery(state, clientId, arrangementId, batchId, billingAttorneyId, feesTo, after, pageSize ?? 25, tab, criteria),
                    await ActorAsync(http), ct)))
            .RequireAuthorization();
        // The summary (prebill-review §3.14): never Payors × Matters.
        // reviewer: the User's own Professional (the screen knows it), for the "Meus casos" counts.
        prebills.MapGet("/{id:guid}", async (Guid id, Guid? reviewer, PrebillService service, HttpContext http, CancellationToken ct) =>
            await service.GetAsync(id, await ActorAsync(http), ct, reviewer) is { } prebill ? Results.Ok(prebill) : Results.NotFound())
            .RequireAuthorization().AddEndpointFilter(Visible);
        // Lines of one section by its position (or Matter id), keyset ≤ 200 (prebill-review §3.14).
        // With sort, f and join (ux-v2 §6, §11, step 8b1): one section's lines filtered and sorted in the list grammar.
        // Step 8b2b: Descrição (narrative:…) walks the section by its budget (partial, next); last / before read a filtered list from its end.
        prebills.MapGet("/{id:guid}/lines", async (Guid id, Guid? matterId, int? matterPosition, PrebillLineKind? kind, string? after, int? at, int? fromPosition, int? pageSize,
            string? sort, string[]? f, string? join, string? before, int? last, PrebillService service, HttpContext http, CancellationToken ct) =>
        {
            var actor = await ActorAsync(http);
            var view = service.ParseLineQuery(id, sort, f, join, actor.Can(PrebillService.ViewAmounts), out var problems);
            return view is null
                ? ListResults.Problems(problems)
                : Read(await service.LinesAsync(id, matterId, matterPosition, kind, after, pageSize ?? 50, actor, ct, at, fromPosition, view, before, last));
        })
            .RequireAuthorization().AddEndpointFilter(Visible);
        // The lines grid's totals row and each section's row count (prebill-review-ux-v2 §2.5, §11): positions=1,2,3 (≤ 500), or all.
        // With Descrição (one position): the walk's part and walk.after to go on from (after=).
        prebills.MapGet("/{id:guid}/lines/summary", async (Guid id, string? positions, string[]? f, string? join, string? after, PrebillService service, HttpContext http, CancellationToken ct) =>
        {
            var actor = await ActorAsync(http);
            var view = service.ParseLineQuery(id, null, f, join, actor.Can(PrebillService.ViewAmounts), out var problems);
            return view is null ? ListResults.Problems(problems) : Read(await service.LinesSummaryAsync(id, positions, actor, ct, view, after));
        })
            .RequireAuthorization().AddEndpointFilter(Visible);
        // One line's history for the review panel (prebill-review-ux-v2 §2.4, §11): keyset pages of ≤ 50 (20 by default), newest first.
        prebills.MapGet("/{id:guid}/lines/{lineId:guid}/history", async (Guid id, Guid lineId, string? after, int? pageSize, PrebillService service, CancellationToken ct) =>
            Read(await service.LineHistoryAsync(id, lineId, after, pageSize ?? PrebillService.LineHistoryPage, ct)))
            .RequireAuthorization().AddEndpointFilter(Visible);
        // The Exchange Rates frozen on the Pre-bill (billing-methods-m3b.md §3.4): "Câmbio da pré-fatura".
        prebills.MapGet("/{id:guid}/exchange-rates", async (Guid id, PrebillService service, CancellationToken ct) =>
            await service.ExchangeRatesAsync(id, ct) is { } rates ? Results.Ok(rates) : Results.NotFound())
            .RequireAuthorization().AddEndpointFilter(Visible);
        // Histórico: newest first by keyset; with sort or f, the list grammar over the event, who and when (ux-v2 §6, step 8c).
        prebills.MapGet("/{id:guid}/history", async (Guid id, string? after, int? pageSize, string? sort, string[]? f, PrebillService service, HttpContext http, CancellationToken ct) =>
        {
            var actor = await ActorAsync(http);
            if (string.IsNullOrEmpty(sort) && (f is null || f.Length == 0))
            {
                return Read(await service.HistoryAsync(id, after, pageSize ?? 50, actor, ct));
            }

            // Only filtered: newest first, as the plain read.
            return PrebillService.HistoryFields.TryParse(string.IsNullOrEmpty(sort) ? "-at" : sort, f, out var criteria, out var problems)
                ? Read(await service.HistoryAsync(id, after, pageSize ?? 50, actor, ct, criteria))
                : ListResults.Problems(problems);
        })
            .RequireAuthorization().AddEndpointFilter(Visible);
        prebills.MapGet("/{id:guid}/matters", async (Guid id, string? sort, string? dir, string? after, int? pageSize, string? state, string? reviewer, PrebillService service, HttpContext http, CancellationToken ct) =>
            Read(await service.SectionsAsync(id, sort, dir, after, pageSize ?? PrebillService.SectionsPage, await ActorAsync(http), ct, state, reviewer)))
            .RequireAuthorization().AddEndpointFilter(Visible);
        // The review workspace's navigator (prebill-review-ux-v2 §2.1, §11): keyset pages of ≤ 400 sections, compact; the first
        // carries the whole Pre-bill's counts. segment = mine | open | done | all; q searches code, title and Client.
        // sort and f (ux-v2 §6 "Other grids"): the list grammar over the section columns, client and partner through the Matter
        // directory; cursor goes on from a sorted or filtered page.
        prebills.MapGet("/{id:guid}/sections/nav", async (Guid id, int? after, string? segment, string? q, string? sort, string[]? f, string? cursor,
            PrebillService service, HttpContext http, CancellationToken ct) =>
        {
            var actor = await ActorAsync(http);
            var query = PrebillService.ParseNavQuery(sort, f, cursor, actor.Can(PrebillService.ViewAmounts), out var problems);
            if (query is null)
            {
                return ListResults.Problems(problems);
            }

            return Read(await service.NavigatorAsync(id, actor, ct, after, segment, q, query));
        })
            .RequireAuthorization().AddEndpointFilter(Visible);
        prebills.MapGet("/{id:guid}/matters/{matterId:guid}", async (Guid id, Guid matterId, PrebillService service, HttpContext http, CancellationToken ct) =>
            await service.SectionAsync(id, matterId, await ActorAsync(http), ct) is { } section ? Results.Ok(section) : Results.NotFound())
            .RequireAuthorization().AddEndpointFilter(Visible);
        prebills.MapGet("/{id:guid}/matters/{matterId:guid}/payors", async (Guid id, Guid matterId, string? after, string? sort, string[]? f,
            PrebillService service, HttpContext http, CancellationToken ct) =>
        {
            var actor = await ActorAsync(http);
            return PrebillService.SectionPayorFieldsFor(actor.Can(PrebillService.ViewAmounts)).TryParse(sort, f, out var criteria, out var problems)
                ? Read(await service.SectionPayorsAsync(id, matterId, after, actor, ct, criteria))
                : ListResults.Problems(problems);
        })
            .RequireAuthorization().AddEndpointFilter(Visible);
        // The Pagadores tab: by position (or net with dir) by keyset; any other sort, or f, in the list grammar (ux-v2 §6, step 8c).
        prebills.MapGet("/{id:guid}/payors", async (Guid id, string? sort, string? dir, string[]? f, string? after, int? pageSize, PrebillService service, HttpContext http, CancellationToken ct) =>
        {
            var actor = await ActorAsync(http);
            if ((f is null || f.Length == 0) && sort is null or "" or "position" or "net")
            {
                return Read(await service.PayorsAsync(id, sort, dir, after, pageSize ?? PrebillService.PayorsPage, actor, ct));
            }

            return PrebillService.PayorFieldsFor(actor.Can(PrebillService.ViewAmounts)).TryParse(sort, f, out var criteria, out var problems)
                ? Read(await service.ArrangedPayorsAsync(id, criteria, after, pageSize ?? PrebillService.PayorsPage, actor, ct))
                : ListResults.Problems(problems);
        })
            .RequireAuthorization().AddEndpointFilter(Visible);
        prebills.MapGet("/{id:guid}/payors/{position:int}", async (Guid id, int position, PrebillService service, HttpContext http, CancellationToken ct) =>
            await service.PayorAsync(id, position, await ActorAsync(http), ct) is { } payor ? Results.Ok(payor) : Results.NotFound())
            .RequireAuthorization().AddEndpointFilter(Visible);
        prebills.MapGet("/{id:guid}/payors/{position:int}/matters", async (Guid id, int position, string? after, PrebillService service, HttpContext http, CancellationToken ct) =>
            Read(await service.PayorMattersAsync(id, position, after, await ActorAsync(http), ct)))
            .RequireAuthorization().AddEndpointFilter(Visible);
        prebills.MapGet("/{id:guid}/professionals", async (Guid id, string? after, int? pageSize, string? sort, string[]? f, PrebillService service, HttpContext http, CancellationToken ct) =>
        {
            var actor = await ActorAsync(http);
            return PrebillService.ProfessionalFieldsFor(actor.Can(PrebillService.ViewAmounts)).TryParse(sort, f, out var criteria, out var problems)
                ? Read(await service.ProfessionalsAsync(id, after, pageSize ?? 50, actor, ct, criteria))
                : ListResults.Problems(problems);
        })
            .RequireAuthorization().AddEndpointFilter(Visible);
        prebills.MapPost("/{id:guid}/cancel", async (Guid id, CancelPrebillRequest request, PrebillService service, HttpContext http, CancellationToken ct) =>
            await service.CancelAsync(id, request.Version ?? 0, request.Reason, await ActorAsync(http), ct) switch
            {
                { NotFound: true } => Results.NotFound(),
                { Stale: true } => Results.Conflict(new { message = "This Pre-bill changed or is no longer in review. Reload it and try again.", code = "prebill-changed" }),
                { Value: { } view } => Results.Ok(view),
                var outcome => Results.UnprocessableEntity(new { message = "Some fields need attention.", problems = outcome.Problems }),
            }).RequirePermission(Permissions.PrebillsCancel);

        // Section review (prebill-review §3.2, §3.14): who may act is decided per section (its reviewer, or a Permission), so the
        // routes only need a signed-in User who may see the Pre-bill.
        foreach (var (path, action) in new[]
        {
            ("conclude", SectionAction.Conclude), ("reopen", SectionAction.Reopen), ("return", SectionAction.Return), ("delegate", SectionAction.Delegate),
            ("next-reviewer", SectionAction.NextReviewer), ("previous-reviewer", SectionAction.PreviousReviewer), ("assume", SectionAction.Assume),
            ("second-review", SectionAction.SecondReview),
        })
        {
            prebills.MapPost($"/{{id:guid}}/sections/{{matterId:guid}}/{path}", async (Guid id, Guid matterId, SectionActRequest? request, PrebillSectionReview review, HttpContext http, CancellationToken ct) =>
                SectionHttp(await review.ActAsync(id, matterId, action, request ?? new SectionActRequest(), await ActorAsync(http), http.Request.Headers["Idempotency-Key"].FirstOrDefault(), ct)))
                .RequireAuthorization().AddEndpointFilter(Visible);
        }

        foreach (var (path, action) in new[] { ("conclude", SectionAction.Conclude), ("reopen", SectionAction.Reopen), ("return", SectionAction.Return), ("delegate", SectionAction.Delegate) })
        {
            prebills.MapPost($"/{{id:guid}}/sections/{path}", async (Guid id, BulkSectionsRequest request, PrebillSectionReview review, HttpContext http, CancellationToken ct) =>
                await review.BulkAsync(id, action, new SectionSelection(request.MatterIds, request.State, request.Reviewer, request.ExpectedCount),
                    new SectionActRequest(null, request.Restriction, request.Instruction, request.ProfessionalId, request.Reason), await ActorAsync(http), ct) switch
                {
                    { NotFound: true } => Results.NotFound(),
                    { Stale: true, Problems: [var p] } => Results.Conflict(new { message = p.Message, code = p.Code }),
                    { Value: { } value } => Results.Ok(value),
                    var outcome => Results.UnprocessableEntity(new { message = "Some fields need attention.", problems = outcome.Problems }),
                }).RequireAuthorization().AddEndpointFilter(Visible);
        }

        // Review edits of lines, written to their Time Entries (prebill-review §3.1, §3.14): who may act is decided per section, the
        // action's time-entries.* Permission per request.
        // The review grid's combobox choices (prebill-review-ux-v2 §4.1): active Activity Types and billed-as Professionals, cached per Pre-bill.
        prebills.MapGet("/{id:guid}/edit-choices", async (Guid id, PrebillEditChoices choices, CancellationToken ct) =>
            await choices.GetAsync(id, ct) is { } found ? Results.Ok(found) : Results.NotFound())
            .RequireAuthorization().AddEndpointFilter(Visible);
        prebills.MapPost("/{id:guid}/review", async (Guid id, ReviewEditRequest request, PrebillReviewEdits edits, HttpContext http, CancellationToken ct) =>
            ReviewHttp(await edits.EditAsync(id, request, await ActorAsync(http), http.Request.Headers["Idempotency-Key"].FirstOrDefault(), ct)))
            .RequireAuthorization().AddEndpointFilter(Visible);

        // Edit Total (prebill-review §3.5, §3.14): a scope's target spread over its Billable Time; preview: true saves nothing (§3.8.6).
        // Its undo (§3.8.7): the act's entries back to their time before, refused with undo-conflict when a later act changed one.
        prebills.MapPost("/{id:guid}/edit-total", async (Guid id, EditTotalRequest request, PrebillEditTotal editTotal, HttpContext http, CancellationToken ct) =>
            EditTotalHttp(await editTotal.EditAsync(id, request, await ActorAsync(http), http.Request.Headers["Idempotency-Key"].FirstOrDefault(), ct)))
            .RequireAuthorization().AddEndpointFilter(Visible);
        // The scope's total before the change, the preview's grossBefore: what the dialog shows as it opens (§3.5 "As built"). A POST
        // with Edit Total's own body (its target unread), since a selection's 500 line ids don't fit a URL; it saves nothing.
        prebills.MapPost("/{id:guid}/edit-total/current", async (Guid id, EditTotalRequest request, PrebillEditTotal editTotal, HttpContext http, CancellationToken ct) =>
        {
            var (problem, view) = await editTotal.CurrentAsync(id, request, await ActorAsync(http), ct);
            return problem is null ? Results.Ok(view) : EditTotalHttp(problem);
        }).RequireAuthorization().AddEndpointFilter(Visible);
        prebills.MapPost("/{id:guid}/acts/{eventId:guid}/undo", async (Guid id, Guid eventId, PrebillEditTotal editTotal, HttpContext http, CancellationToken ct) =>
            EditTotalHttp(await editTotal.UndoAsync(id, eventId, await ActorAsync(http), http.Request.Headers["Idempotency-Key"].FirstOrDefault(), ct)))
            .RequireAuthorization().AddEndpointFilter(Visible);

        var batches = endpoints.MapGroup("/api/prebill-batches").WithTags("Pre-bill batches");
        batches.MapPost("/", async (StartBatch request, PrebillBatchService service, HttpContext http, CancellationToken ct) =>
        {
            var access = await http.AccessAsync();
            var outcome = await service.StartAsync(request, Actor(http, access), access.ActiveProfile?.Id, http.Request.Headers["Idempotency-Key"].FirstOrDefault(), ct);
            return BatchHttp(outcome, accepted: true);
        }).RequirePermission(Permissions.PrebillBatchesRun);
        // Whether a batch may start now (ADR-0060 §3): { refusal: null } or { refusal: { code, message } }, the rule POST applies.
        batches.MapGet("/readiness", async (PrebillBatchService service, CancellationToken ct) =>
            Results.Ok(new { refusal = await service.RefusalAsync(ct) is { } r ? new { code = r.Code, message = r.Message } : null }))
            .RequirePermission(Permissions.PrebillBatchesRun);
        // The User's batches, or everyone's with prebill-batches.view-all and everyone=true (ADR-0047 §14).
        batches.MapGet("/", async (string? tab, bool? everyone, string? after, int? pageSize, PrebillBatchService service, HttpContext http, CancellationToken ct) =>
            Results.Ok(await service.ListAsync(tab, everyone ?? false, after, pageSize ?? 25, await ActorAsync(http), ct)))
            .RequirePermission(Permissions.PrebillBatchesRun, Permissions.PrebillBatchesViewAll);
        batches.MapGet("/{id:guid}", async (Guid id, PrebillBatchService service, HttpContext http, CancellationToken ct) =>
            await service.GetAsync(id, await ActorAsync(http), ct) is { } batch ? Results.Ok(batch) : Results.NotFound())
            .RequireAuthorization();
        batches.MapGet("/{id:guid}/units", async (
                Guid id, PrebillUnitOutcome? outcome, string? after, int? pageSize, bool? withoutReviewer, PrebillBatchService service, HttpContext http, CancellationToken ct) =>
            await service.UnitsAsync(id, outcome, after, pageSize ?? 50, await ActorAsync(http), ct, withoutReviewer == true) is { } page ? Results.Ok(page) : Results.NotFound())
            .RequireAuthorization();
        batches.MapPost("/{id:guid}/cancel", async (Guid id, PrebillBatchService service, HttpContext http, CancellationToken ct) =>
            BatchHttp(await service.CancelAsync(id, await ActorAsync(http), ct))).RequirePermission(Permissions.PrebillBatchesRun);
        batches.MapPost("/{id:guid}/rerun", async (Guid id, RerunRequest? request, PrebillBatchService service, HttpContext http, CancellationToken ct) =>
        {
            var access = await http.AccessAsync();
            return BatchHttp(await service.SuccessorAsync(id, request?.ArrangementIds, Actor(http, access), access.ActiveProfile?.Id, ct), accepted: true);
        }).RequirePermission(Permissions.PrebillBatchesRun);

        // "Reprocessar" from Billing Issues (billing-arrangements §13): a successor of each issue's batch over its arrangements.
        endpoints.MapPost("/api/billing-issues/reprocess", async (RecheckRequest request, PrebillBatchService service, BillingDbContext db, HttpContext http, CancellationToken ct) =>
        {
            var ids = request.Ids ?? [];
            if (ids.Count is 0 or > 100)
            {
                return Results.UnprocessableEntity(new { message = "Some fields need attention.", problems = new[] { new { path = "ids", code = "ids-count", message = "Choose between 1 and 100 issues." } } });
            }

            var issues = await db.Issues.AsNoTracking().Where(i => ids.Contains(i.Id) && i.BatchId != null && i.ArrangementId != null)
                .Select(i => new { BatchId = i.BatchId!.Value, ArrangementId = i.ArrangementId!.Value }).ToListAsync(ct);
            if (issues.Count == 0)
            {
                return Results.UnprocessableEntity(new { message = "Some fields need attention.", problems = new[] { new { path = "ids", code = "not-from-a-batch", message = "Only Billing Issues raised by a Pre-bill Batch can be reprocessed." } } });
            }

            var access = await http.AccessAsync();
            var started = new List<PrebillBatchView>();
            foreach (var group in issues.GroupBy(i => i.BatchId))
            {
                if ((await service.SuccessorAsync(group.Key, group.Select(i => i.ArrangementId).Distinct().ToList(), Actor(http, access), access.ActiveProfile?.Id, ct)).Value is { } batch)
                {
                    started.Add(batch);
                }
            }

            return Results.Accepted(null, started);
        }).RequirePermission(Permissions.PrebillBatchesRun).WithTags("Billing issues");
    }

    /// <summary>A read's outcome: a page link the server didn't write (or that names no row any more) is 400 <c>invalid-cursor</c>.</summary>
    private static IResult Read<T>(Outcome<T> outcome) => outcome switch
    {
        { NotFound: true } => Results.NotFound(),
        { Problems: [{ Code: "invalid-cursor" } p] } => Results.BadRequest(new { message = p.Message, code = p.Code }),
        { Value: { } value } => Results.Ok(value),
        _ => Results.UnprocessableEntity(new { message = "Some fields need attention.", problems = outcome.Problems }),
    };

    private static async Task<Actor> ActorAsync(HttpContext http) => Actor(http, await http.AccessAsync());

    /// <summary>
    /// A Pre-bill's reads and section acts need <c>prebills.view</c> (or a review Permission), or being a Section Reviewer of one of its
    /// sections (prebill-review §3.2 "Visibility"); otherwise 403, as for a Permission.
    /// </summary>
    internal static async ValueTask<object?> Visible(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        var http = context.HttpContext;
        if (http.Request.RouteValues["id"] is string text && Guid.TryParse(text, out var id)
            && !await http.RequestServices.GetRequiredService<PrebillService>().MaySeeAsync(id, await ActorAsync(http), http.RequestAborted))
        {
            return Results.Json(new { message = "Your profile doesn't allow seeing this prebill.", code = "prebill-not-visible" }, statusCode: StatusCodes.Status403Forbidden);
        }

        return await next(context);
    }

    /// <summary>A section act's answer: 200 with the section's review and the Pre-bill's state, 403, 404, 409 or 422 with its code.</summary>
    private static IResult SectionHttp(SectionActResult r) => r.Status switch
    {
        SectionActStatus.Ok => Results.Ok(new { matterId = r.MatterId, review = r.Review, prebillState = r.PrebillState }),
        SectionActStatus.NotFound => Results.NotFound(),
        SectionActStatus.Forbidden => Results.Json(new { message = r.Message, code = r.Code }, statusCode: StatusCodes.Status403Forbidden),
        SectionActStatus.Conflict => Results.Conflict(new { message = r.Message, code = r.Code, contentVersion = r.ContentVersion, prebillState = r.PrebillState }),
        _ => Results.UnprocessableEntity(new { message = "Some fields need attention.", problems = new[] { new { path = PathOf(r.Code), code = r.Code, message = r.Message } } }),
    };

    /// <summary>A review edit's answer: 200 with per-line outcomes, 403, 404, 409 (<c>stale</c> with the section's version, <c>busy</c>, not in review) or 422.</summary>
    private static IResult ReviewHttp(ReviewEditOutcome r) => r.Status switch
    {
        ReviewEditStatus.Ok => Results.Ok(r.Result),
        ReviewEditStatus.NotFound => Results.NotFound(),
        ReviewEditStatus.Forbidden => Results.Json(new { message = r.Message, code = r.Code }, statusCode: StatusCodes.Status403Forbidden),
        ReviewEditStatus.Conflict => Results.Conflict(new { message = r.Message, code = r.Code, matterId = r.MatterId, contentVersion = r.ContentVersion }),
        _ => Results.UnprocessableEntity(new { message = "Some fields need attention.", problems = new[] { new { path = r.Path, code = r.Code, message = r.Message } } }),
    };

    /// <summary>Edit Total's and undo's answer: 200, 403, 404, 409 (<c>stale</c>, <c>busy</c>, <c>edit-total-refused</c> and <c>undo-conflict</c> with the lines) or 422.</summary>
    private static IResult EditTotalHttp(EditTotalOutcome r) => r.Status switch
    {
        ReviewEditStatus.Ok => r.View is { } view ? Results.Ok(view) : Results.Ok(r.Undone),
        ReviewEditStatus.NotFound => Results.NotFound(),
        ReviewEditStatus.Forbidden => Results.Json(new { message = r.Message, code = r.Code }, statusCode: StatusCodes.Status403Forbidden),
        ReviewEditStatus.Conflict => Results.Conflict(new { message = r.Message, code = r.Code, matterId = r.MatterId, contentVersion = r.ContentVersion, lines = r.Lines }),
        _ => Results.UnprocessableEntity(new { message = "Some fields need attention.", problems = new[] { new { path = r.Path, code = r.Code, message = r.Message } }, lines = r.Lines }),
    };

    private static string PathOf(string? code) => code switch
    {
        "restriction-too-long" => "restriction",
        "instruction-required" or "instruction-too-long" => "instruction",
        "reason-too-long" => "reason",
        _ => "professionalId",
    };

    private static Actor Actor(HttpContext http, AccessSnapshot access) => new(http.User.Identity?.Name ?? "unknown", access.Permissions);

    private static IResult BatchHttp(Outcome<PrebillBatchView> outcome, bool accepted = false) => outcome switch
    {
        { NotFound: true } => Results.NotFound(),
        { Forbidden: true } => Results.Json(new { message = "Only the batch's owner can do this.", code = "not-batch-owner" }, statusCode: StatusCodes.Status403Forbidden),
        { Stale: true, Problems: [{ Code: "arrangement-in-batch" } p] } => Results.Conflict(new { message = "This arrangement is in a running batch.", code = p.Code, batchId = p.Message }),
        { Stale: true } => Results.Conflict(new { message = "This batch has already ended.", code = "batch-ended" }),
        { Value: { } view } => accepted ? Results.Accepted($"/api/prebill-batches/{view.Id}", view) : Results.Ok(view),
        _ => Results.UnprocessableEntity(new { message = "Some fields need attention.", problems = outcome.Problems }),
    };
}

internal sealed record CancelPrebillRequest(int? Version, string? Reason);

/// <summary>A bulk section act: <paramref name="MatterIds"/> (≤ 500) or the Casos tab's filter with the count the User saw.</summary>
internal sealed record BulkSectionsRequest(
    IReadOnlyList<Guid>? MatterIds, string? State, string? Reviewer, int? ExpectedCount, string? Restriction, string? Instruction, Guid? ProfessionalId, string? Reason);

internal sealed record RerunRequest(IReadOnlyList<Guid>? ArrangementIds);
