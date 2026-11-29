using LegalDesk.Modules.TimeExpense.Application;
using LegalDesk.Modules.TimeExpense.Domain;
using LegalDesk.Platform.Configuration.Contracts;
using LegalDesk.Platform.Identity.Contracts;
using LegalDesk.Platform.Tenancy.Contracts.Lists;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace LegalDesk.Modules.TimeExpense.Api;

/// <summary>
/// Time Entries and Activity Types API (docs/specs/time-entries.md). What a User may record and see comes from their Active
/// Profile's Permissions (ADR-0036; <see cref="TimeEntryService"/>); changing Activity Types needs <c>activity-types.manage</c>.
/// </summary>
internal static class TimeEntryEndpoints
{
    public static void Map(IEndpointRouteBuilder endpoints)
    {
        var entries = endpoints.MapGroup("/api/time-entries").RequireAuthorization().WithTags("Time entries");

        // sort and f as in /api/clients (docs/ux/list-parity.md).
        entries.MapGet("/", async (Guid? professionalId, Guid? matterId, Guid? clientId, DateOnly? from, DateOnly? to, bool? withIssues, int? page, int? pageSize,
            string? sort, string[]? f, TimeEntryService service, HttpContext http, CancellationToken ct) =>
            TimeEntryService.Fields.TryParse(sort, f, out var criteria, out var problems)
                ? Results.Ok(await service.ListAsync(new TimeEntryQuery(professionalId, matterId, clientId, from, to, withIssues, page ?? 1, pageSize ?? 50), criteria, await ActorOfAsync(http), ct))
                : ListResults.Problems(problems));

        entries.MapGet("/export", async (Guid? professionalId, Guid? matterId, Guid? clientId, DateOnly? from, DateOnly? to, bool? withIssues,
            string? sort, string[]? f, TimeEntryService service, TimeExpenseClock clock, HttpContext http, CancellationToken ct) =>
            TimeEntryService.Fields.TryParse(sort, f, out var criteria, out var problems)
                ? ListResults.Export(await service.ExportAsync(new TimeEntryQuery(professionalId, matterId, clientId, from, to, withIssues, 1, 1), criteria, await ActorOfAsync(http), ct),
                    ListCsv.FileName("lancamentos", clock.Today), ct)
                : ListResults.Problems(problems));

        // What the screen needs to enter durations and days (ADR-0034, ADR-0044), from the Tenant Settings; any User reads it.
        entries.MapGet("/settings", async (ITenantSettings settings, CancellationToken ct) =>
        {
            var policy = await TimeEntryPolicy.ReadAsync(settings, ct);
            return Results.Ok(new TimeEntrySettings(policy.IncrementMinutes, "HM", TimeEntryRules.MinutesPerDay, policy.ComplementaryTimeClientId, policy.VacationMatterId));
        });

        // The Cut-off for the Timesheet's banner and date checks (ADR-0042): any User reads it.
        entries.MapGet("/cutoff/status", async (TimeEntryService service, HttpContext http, CancellationToken ct) =>
            Results.Ok(await service.CutoffStatusAsync(await ActorOfAsync(http), ct)));

        entries.MapGet("/{id:guid}", async (Guid id, TimeEntryService service, HttpContext http, CancellationToken ct) =>
            await service.GetAsync(id, await ActorOfAsync(http), ct) is { } entry ? Results.Ok(entry) : Results.NotFound());

        entries.MapPost("/", async (TimeEntryRequest request, TimeEntryService service, HttpContext http, CancellationToken ct) =>
            ToHttp(await service.CreateAsync(request.ToInput(), await ActorOfAsync(http), ct), created: true));

        entries.MapPut("/{id:guid}", async (Guid id, TimeEntryRequest request, TimeEntryService service, HttpContext http, CancellationToken ct) =>
            ToHttp(await service.UpdateAsync(id, request.Version ?? 0, request.ToInput(), await ActorOfAsync(http), ct)));

        entries.MapDelete("/{id:guid}", async (Guid id, int? version, TimeEntryService service, HttpContext http, CancellationToken ct) =>
        {
            var outcome = await service.DeleteAsync(id, version, await ActorOfAsync(http), ct);
            return outcome.Value is not null ? Results.NoContent() : ToHttp(outcome);
        });

        entries.MapPost("/{id:guid}/duplicate", async (Guid id, DuplicateRequest? request, TimeEntryService service, HttpContext http, CancellationToken ct) =>
            ToHttp(await service.DuplicateAsync(id, request?.WorkedOn, await ActorOfAsync(http), ct), created: true));

        var types = endpoints.MapGroup("/api/activity-types").RequireAuthorization().WithTags("Time entries");
        var typesAdmin = endpoints.MapGroup("/api/activity-types").RequirePermission(Permissions.ActivityTypesManage).WithTags("Time entries");

        types.MapGet("/", async (bool? active, string? sort, string[]? f, ActivityTypeService service, CancellationToken ct) =>
            ActivityTypeService.Fields.TryParse(sort, f, out var criteria, out var problems)
                ? Results.Ok((await service.ListAsync(active, criteria, ct)).Select(ActivityTypeResponse.From))
                : ListResults.Problems(problems));

        types.MapGet("/{id:guid}", async (Guid id, ActivityTypeService service, CancellationToken ct) =>
            await service.GetAsync(id, ct) is { } type ? Results.Ok(ActivityTypeResponse.From(type)) : Results.NotFound());

        typesAdmin.MapPost("/", async (ActivityTypeRequest request, ActivityTypeService service, HttpContext http, CancellationToken ct) =>
            ToHttp(await service.CreateAsync(request.ToData(), await ActorOfAsync(http), ct), created: true));

        typesAdmin.MapPut("/{id:guid}", async (Guid id, ActivityTypeRequest request, ActivityTypeService service, HttpContext http, CancellationToken ct) =>
            ToHttp(await service.UpdateAsync(id, request.Version ?? 0, request.ToData(), await ActorOfAsync(http), ct)));
    }

