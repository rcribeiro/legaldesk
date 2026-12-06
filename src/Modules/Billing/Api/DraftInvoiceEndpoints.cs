using LegalDesk.Modules.Billing.Application;
using LegalDesk.Modules.Billing.Application.Invoices;
using LegalDesk.Modules.Billing.Application.Prebills;
using LegalDesk.Modules.Billing.Domain;
using LegalDesk.Platform.Identity.Contracts;
using LegalDesk.Platform.Tenancy.Contracts.Lists;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace LegalDesk.Modules.Billing.Api;

/// <summary>
/// Draft Invoices and the Pre-bill's way to them (docs/specs/invoices.md §3.14, plan step 3a, §3.4.2): forward, recall, back to review,
/// the issue dialog's preview, the issue request and its job, the Minutas list and page, approval and its undo, cancel to adjust.
/// Every write answers 409 with a code (<c>invalid-state</c>, <c>recalculating</c>, <c>values-changed</c>, <c>busy</c>) or
/// <c>stale</c>; amounts need <c>billing.view-amounts</c>.
/// </summary>
internal static class DraftInvoiceEndpoints
{
    public static void Map(IEndpointRouteBuilder endpoints)
    {
        var prebills = endpoints.MapGroup("/api/prebills").WithTags("Draft invoices");
        prebills.MapGet("/{id:guid}/issue", async (Guid id, DraftInvoiceService service, HttpContext http, CancellationToken ct) =>
            await service.PrebillAsync(id, await ActorAsync(http), ct, offices: true) is { } view ? Results.Ok(view) : Results.NotFound())
            .RequireAuthorization().AddEndpointFilter(PrebillEndpoints.Visible);
        prebills.MapPost("/{id:guid}/forward", async (Guid id, ForwardRequest request, DraftInvoiceService service, HttpContext http, CancellationToken ct) =>
            Document(request.Document) is not { } document
                ? Results.UnprocessableEntity(new { message = "Release it for a draft invoice or an invoice.", problems = new[] { new { path = "document", code = "invalid", message = "Use draft or invoice." } } })
                : await Busy(async () => StateHttp(await service.ForwardAsync(id, request.Version ?? 0, document, await ActorAsync(http), ct))))
            .RequirePermission(Permissions.PrebillsForward);
        prebills.MapPost("/{id:guid}/recall", async (Guid id, DraftInstructionRequest request, DraftInvoiceService service, HttpContext http, CancellationToken ct) =>
            await Busy(async () => StateHttp(await service.RecallAsync(id, request.Version ?? 0, request.Instruction, await ActorAsync(http), ct))))
            .RequirePermission(Permissions.PrebillsRecall);
        prebills.MapPost("/{id:guid}/return-to-review", async (Guid id, DraftVersionRequest request, DraftInvoiceService service, HttpContext http, CancellationToken ct) =>
            await Busy(async () => StateHttp(await service.ReturnToReviewAsync(id, request.Version ?? 0, await ActorAsync(http), ct))))
            .RequirePermission(Permissions.PrebillsReviewEdit);
        prebills.MapPost("/{id:guid}/draft-invoices/cancel", async (Guid id, DraftInstructionRequest request, DraftInvoiceService service, HttpContext http, CancellationToken ct) =>
            await Busy(async () => StateHttp(await service.CancelDraftsAsync(id, request.Version ?? 0, request.Instruction, await ActorAsync(http), ct))))
            .RequirePermission(Permissions.DraftInvoicesCancel);
        prebills.MapPost("/{id:guid}/issue/preview", async (Guid id, DraftInvoiceService service, HttpContext http, CancellationToken ct) =>
            await service.PreviewAsync(id, await ActorAsync(http), ct) is { } preview ? Results.Ok(preview) : Results.NotFound())
            .RequirePermission(Permissions.DraftInvoicesIssue, Permissions.InvoicesIssue);
        // The document decides the Permission (§3.13): draft-invoices.issue or invoices.issue; the route admits either, the handler checks.
        prebills.MapPost("/{id:guid}/issue", async (Guid id, IssueRequestBody request, DraftInvoiceService service, HttpContext http, CancellationToken ct) =>
            await IssueAsync(request.Document, http, (document, actor) => service.IssueAsync(document, [id], request.Version, request.DueDates, actor, ct)))
            .RequirePermission(Permissions.DraftInvoicesIssue, Permissions.InvoicesIssue);
        // A selection (prebillIds, ≤ 500) or the Encaminhadas tab's filter with the count the User saw (§3.4.5, ≤ 5,000 in requests of 500).
        prebills.MapPost("/issue", async (BulkIssueBody request, DraftInvoiceService service, PrebillService list, HttpContext http, CancellationToken ct) =>
            request.Filter is not { } filter
                ? await IssueAsync(request.Document, http, (document, actor) => service.IssueAsync(document, request.PrebillIds ?? [], null, null, actor, ct))
                : request.PrebillIds is { Count: > 0 } || request.ExpectedCount is not { } expected
                    ? Results.UnprocessableEntity(new { message = "Issue a selection or a filter with the count you saw.", problems = new[] { new { path = "filter", code = "invalid", message = "Send prebillIds, or filter with expectedCount." } } })
                    : !PrebillService.Fields.TryParse(null, filter.F, out var criteria, out var problems)
                        ? ListResults.Problems(problems)
                        : await IssueByFilterAsync(request.Document, http, async (document, actor) =>
                        {
                            var (visible, _, _) = await list.VisibleAsync(filter.Query(criteria), actor, ct);
                            return await service.IssueByFilterAsync(document, visible, expected, actor, ct);
                        }))
            .RequirePermission(Permissions.DraftInvoicesIssue, Permissions.InvoicesIssue);
        // The bulk issue dialog's check (§3.4.5): how many of the filter's Pre-bills the issue would refuse for a reason known now, and why.
        prebills.MapPost("/issue/check", async (BulkIssueBody request, DraftInvoiceService service, PrebillService list, HttpContext http, CancellationToken ct) =>
        {
            if (Document(request.Document) is not { } document || request.Filter is not { } filter)
            {
                return Results.UnprocessableEntity(new { message = "Check a filter's draft invoices or invoices.", problems = new[] { new { path = "document", code = "invalid", message = "Send document and filter." } } });
            }

            if (!PrebillService.Fields.TryParse(null, filter.F, out var criteria, out var problems))
            {
                return ListResults.Problems(problems);
            }

            var actor = await ActorAsync(http);
            if (!actor.Can(DraftInvoiceService.IssuePermission(document)))
            {
                return Results.Json(new { message = "Your profile doesn't allow issuing these documents.", code = "forbidden" }, statusCode: StatusCodes.Status403Forbidden);
            }

            var (visible, _, _) = await list.VisibleAsync(filter.Query(criteria), actor, ct);
            return Results.Ok(await service.CheckByFilterAsync(document, visible, ct));
        })
            .RequirePermission(Permissions.DraftInvoicesIssue, Permissions.InvoicesIssue);

        // worker=true: also the workers' heartbeat while it waits or runs; a screen following several requests asks it of one per tick.
        endpoints.MapGet("/api/invoice-jobs/{id:guid}", async (Guid id, bool? worker, DraftInvoiceService service, HttpContext http, CancellationToken ct) =>
            await service.RequestAsync(id, await ActorAsync(http), ct, worker ?? false) is { } view ? Results.Ok(view) : Results.NotFound())
            .RequireAuthorization().WithTags("Draft invoices");

        var drafts = endpoints.MapGroup("/api/draft-invoices").WithTags("Draft invoices");
        drafts.MapGet("/", async (string? tab, Guid? clientId, Guid? arrangementId, Guid? officeId, Guid? billingAttorneyId, Guid? prebillId, DateOnly? from, DateOnly? to,
            long? number, string? after, int? pageSize, DraftInvoiceService service, HttpContext http, CancellationToken ct) =>
            Results.Ok(await service.ListAsync(new DraftInvoiceQuery(tab, clientId, arrangementId, officeId, billingAttorneyId, prebillId, from, to, number, after, pageSize ?? 25),
                await ActorAsync(http), ct)))
            .RequireAuthorization();
        drafts.MapGet("/{id:guid}", async (Guid id, DraftInvoiceService service, HttpContext http, CancellationToken ct) =>
            await service.GetAsync(id, await ActorAsync(http), ct) is { } view ? Results.Ok(view) : Results.NotFound())
            .RequireAuthorization();
        drafts.MapGet("/{id:guid}/matters", async (Guid id, int? after, DraftInvoiceService service, HttpContext http, CancellationToken ct) =>
            await service.MattersAsync(id, after, await ActorAsync(http), ct) is { } page ? Results.Ok(page) : Results.NotFound())
            .RequireAuthorization();
        drafts.MapGet("/{id:guid}/history", async (Guid id, Guid? before, DraftInvoiceService service, HttpContext http, CancellationToken ct) =>
            await service.EventsAsync(id, before, await ActorAsync(http), ct) is { } page ? Results.Ok(page) : Results.NotFound())
            .RequireAuthorization();
        // Emitir fatura from approved Draft Invoices (§3.4, plan step 4d): the Pre-bills of these Drafts, or these Pre-bills (≤ 500).
        // Emitir mesmo assim (§3.4.6): naming the Drafts awaiting approval the issuer confirmed needs invoices.issue-unapproved too.
        // The worker checks the issuer again at the commit (AsProfileAsync), so the sign-in is recorded first, as an Export's.
        drafts.MapPost("/issue-invoices", async (IssueFromDraftsBody request, DraftInvoiceService service, ISignIns signIns, HttpContext http, CancellationToken ct) =>
        {
            var anyway = request.UnapprovedConfirmed is { Count: > 0 };
            if (anyway)
            {
                await signIns.RecordAsync(http.User, ct);
            }

            return await IssueAsync("invoice", http, (_, actor) => service.IssueFromDraftsAsync(request.PrebillIds, request.DraftIds, request.Version, request.DueDates, actor, ct,
                request.UnapprovedConfirmed), anyway ? Permissions.InvoicesIssueUnapproved : null);
        })
            .RequirePermission(Permissions.InvoicesIssue);
        drafts.MapPost("/{id:guid}/approve", async (Guid id, DraftApproveRequest request, DraftInvoiceService service, HttpContext http, CancellationToken ct) =>
            await Busy(async () => DraftHttp(await service.ApproveAsync(id, request.Version ?? 0, request.ApproverName, request.Note, await ActorAsync(http), ct))))
            .RequirePermission(Permissions.DraftInvoicesApprove);
        drafts.MapPost("/{id:guid}/undo-approval", async (Guid id, DraftReasonRequest request, DraftInvoiceService service, HttpContext http, CancellationToken ct) =>
            await Busy(async () => DraftHttp(await service.UndoApprovalAsync(id, request.Version ?? 0, request.Reason, await ActorAsync(http), ct))))
            .RequirePermission(Permissions.DraftInvoicesApprove);
    }

