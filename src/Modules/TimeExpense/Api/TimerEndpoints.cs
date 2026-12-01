using LegalDesk.Modules.TimeExpense.Application;
using LegalDesk.Platform.Identity.Contracts;
using LegalDesk.Platform.Tenancy.Contracts;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace LegalDesk.Modules.TimeExpense.Api;

/// <summary>
/// Timers (docs/specs/timesheet-productivity.md §3.1): <c>/api/timers</c>, each User's own. Every answer carries the server's
/// <c>now</c> (in the list) or the Timer counted up to it, so the browser displays the time without trusting its own clock.
/// </summary>
internal static class TimerEndpoints
{
    public static void Map(IEndpointRouteBuilder endpoints)
    {
        var timers = endpoints.MapGroup("/api/timers").RequireAuthorization().WithTags("Timers");

        timers.MapGet("/", async (TimerService service, HttpContext http, CancellationToken ct) =>
            Results.Ok(await service.ListAsync(await ActorOfAsync(http), ct)));

        timers.MapPost("/", async (TimerRequest request, TimerService service, HttpContext http, CancellationToken ct) =>
            ToHttp(await service.CreateAsync(request.ToInput(), await ActorOfAsync(http), ct), created: true));

        timers.MapPut("/{id:guid}", async (Guid id, TimerRequest request, TimerService service, HttpContext http, CancellationToken ct) =>
            ToHttp(await service.UpdateAsync(id, request.Version ?? 0, request.ToInput(), await ActorOfAsync(http), ct)));

        timers.MapPost("/{id:guid}/start", async (Guid id, TimerService service, HttpContext http, CancellationToken ct) =>
            ToHttp(await service.StartAsync(id, await ActorOfAsync(http), ct)));

        timers.MapPost("/{id:guid}/pause", async (Guid id, TimerService service, HttpContext http, CancellationToken ct) =>
            ToHttp(await service.PauseAsync(id, await ActorOfAsync(http), ct)));

        timers.MapPost("/{id:guid}/adjust", async (Guid id, AdjustRequest request, TimerService service, HttpContext http, CancellationToken ct) =>
            ToHttp(await service.AdjustAsync(id, request.Seconds, await ActorOfAsync(http), ct)));

        timers.MapPost("/{id:guid}/discard-idle", async (Guid id, IdleRequest request, TimerService service, HttpContext http, CancellationToken ct) =>
            ToHttp(await service.IdleAsync(id, request.IdleFrom, split: false, await ActorOfAsync(http), ct)));

        timers.MapPost("/{id:guid}/split-idle", async (Guid id, IdleRequest request, TimerService service, HttpContext http, CancellationToken ct) =>
            ToHttp(await service.IdleAsync(id, request.IdleFrom, split: true, await ActorOfAsync(http), ct)));

        timers.MapDelete("/{id:guid}", async (Guid id, int? version, TimerService service, HttpContext http, CancellationToken ct) =>
        {
            var outcome = await service.DeleteAsync(id, version, await ActorOfAsync(http), ct);
            return outcome.Value is not null ? Results.NoContent() : ToHttp(outcome);
        });

        // Save as a Time Entry: the form's fields over the Timer's; the entry's rules answer as POST /api/time-entries does.
        timers.MapPost("/{id:guid}/save", async (Guid id, SaveTimerRequest request, TimerService service, HttpContext http, CancellationToken ct) =>
        {
            var outcome = await service.SaveAsEntryAsync(id, request.Version ?? 0, request.ToInput(), await ActorOfAsync(http), ct);
            return outcome switch
            {
                { NotFound: true } => Results.NotFound(),
                { Stale: true } => Results.Conflict(new { message = "This timer changed since you loaded it. Reload it and try again." }),
                { Forbidden: true } => Results.Json(new { message = outcome.Problems.FirstOrDefault()?.Message ?? "Your profile doesn't allow this.", problems = outcome.Problems }, statusCode: StatusCodes.Status403Forbidden),
                { Value: { } entry } => Results.Created($"/api/time-entries/{entry.Id}", entry),
                _ => Results.UnprocessableEntity(new { message = "Some fields need attention.", problems = outcome.Problems }),
            };
        });
    }

    private static async Task<Actor> ActorOfAsync(HttpContext http) =>
        new(http.User.Identity?.Name ?? "unknown", http.User.FindAll(LegalDeskClaims.Roles).Select(c => c.Value).ToList(), (await http.AccessAsync()).Permissions);

    private static IResult ToHttp(Outcome<TimerView> outcome, bool created = false) => outcome switch
    {
        { NotFound: true } => Results.NotFound(),
        { Stale: true } => Results.Conflict(new { message = "This timer changed, or another timer started at the same moment. Reload and try again." }),
        { Forbidden: true } => Results.Json(new { message = outcome.Problems.FirstOrDefault()?.Message ?? "Your profile doesn't allow this.", problems = outcome.Problems }, statusCode: StatusCodes.Status403Forbidden),
        { Value: { } timer } => created ? Results.Created($"/api/timers/{timer.Id}", timer) : Results.Ok(timer),
        _ => Results.UnprocessableEntity(new { message = "Some fields need attention.", problems = outcome.Problems }),
    };
}

internal sealed record TimerRequest(
    int? Version, Guid? ProfessionalId, Guid? MatterId, Guid? ActivityTypeId, string? Narrative, string? Note, string? Title, DateOnly? WorkedOn, bool? Start)
{
    public TimerInput ToInput() => new(ProfessionalId, MatterId, ActivityTypeId, Narrative, Note, Title, WorkedOn, Start ?? false);
}

internal sealed record AdjustRequest(long? Seconds);

internal sealed record IdleRequest(DateTimeOffset? IdleFrom);

internal sealed record SaveTimerRequest(
    int? Version, Guid? ProfessionalId, Guid? MatterId, Guid? ActivityTypeId, DateOnly? WorkedOn, int? Minutes, string? Narrative, string? Note, bool? Billable,
    EbillingInput? Ebilling)
{
    public TimeEntryInput ToInput() => new(ProfessionalId, MatterId, ActivityTypeId, WorkedOn, Minutes, Narrative, Note, Billable, Ebilling: Ebilling);
}