    private static async Task<Actor> ActorOfAsync(HttpContext http) =>
        new(http.User.Identity?.Name ?? "unknown", http.User.FindAll(LegalDeskClaims.Roles).Select(c => c.Value).ToList(), (await http.AccessAsync()).Permissions);

    private static IResult ToHttp(Outcome<TimeEntryView> outcome, bool created = false) => outcome switch
    {
        { NotFound: true } => Results.NotFound(),
        { Stale: true } => Results.Conflict(new { message = "This time entry changed since you loaded it. Reload it and try again." }),
        { Forbidden: true } => Results.Json(new { message = outcome.Problems.FirstOrDefault()?.Message ?? "Your profile doesn't allow this.", problems = outcome.Problems }, statusCode: StatusCodes.Status403Forbidden),
        { Value: { } entry } => created ? Results.Created($"/api/time-entries/{entry.Id}", entry) : Results.Ok(entry),
        _ => Results.UnprocessableEntity(new { message = "Some fields need attention.", problems = outcome.Problems }),
    };

    private static IResult ToHttp(Outcome<ActivityType> outcome, bool created = false) => outcome switch
    {
        { NotFound: true } => Results.NotFound(),
        { Stale: true } => Results.Conflict(new { message = "This Activity Type changed since you loaded it. Reload it and try again." }),
        { Value: { } type } => created ? Results.Created($"/api/activity-types/{type.Id}", ActivityTypeResponse.From(type)) : Results.Ok(ActivityTypeResponse.From(type)),
        _ => Results.UnprocessableEntity(new { message = "Some fields need attention.", problems = outcome.Problems }),
    };
}

/// <summary>A Time Entry as sent: <see cref="Minutes"/> is the time worked in minutes, rounded up to the billing increment on save.</summary>
/// <remarks><see cref="BilledAsProfessionalId"/>: optional; a different value than the current one needs <c>time-entries.change-billed-as</c>.</remarks>
internal sealed record TimeEntryRequest(
    int? Version, Guid? ProfessionalId, Guid? MatterId, Guid? ActivityTypeId, DateOnly? WorkedOn, int? Minutes, string? Narrative, string? Note, bool? Billable,
    Guid? BilledAsProfessionalId = null)
{
    public TimeEntryInput ToInput() => new(ProfessionalId, MatterId, ActivityTypeId, WorkedOn, Minutes, Narrative, Note, Billable, BilledAsProfessionalId);
}

internal sealed record DuplicateRequest(DateOnly? WorkedOn);

/// <summary>
/// Duration entry settings: the Billing Increment in minutes, the display format (HM), the daily maximum, and the Complementary
/// Time Client (whose Matters accept future days) and its Vacation Matter.
/// </summary>
internal sealed record TimeEntrySettings(int IncrementMinutes, string Display, int MaxMinutesPerDay, Guid? ComplementaryTimeClientId, Guid? VacationMatterId);

internal sealed record ActivityTypeRequest(int? Version, string? Name, bool? Active)
{
    public ActivityTypeData ToData() => new(Name ?? "", Active ?? true);
}

internal sealed record ActivityTypeResponse(Guid Id, int Version, string Name, bool Active, string? LegacyId)
{
    public static ActivityTypeResponse From(ActivityType t) => new(t.Id, t.Version, t.Name, t.Active, t.LegacyId);
}