    private static async Task<Actor> ActorAsync(HttpContext http)
    {
        var access = await http.AccessAsync();
        return new(http.User.Identity?.Name ?? "unknown", access.Permissions, access.ActiveProfile?.Id);
    }

    /// <summary><c>draft</c> (the default, as before step 4b) or <c>invoice</c>; anything else is null.</summary>
    private static SeriesDocument? Document(string? value) => value?.ToLowerInvariant() switch
    {
        null or "" or "draft" => SeriesDocument.Draft,
        "invoice" => SeriesDocument.Invoice,
        _ => null,
    };

    private static async Task<IResult> IssueAsync(
        string? document, HttpContext http, Func<SeriesDocument, Actor, Task<Outcome<IssueRequestView>>> issue, string? alsoNeeds = null)
    {
        if (Document(document) is not { } kind)
        {
            return Results.UnprocessableEntity(new { message = "Issue draft invoices or invoices.", problems = new[] { new { path = "document", code = "invalid", message = "Use draft or invoice." } } });
        }

        var actor = await ActorAsync(http);
        if (alsoNeeds is not null && !actor.Can(alsoNeeds))
        {
            return Results.Json(new { message = "Your profile doesn't allow issuing invoices from draft invoices awaiting approval.", code = "forbidden" },
                statusCode: StatusCodes.Status403Forbidden);
        }

        return actor.Can(DraftInvoiceService.IssuePermission(kind))
            ? IssueHttp(await issue(kind, actor))
            : Results.Json(new { message = "Your profile doesn't allow issuing these documents.", code = "forbidden" }, statusCode: StatusCodes.Status403Forbidden);
    }

