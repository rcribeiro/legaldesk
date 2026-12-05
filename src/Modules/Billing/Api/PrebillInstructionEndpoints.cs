using LegalDesk.Modules.Billing.Application;
using LegalDesk.Modules.Billing.Application.Prebills;
using LegalDesk.Modules.Billing.Domain;
using LegalDesk.Platform.Identity.Contracts;
using LegalDesk.Platform.Tenancy.Contracts.Lists;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace LegalDesk.Modules.Billing.Api;

/// <summary>
/// <c>/api/prebills/{id}/instructions</c> (docs/specs/prebill-review.md §3.7, §3.14): list by keyset (50), add (one, or one per line for
/// up to 500 lines), edit, delete, compose a text and replicate the Pre-bill's text to sections. Reads need <c>prebills.view</c> (or
/// <c>prebills.review-edit</c>, which implies it); writes check the level in <see cref="PrebillInstructions"/>. POST takes an
/// <c>Idempotency-Key</c>; PUT and DELETE carry the row's <c>version</c>. 409 carries <c>stale</c>, <c>prebill-not-in-review</c>,
/// <c>busy</c> or <c>text-exists</c> (with the existing text's <c>id</c>).
/// </summary>
internal static class PrebillInstructionEndpoints
{
    public static void Map(IEndpointRouteBuilder endpoints)
    {
        // Reads and section-level writes: whoever may see the Pre-bill (prebills.view, a review Permission, or a Section Reviewer of one of
        // its sections, prebill-review §3.2); the service decides who writes at each level (a section's own reviewer included).
        var group = endpoints.MapGroup("/api/prebills/{id:guid}/instructions").WithTags("Pre-bills");
        // sort and f (ux-v2 §6, step 8c): the list grammar over level, kind, text, who and when; oldest first when only filtered.
        group.MapGet("/", async (Guid id, PrebillInstructionLevel? level, PrebillInstructionKind? kind, Guid? matterId, Guid? lineId, string? after, int? pageSize,
            string? sort, string[]? f, PrebillInstructions service, CancellationToken ct) =>
        {
            ListCriteria<PrebillInstruction>? criteria = null;
            if (!string.IsNullOrEmpty(sort) || f is { Length: > 0 })
            {
                if (!PrebillInstructions.Fields.TryParse(string.IsNullOrEmpty(sort) ? "at" : sort, f, out criteria, out var problems))
                {
                    return ListResults.Problems(problems);
                }

                if (criteria.CursorProblems(after) is { Count: > 0 } bad)
                {
                    return ListResults.Problems(bad);
                }
            }

            return await service.ListAsync(id, new PrebillInstructionQuery(level, kind, matterId, lineId, after, pageSize ?? PrebillInstructions.PageSizeMax, criteria), ct) is { } page
                ? Results.Ok(page)
                : Results.NotFound();
        })
            .RequireAuthorization().AddEndpointFilter(PrebillEndpoints.Visible);
        group.MapPost("/", async (Guid id, CreateInstruction request, PrebillInstructions service, HttpContext http, CancellationToken ct) =>
            Http(await service.CreateAsync(id, request, IdempotencyKey(http), await ActorAsync(http), ct), created: true))
            .RequireAuthorization().AddEndpointFilter(PrebillEndpoints.Visible);
        group.MapPut("/{instructionId:guid}", async (Guid id, Guid instructionId, UpdateInstruction request, PrebillInstructions service, HttpContext http, CancellationToken ct) =>
            Http(await service.UpdateAsync(id, instructionId, request, await ActorAsync(http), ct)))
            .RequireAuthorization().AddEndpointFilter(PrebillEndpoints.Visible);
        group.MapDelete("/{instructionId:guid}", async (Guid id, Guid instructionId, int? version, PrebillInstructions service, HttpContext http, CancellationToken ct) =>
            version is not { } v
                ? Results.UnprocessableEntity(new { message = "Some fields need attention.", problems = new[] { new FieldProblem("version", "required", "Send the version you read.") } })
                : await service.DeleteAsync(id, instructionId, v, await ActorAsync(http), ct) is var outcome && outcome.Value ? Results.NoContent() : Http(outcome))
            .RequireAuthorization().AddEndpointFilter(PrebillEndpoints.Visible);
        group.MapPost("/compose", async (Guid id, ComposeText request, PrebillInstructions service, HttpContext http, CancellationToken ct) =>
            Http(await service.ComposeAsync(id, request, await ActorAsync(http), ct)))
            .RequireAuthorization().AddEndpointFilter(PrebillEndpoints.Visible);
        group.MapPost("/replicate", async (Guid id, ReplicateText request, PrebillInstructions service, HttpContext http, CancellationToken ct) =>
            Http(await service.ReplicateAsync(id, request, await ActorAsync(http), ct)))
            .RequirePermission(Permissions.PrebillsReviewEdit);
    }

    private static async Task<Actor> ActorAsync(HttpContext http) => new(http.User.Identity?.Name ?? "unknown", (await http.AccessAsync()).Permissions);

    /// <summary>The client's <c>Idempotency-Key</c> header (≤ 200 characters), or null.</summary>
    private static string? IdempotencyKey(HttpContext http) =>
        http.Request.Headers.TryGetValue("Idempotency-Key", out var key) && key.ToString().Trim() is { Length: > 0 and <= 200 } k ? k : null;

    private static IResult Http<T>(Outcome<T> outcome, bool created = false) => outcome switch
    {
        { NotFound: true } => Results.NotFound(),
        { Forbidden: true } => Results.Json(new { message = "You may not write instructions here.", code = "forbidden" }, statusCode: StatusCodes.Status403Forbidden),
        { Stale: true, Problems: [{ Code: "text-exists" } p] } => Results.Conflict(new { message = "This text already exists; edit it instead.", code = p.Code, id = p.Message }),
        { Stale: true, Problems: [{ Code: var code } p] } => Results.Conflict(new { message = p.Message, code }),
        { Stale: true } => Results.Conflict(new { message = "This instruction changed. Reload it and try again.", code = "stale" }),
        { Value: { } value } => created ? Results.Json(value, statusCode: StatusCodes.Status201Created) : Results.Ok(value),
        _ => Results.UnprocessableEntity(new { message = "Some fields need attention.", problems = outcome.Problems }),
    };
}
