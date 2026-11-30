using LegalDesk.Modules.TimeExpense.Application;
using LegalDesk.Platform.Identity.Contracts;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace LegalDesk.Modules.TimeExpense.Api;

/// <summary>
/// Cut-off Unlocks (<c>time-entries.unlock-periods</c>, or Work Group Leaders for their Members) and Reclassification Windows (<c>time-entries.manage-reclassification</c>),
/// ADR-0042 §4. Each is created with a reason and ended early with <c>POST …/{id}/end</c>; nothing is deleted.
/// </summary>
internal static class CutoffExceptionEndpoints
{
    public static void Map(IEndpointRouteBuilder endpoints)
    {
        // time-entries.unlock-periods for anyone; Work Group Leaders for their Members (the service checks which, ADR-0043 §5).
        var unlocks = endpoints.MapGroup("/api/cutoff-unlocks").RequireAuthorization().WithTags("Time entries");
        unlocks.MapGet("/", async (bool? active, Guid? professionalId, CutoffExceptionService service, HttpContext http, CancellationToken ct) =>
            Results.Ok(await service.UnlocksAsync(active, professionalId, await ActorOfAsync(http), ct)));
        unlocks.MapPost("/", async (CutoffUnlockInput input, CutoffExceptionService service, HttpContext http, CancellationToken ct) =>
            ToHttp(await service.UnlockAsync(input, await ActorOfAsync(http), ct), u => $"/api/cutoff-unlocks/{u.Id}"));
        unlocks.MapPost("/{id:guid}/end", async (Guid id, EndRequest? request, CutoffExceptionService service, HttpContext http, CancellationToken ct) =>
            ToHttp(await service.EndUnlockAsync(id, request?.Version, await ActorOfAsync(http), ct)));

        var windows = endpoints.MapGroup("/api/reclassification-windows").RequirePermission(Permissions.TimeEntriesManageReclassification).WithTags("Time entries");
        windows.MapGet("/", async (bool? active, CutoffExceptionService service, CancellationToken ct) => Results.Ok(await service.WindowsAsync(active, ct)));
        windows.MapPost("/", async (ReclassificationWindowInput input, CutoffExceptionService service, HttpContext http, CancellationToken ct) =>
            ToHttp(await service.OpenWindowAsync(input, await ActorOfAsync(http), ct), w => $"/api/reclassification-windows/{w.Id}"));
        windows.MapPost("/{id:guid}/end", async (Guid id, EndRequest? request, CutoffExceptionService service, HttpContext http, CancellationToken ct) =>
            ToHttp(await service.EndWindowAsync(id, request?.Version, await ActorOfAsync(http), ct)));
    }

    private static async Task<Actor> ActorOfAsync(HttpContext http)
    {
        var access = await http.AccessAsync();
        return new(http.User.Identity?.Name ?? "unknown", http.User.FindAll(LegalDeskClaims.Roles).Select(c => c.Value).ToList(), access.Permissions, access.ActsAsAdministrator);
    }

    private static IResult ToHttp<T>(Outcome<T> outcome, Func<T, string>? created = null) => outcome switch
    {
        { NotFound: true } => Results.NotFound(),
        { Stale: true } => Results.Conflict(new { message = "This changed since you loaded it. Reload it and try again." }),
        { Forbidden: true } => Results.Json(new { message = outcome.Problems.FirstOrDefault()?.Message ?? "Your profile doesn't allow this.", problems = outcome.Problems }, statusCode: StatusCodes.Status403Forbidden),
        { Value: { } value } => created is null ? Results.Ok(value) : Results.Created(created(value), value),
        _ => Results.UnprocessableEntity(new { message = "Some fields need attention.", problems = outcome.Problems }),
    };
}

/// <summary>Ends an unlock or a window: the version read, so a changed one isn't ended unseen.</summary>
internal sealed record EndRequest(int? Version);