    private static async Task<IResult> IssueByFilterAsync(string? document, HttpContext http, Func<SeriesDocument, Actor, Task<Outcome<BulkIssueView>>> issue)
    {
        if (Document(document) is not { } kind)
        {
            return Results.UnprocessableEntity(new { message = "Issue draft invoices or invoices.", problems = new[] { new { path = "document", code = "invalid", message = "Use draft or invoice." } } });
        }

        var actor = await ActorAsync(http);
        if (!actor.Can(DraftInvoiceService.IssuePermission(kind)))
        {
            return Results.Json(new { message = "Your profile doesn't allow issuing these documents.", code = "forbidden" }, statusCode: StatusCodes.Status403Forbidden);
        }

        return await issue(kind, actor) switch
        {
            { Value: { } value } => Results.Accepted("/api/invoice-jobs", value),
            var outcome => Http(outcome),
        };
    }

    /// <summary>A lock that waited longer than 5 s: 409 <c>busy</c>, nothing saved (prebill-review §3.8.8 "Timeouts").</summary>
    private static async Task<IResult> Busy(Func<Task<IResult>> act)
    {
        try
        {
            return await act();
        }
        catch (PrebillBusyException)
        {
            return Results.Conflict(new { message = "Someone else is saving this prebill; try again.", code = PrebillBusyException.Code });
        }
    }

