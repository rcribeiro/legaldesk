using LegalDesk.Modules.Billing.Application;
using LegalDesk.Modules.Billing.Application.Prebills;
using LegalDesk.Modules.Billing.Domain;
using LegalDesk.Modules.Billing.Infrastructure;
using LegalDesk.Platform.Identity.Contracts;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;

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
        prebills.MapGet("/", async (PrebillState? state, Guid? clientId, Guid? arrangementId, Guid? batchId, Guid? billingAttorneyId, DateOnly? feesTo,
            string? after, int? pageSize, PrebillService service, HttpContext http, CancellationToken ct) =>
            Results.Ok(await service.ListAsync(new PrebillQuery(state, clientId, arrangementId, batchId, billingAttorneyId, feesTo, after, pageSize ?? 25), await ActorAsync(http), ct)))
            .RequirePermission(Permissions.PrebillsView);
        // The summary (prebill-review §3.14); include=sections adds the deprecated sections and Payor amounts until §8 step 4.
        prebills.MapGet("/{id:guid}", async (Guid id, string? include, PrebillService service, HttpContext http, CancellationToken ct) =>
            await service.GetAsync(id, await ActorAsync(http), ct, sections: include == "sections") is { } prebill ? Results.Ok(prebill) : Results.NotFound())
            .RequirePermission(Permissions.PrebillsView);
        // Lines of one section by its position (or Matter id), keyset ≤ 200 (prebill-review §3.14).
        prebills.MapGet("/{id:guid}/lines", async (Guid id, Guid? matterId, int? matterPosition, PrebillLineKind? kind, string? after, int? at, int? pageSize, PrebillService service, HttpContext http, CancellationToken ct) =>
            Read(await service.LinesAsync(id, matterId, matterPosition, kind, after, pageSize ?? 50, await ActorAsync(http), ct, at)))
            .RequirePermission(Permissions.PrebillsView);
        prebills.MapGet("/{id:guid}/history", async (Guid id, string? after, int? pageSize, PrebillService service, HttpContext http, CancellationToken ct) =>
            Read(await service.HistoryAsync(id, after, pageSize ?? 50, await ActorAsync(http), ct)))
            .RequirePermission(Permissions.PrebillsView);
        prebills.MapGet("/{id:guid}/matters", async (Guid id, string? sort, string? dir, string? after, int? pageSize, PrebillService service, HttpContext http, CancellationToken ct) =>
            Read(await service.SectionsAsync(id, sort, dir, after, pageSize ?? PrebillService.SectionsPage, await ActorAsync(http), ct)))
            .RequirePermission(Permissions.PrebillsView);
        prebills.MapGet("/{id:guid}/matters/{matterId:guid}", async (Guid id, Guid matterId, PrebillService service, HttpContext http, CancellationToken ct) =>
            await service.SectionAsync(id, matterId, await ActorAsync(http), ct) is { } section ? Results.Ok(section) : Results.NotFound())
            .RequirePermission(Permissions.PrebillsView);
        prebills.MapGet("/{id:guid}/matters/{matterId:guid}/payors", async (Guid id, Guid matterId, string? after, PrebillService service, HttpContext http, CancellationToken ct) =>
            Read(await service.SectionPayorsAsync(id, matterId, after, await ActorAsync(http), ct)))
            .RequirePermission(Permissions.PrebillsView);
        prebills.MapGet("/{id:guid}/payors", async (Guid id, string? sort, string? dir, string? after, int? pageSize, PrebillService service, HttpContext http, CancellationToken ct) =>
            Read(await service.PayorsAsync(id, sort, dir, after, pageSize ?? PrebillService.PayorsPage, await ActorAsync(http), ct)))
            .RequirePermission(Permissions.PrebillsView);
        prebills.MapGet("/{id:guid}/payors/{position:int}", async (Guid id, int position, PrebillService service, HttpContext http, CancellationToken ct) =>
            await service.PayorAsync(id, position, await ActorAsync(http), ct) is { } payor ? Results.Ok(payor) : Results.NotFound())
            .RequirePermission(Permissions.PrebillsView);
        prebills.MapGet("/{id:guid}/payors/{position:int}/matters", async (Guid id, int position, string? after, PrebillService service, HttpContext http, CancellationToken ct) =>
            Read(await service.PayorMattersAsync(id, position, after, await ActorAsync(http), ct)))
            .RequirePermission(Permissions.PrebillsView);
        prebills.MapGet("/{id:guid}/professionals", async (Guid id, string? after, int? pageSize, PrebillService service, HttpContext http, CancellationToken ct) =>
            Read(await service.ProfessionalsAsync(id, after, pageSize ?? 50, await ActorAsync(http), ct)))
            .RequirePermission(Permissions.PrebillsView);
        prebills.MapPost("/{id:guid}/cancel", async (Guid id, CancelPrebillRequest request, PrebillService service, HttpContext http, CancellationToken ct) =>
            await service.CancelAsync(id, request.Version ?? 0, request.Reason, await ActorAsync(http), ct) switch
            {
                { NotFound: true } => Results.NotFound(),
                { Stale: true } => Results.Conflict(new { message = "This Pre-bill changed or is no longer in review. Reload it and try again.", code = "prebill-changed" }),
                { Value: { } view } => Results.Ok(view),
                var outcome => Results.UnprocessableEntity(new { message = "Some fields need attention.", problems = outcome.Problems }),
            }).RequirePermission(Permissions.PrebillsCancel);

        var batches = endpoints.MapGroup("/api/prebill-batches").WithTags("Pre-bill batches");
        batches.MapPost("/", async (StartBatch request, PrebillBatchService service, HttpContext http, CancellationToken ct) =>
        {
            var access = await http.AccessAsync();
            var outcome = await service.StartAsync(request, Actor(http, access), access.ActiveProfile?.Id, http.Request.Headers["Idempotency-Key"].FirstOrDefault(), ct);
            return BatchHttp(outcome, accepted: true);
        }).RequirePermission(Permissions.PrebillBatchesRun);
        // The User's batches, or everyone's with prebill-batches.view-all and everyone=true (ADR-0047 §14).
        batches.MapGet("/", async (string? tab, bool? everyone, string? after, int? pageSize, PrebillBatchService service, HttpContext http, CancellationToken ct) =>
            Results.Ok(await service.ListAsync(tab, everyone ?? false, after, pageSize ?? 25, await ActorAsync(http), ct)))
            .RequirePermission(Permissions.PrebillBatchesRun, Permissions.PrebillBatchesViewAll);
        batches.MapGet("/{id:guid}", async (Guid id, PrebillBatchService service, HttpContext http, CancellationToken ct) =>
            await service.GetAsync(id, await ActorAsync(http), ct) is { } batch ? Results.Ok(batch) : Results.NotFound())
            .RequireAuthorization();
        batches.MapGet("/{id:guid}/units", async (Guid id, PrebillUnitOutcome? outcome, string? after, int? pageSize, PrebillBatchService service, HttpContext http, CancellationToken ct) =>
            await service.UnitsAsync(id, outcome, after, pageSize ?? 50, await ActorAsync(http), ct) is { } page ? Results.Ok(page) : Results.NotFound())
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

internal sealed record RerunRequest(IReadOnlyList<Guid>? ArrangementIds);
