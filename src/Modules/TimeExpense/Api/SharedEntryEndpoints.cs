using LegalDesk.Modules.TimeExpense.Application;
using LegalDesk.Modules.TimeExpense.Domain;
using LegalDesk.Platform.Identity.Contracts;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace LegalDesk.Modules.TimeExpense.Api;

/// <summary>Shared Entries (docs/specs/timesheet-productivity.md §3.10): offering an entry, and the colleague's inbox.</summary>
internal static class SharedEntryEndpoints
{
    public static void Map(IEndpointRouteBuilder endpoints)
    {
        var entries = endpoints.MapGroup("/api/time-entries").RequireAuthorization().WithTags("Time entries");
        entries.MapGet("/{id:guid}/shares", async (Guid id, SharedEntryService service, HttpContext http, CancellationToken ct) =>
            ToHttp(await service.OfferedAsync(id, await ActorOfAsync(http), ct)));
        entries.MapPost("/{id:guid}/shares", async (Guid id, ShareRequest request, SharedEntryService service, HttpContext http, CancellationToken ct) =>
            ToHttp(await service.OfferAsync(id, request.Colleagues ?? [], await ActorOfAsync(http), ct)));
        entries.MapDelete("/{id:guid}/shares/{colleagueId:guid}", async (Guid id, Guid colleagueId, SharedEntryService service, HttpContext http, CancellationToken ct) =>
            ToHttp(await service.WithdrawAsync(id, colleagueId, await ActorOfAsync(http), ct)));

        var shared = endpoints.MapGroup("/api/shared-entries").RequireAuthorization().WithTags("Time entries");
        shared.MapGet("/", async (Guid? professionalId, SharedEntryStatus? status, string? after, int? pageSize, SharedEntryService service, HttpContext http, CancellationToken ct) =>
            ToHttp(await service.InboxAsync(professionalId, status, after, pageSize ?? 50, await ActorOfAsync(http), ct)));
        shared.MapPost("/{id:guid}/accept", async (Guid id, AcceptRequest request, SharedEntryService service, HttpContext http, CancellationToken ct) =>
            ToHttp(await service.AcceptAsync(id, request.Version ?? 0, request.Edits, await ActorOfAsync(http), ct)));
        shared.MapPost("/{id:guid}/reject", async (Guid id, RejectShareRequest request, SharedEntryService service, HttpContext http, CancellationToken ct) =>
            ToHttp(await service.RejectAsync(id, request.Version ?? 0, request.Note, await ActorOfAsync(http), ct)));
        shared.MapPost("/accept", async (BulkAcceptRequest request, SharedEntryService service, HttpContext http, CancellationToken ct) =>
            ToHttp(await service.AcceptManyAsync(request.Items ?? [], await ActorOfAsync(http), ct)));
    }

    private static async Task<Actor> ActorOfAsync(HttpContext http) =>
        new(http.User.Identity?.Name ?? "unknown", http.User.FindAll(LegalDeskClaims.Roles).Select(c => c.Value).ToList(), (await http.AccessAsync()).Permissions);

    private static IResult ToHttp<T>(Outcome<T> outcome) => outcome switch
    {
        { NotFound: true } => Results.NotFound(),
        { Stale: true } => Results.Conflict(new { message = "This shared entry changed since you loaded it. Reload it and try again." }),
        { Forbidden: true } => Results.Json(new { message = outcome.Problems.FirstOrDefault()?.Message ?? "Your profile doesn't allow this.", problems = outcome.Problems }, statusCode: StatusCodes.Status403Forbidden),
        { Value: { } v } => Results.Ok(v),
        _ => Results.UnprocessableEntity(new { message = "Some fields need attention.", problems = outcome.Problems }),
    };
}

internal sealed record ShareRequest(IReadOnlyList<ShareInput>? Colleagues);

internal sealed record AcceptRequest(int? Version, AcceptInput? Edits);

internal sealed record RejectShareRequest(int? Version, string? Note);

internal sealed record BulkAcceptRequest(IReadOnlyList<VersionedId>? Items);
