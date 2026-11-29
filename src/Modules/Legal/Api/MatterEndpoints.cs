using System.Text.Json.Nodes;
using LegalDesk.Modules.Legal.Application;
using LegalDesk.Modules.Legal.Domain;
using LegalDesk.Platform.Identity.Contracts;
using LegalDesk.Platform.Tenancy.Contracts.Lists;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace LegalDesk.Modules.Legal.Api;

/// <summary>Matters API (docs/specs/clients-and-matters.md). Any signed-in User of the Tenant reads; changes need <c>matters.edit</c> (ADR-0036).</summary>
internal static class MatterEndpoints
{
    private static readonly HashSet<string> Actions =
        ["close", "reopen", "block-time-entries", "unblock-time-entries", "block-expenses", "unblock-expenses", "deactivate", "reactivate"];

    public static void Map(IEndpointRouteBuilder endpoints)
    {
        var matters = endpoints.MapGroup("/api/matters").RequireAuthorization().WithTags("Matters");

        // sort and f as in /api/clients (docs/ux/list-parity.md).
        matters.MapGet("/", async (Guid? clientId, string? search, OpenStatus? status, bool? active, bool? blocked, bool? confidential, bool? withIssues, int? page, int? pageSize,
            string? sort, string[]? f, MatterService service, CancellationToken ct) =>
            MatterService.Fields.TryParse(sort, f, out var criteria, out var problems)
                ? Results.Ok(await service.ListAsync(new MatterQuery(clientId, search, status, active, page ?? 1, pageSize ?? 25, blocked, confidential, withIssues), criteria, ct))
                : ListResults.Problems(problems));

        matters.MapGet("/export", async (Guid? clientId, string? search, OpenStatus? status, bool? active, bool? blocked, bool? confidential, bool? withIssues,
            string? sort, string[]? f, MatterService service, LegalClock clock, CancellationToken ct) =>
            MatterService.Fields.TryParse(sort, f, out var criteria, out var problems)
                ? Results.File(await service.ExportCsvAsync(new MatterQuery(clientId, search, status, active, 1, 1, blocked, confidential, withIssues), criteria, ct),
                    ListCsv.ContentType, ListCsv.FileName("casos", clock.Today))
                : ListResults.Problems(problems));

        matters.MapGet("/{id:guid}", async (Guid id, MatterService service, CancellationToken ct) =>
            await service.GetAsync(id, ct) is { } matter
                ? Results.Ok(MatterResponse.From(matter, await service.PersonNamesAsync(matter.Payors.Select(p => p.PersonId), ct)))
                : Results.NotFound());

        matters.MapPost("/", async (CreateMatterRequest request, MatterService service, LegalClock clock, HttpContext http, CancellationToken ct) =>
            ToHttp(await service.CreateAsync(request.ClientId, request.ToData(clock.Today), ClientEndpoints.ActorOf(http), ct), created: true))
            .RequirePermission(Permissions.MattersEdit);

        matters.MapPut("/{id:guid}", async (Guid id, UpdateMatterRequest request, MatterService service, HttpContext http, CancellationToken ct) =>
            ToHttp(await service.UpdateAsync(id, request.Version, request.ToData(), ClientEndpoints.ActorOf(http), ct)))
            .RequirePermission(Permissions.MattersEdit);

        matters.MapPost("/{id:guid}/{action}", async (Guid id, string action, StatusRequest request, MatterService service, HttpContext http, CancellationToken ct) =>
            Actions.Contains(action)
                ? ToHttp(await service.ChangeStatusAsync(id, action, request.Reason, request.On, ClientEndpoints.ActorOf(http), ct))
                : Results.NotFound())
            .RequirePermission(Permissions.MattersEdit);

        matters.MapGet("/{id:guid}/history", async (Guid id, MatterService service, CancellationToken ct) =>
            Results.Ok(await service.HistoryAsync(id, ct)));
    }

    private static IResult ToHttp(Outcome<Matter> outcome, bool created = false) => outcome switch
    {
        { NotFound: true } => Results.NotFound(),
        { Stale: true } => Results.Conflict(new { message = "This Matter changed since you loaded it. Reload it and try again." }),
        { Value: { } matter } => created ? Results.Created($"/api/matters/{matter.Id}", MatterResponse.From(matter)) : Results.Ok(MatterResponse.From(matter)),
        _ => Results.UnprocessableEntity(new { message = "Some fields need attention.", problems = outcome.Problems }),
    };
}

internal sealed record CreateMatterRequest(
    Guid ClientId, string Title, string? Description, Guid? ParentMatterId, DateOnly? OpenedOn, bool? Confidential, IReadOnlyList<PayorData>? Payors, JsonObject? Custom)
{
    public MatterData ToData(DateOnly today) => new(Title, Description, ParentMatterId, OpenedOn ?? today, Confidential ?? false, Payors ?? [], Custom);
}

internal sealed record UpdateMatterRequest(
    int Version, string Title, string? Description, Guid? ParentMatterId, DateOnly OpenedOn, bool Confidential, IReadOnlyList<PayorData> Payors, JsonObject? Custom)
{
    public MatterData ToData() => new(Title, Description, ParentMatterId, OpenedOn, Confidential, Payors, Custom);
}

internal sealed record MatterResponse(
    Guid Id, string Number, int Version, string Title, string? Description, Guid? ParentMatterId, OpenStatus Status, DateOnly OpenedOn,
    DateOnly? ClosedOn, bool TimeEntriesBlocked, bool ExpensesBlocked, bool Active, bool Confidential, IReadOnlyList<PayorResponse> Payors,
    JsonObject Custom, MatterClient Client, string CreatedBy, DateTimeOffset CreatedAt, string UpdatedBy, DateTimeOffset UpdatedAt)
{
    /// <param name="names">Payor names by Person id, when the caller has them (GET); otherwise names are null.</param>
    public static MatterResponse From(Matter m, IReadOnlyDictionary<Guid, string>? names = null) => new(
        m.Id, m.Number, m.Version, m.Title, m.Description, m.ParentMatterId, m.Status, m.OpenedOn, m.ClosedOn, m.TimeEntriesBlocked,
        m.ExpensesBlocked, m.Active, m.Confidential,
        m.Payors.Select(p => new PayorResponse(p.PersonId, names?.GetValueOrDefault(p.PersonId), p.AddressId, p.Share)).ToList(),
        m.CustomFields,
        new MatterClient(m.Client.Id, m.Client.Code, m.Client.Person.Name, m.Client.PersonId), m.CreatedBy, m.CreatedAt, m.UpdatedBy, m.UpdatedAt);
}

internal sealed record MatterClient(Guid Id, string Code, string Name, Guid PersonId);

internal sealed record PayorResponse(Guid PersonId, string? PersonName, Guid? AddressId, decimal Share);
