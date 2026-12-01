using LegalDesk.Modules.TimeExpense.Application;
using LegalDesk.Platform.Identity.Contracts;
using LegalDesk.Platform.Tenancy.Contracts;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace LegalDesk.Modules.TimeExpense.Api;

/// <summary>Scheduled Vacations (docs/specs/timesheet-productivity.md §3.9): <c>/api/scheduled-vacations</c>.</summary>
internal static class ScheduledVacationEndpoints
{
    public static void Map(IEndpointRouteBuilder endpoints)
    {
        var vacations = endpoints.MapGroup("/api/scheduled-vacations").RequireAuthorization().WithTags("Time entries");
        vacations.MapGet("/", async (Guid? professionalId, ScheduledVacationService service, HttpContext http, CancellationToken ct) =>
            await service.ListAsync(professionalId, await ActorOfAsync(http), ct) is { Value: { } list } ? Results.Ok(list) : Results.NotFound());
        vacations.MapPost("/", async (ScheduledVacationInput request, ScheduledVacationService service, HttpContext http, CancellationToken ct) =>
            ToHttp(await service.CreateAsync(request, await ActorOfAsync(http), ct), created: true));
        vacations.MapPut("/{id:guid}", async (Guid id, VacationRequest request, ScheduledVacationService service, HttpContext http, CancellationToken ct) =>
            ToHttp(await service.UpdateAsync(id, request.Version ?? 0, request.ToInput(), await ActorOfAsync(http), ct)));
        vacations.MapPost("/{id:guid}/cancel", async (Guid id, VersionRequest request, ScheduledVacationService service, HttpContext http, CancellationToken ct) =>
            ToHttp(await service.CancelAsync(id, request.Version ?? 0, await ActorOfAsync(http), ct)));
    }

    private static async Task<Actor> ActorOfAsync(HttpContext http) =>
        new(http.User.Identity?.Name ?? "unknown", http.User.FindAll(LegalDeskClaims.Roles).Select(c => c.Value).ToList(), (await http.AccessAsync()).Permissions);

    private static IResult ToHttp(Outcome<VacationResult> outcome, bool created = false) => outcome switch
    {
        { NotFound: true } => Results.NotFound(),
        { Stale: true } => Results.Conflict(new { message = "This vacation changed since you loaded it. Reload it and try again." }),
        { Forbidden: true } => Results.Json(new { message = outcome.Problems.FirstOrDefault()?.Message ?? "Your profile doesn't allow this.", problems = outcome.Problems }, statusCode: StatusCodes.Status403Forbidden),
        { Value: { } v } => created ? Results.Created($"/api/scheduled-vacations/{v.Vacation.Id}", v) : Results.Ok(v),
        _ => Results.UnprocessableEntity(new { message = "Some fields need attention.", problems = outcome.Problems }),
    };
}

internal sealed record VacationRequest(
    int? Version, DateOnly? From, DateOnly? To, int? DailyMinutes, Guid? MatterId, Guid? ActivityTypeId, string? Narrative, string? Note)
{
    public ScheduledVacationInput ToInput() => new(null, From, To, DailyMinutes, MatterId, ActivityTypeId, Narrative, Note);
}

internal sealed record VersionRequest(int? Version);