    private static IResult StateHttp(Outcome<PrebillIssueView> outcome) => Http(outcome);

    private static IResult DraftHttp(Outcome<DraftInvoiceView> outcome) => Http(outcome);

    private static IResult IssueHttp(Outcome<IssueRequestView> outcome) => outcome switch
    {
        { Value: { } value } => Results.Accepted($"/api/invoice-jobs/{value.Id}", new { jobId = value.Id, request = value }),
        { Forbidden: true, Problems: [var p] } => Results.Json(new { message = p.Message, code = p.Code }, statusCode: StatusCodes.Status403Forbidden),
        { Forbidden: true } => Results.Json(new { message = "Your profile doesn't allow issuing invoices from draft invoices awaiting approval.", code = "forbidden" },
            statusCode: StatusCodes.Status403Forbidden),
        _ => Http(outcome),
    };

    private static IResult Http<T>(Outcome<T> outcome) => outcome switch
    {
        { NotFound: true } => Results.NotFound(),
        { Stale: true, Problems: [var p] } => Results.Conflict(new { message = p.Message, code = p.Code }),
        { Stale: true } => Results.Conflict(new { message = "This changed since you loaded it. Reload it and try again.", code = "stale" }),
        { Value: { } value } => Results.Ok(value),
        _ => Results.UnprocessableEntity(new { message = "Some fields need attention.", problems = outcome.Problems }),
    };
}

internal sealed record DraftVersionRequest(int? Version);

internal sealed record DraftInstructionRequest(int? Version, string? Instruction);

internal sealed record DraftReasonRequest(int? Version, string? Reason);

internal sealed record DraftApproveRequest(int? Version, string? ApproverName, string? Note);

internal sealed record ForwardRequest(int? Version, string? Document);

internal sealed record IssueRequestBody(int? Version, Dictionary<int, DateOnly>? DueDates, string? Document);

internal sealed record BulkIssueBody(IReadOnlyList<Guid>? PrebillIds, string? Document, BulkIssueFilter? Filter = null, int? ExpectedCount = null);

/// <summary><i>Emitir fatura</i> from approved Draft Invoices (plan step 4d): Draft ids (their Pre-bills) or Pre-bill ids; a version and due dates for one.</summary>
/// <summary><c>unapprovedConfirmed</c>: the Drafts awaiting approval the issuer confirmed issuing anyway (§3.4.6), one Pre-bill only.</summary>
internal sealed record IssueFromDraftsBody(
    IReadOnlyList<Guid>? PrebillIds, IReadOnlyList<Guid>? DraftIds, int? Version, Dictionary<int, DateOnly>? DueDates, IReadOnlyList<Guid>? UnapprovedConfirmed);

/// <summary>
/// The Pre-bills list's filters a bulk issue by filter takes (§3.4.5); the state is the document's forwarded state. <paramref name="F"/>: the
/// list's <c>f</c> conditions (the number, <see cref="PrebillService.Fields"/>).
/// </summary>
internal sealed record BulkIssueFilter(Guid? ClientId, Guid? ArrangementId, Guid? BatchId, Guid? BillingAttorneyId, DateOnly? FeesTo, string[]? F = null)
{
    public PrebillQuery Query(ListCriteria<Prebill> criteria) =>
        new(null, ClientId, ArrangementId, BatchId, BillingAttorneyId, FeesTo, null, 1, Criteria: criteria);
}
