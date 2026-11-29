using System.Text.Json.Nodes;
using LegalDesk.Modules.Legal.Application;
using LegalDesk.Modules.Legal.Domain;
using LegalDesk.Modules.Legal.Infrastructure.CompanyRegistry;
using LegalDesk.Platform.Identity.Contracts;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace LegalDesk.Modules.Legal.Api;

/// <summary>Clients and Persons API (docs/specs/clients-and-matters.md). Any signed-in User of the Tenant.</summary>
internal static class ClientEndpoints
{
    public static void Map(IEndpointRouteBuilder endpoints)
    {
        var clients = endpoints.MapGroup("/api/clients").RequireAuthorization().WithTags("Clients");

        clients.MapGet("/", async (string? search, OpenStatus? status, ClientStage? stage, PersonKind? kind, bool? withIssues, int? page, int? pageSize, ClientService service, CancellationToken ct) =>
            Results.Ok(await service.ListAsync(new ClientQuery(search, status, stage, kind, page ?? 1, pageSize ?? 25, withIssues), ct)));

        clients.MapGet("/{id:guid}", async (Guid id, ClientService service, CancellationToken ct) =>
            await service.GetAsync(id, ct) is { } client ? Results.Ok(ClientResponse.From(client)) : Results.NotFound());

        clients.MapPost("/", async (CreateClientRequest request, ClientService service, LegalClock clock, HttpContext http, CancellationToken ct) =>
            ToHttp(await service.CreateAsync(new CreateClient(request.Person, request.PersonId, request.ToData(clock.Today)), ActorOf(http), ct), created: true));

        clients.MapPut("/{id:guid}", async (Guid id, UpdateClientRequest request, ClientService service, HttpContext http, CancellationToken ct) =>
            ToHttp(await service.UpdateAsync(id, new UpdateClient(request.Version, request.PersonVersion, request.Person, request.ToData()), ActorOf(http), ct)));

        clients.MapPost("/{id:guid}/close", async (Guid id, StatusRequest request, ClientService service, HttpContext http, CancellationToken ct) =>
            ToHttp(await service.CloseAsync(id, request.Reason, request.On, ActorOf(http), ct)));

        clients.MapPost("/{id:guid}/reopen", async (Guid id, StatusRequest request, ClientService service, HttpContext http, CancellationToken ct) =>
            ToHttp(await service.ReopenAsync(id, request.Reason, ActorOf(http), ct)));

        clients.MapGet("/{id:guid}/history", async (Guid id, ClientService service, CancellationToken ct) =>
            Results.Ok(await service.HistoryAsync(id, ct)));

        // "Buscar dados" (ADR-0027): company data for a CNPJ, server-side; never blocks the User.
        endpoints.MapGet("/api/persons/cnpj/{cnpj}", async (string cnpj, ICompanyRegistry registry, CancellationToken ct) =>
        {
            if (!TaxId.IsValidCnpj(cnpj))
            {
                return Results.UnprocessableEntity(new { message = "This CNPJ is not valid.", problems = new[] { new FieldProblem("person.taxId", "invalid-cnpj", "This CNPJ is not valid.") } });
            }

            var lookup = await registry.LookupAsync(cnpj, ct);
            return lookup.Result switch
            {
                CompanyLookupResult.Found => Results.Ok(lookup.Company),
                CompanyLookupResult.NotFound => Results.NotFound(new { code = "cnpj-not-found", message = "No company with this CNPJ in the Receita Federal registry." }),
                _ => Results.Json(new { code = "lookup-unavailable", message = "The CNPJ lookup is unavailable right now." }, statusCode: StatusCodes.Status503ServiceUnavailable),
            };
        }).RequireAuthorization().WithTags("Clients");

        endpoints.MapGet("/api/persons", async (string taxId, ClientService service, CancellationToken ct) =>
            Results.Ok((await service.FindPersonsAsync(taxId, ct)).Select(PersonResponse.From)))
            .RequireAuthorization().WithTags("Clients");

        // Person merge tool (ADR-0028), for Tenant Admins: the duplicates of a Person (or tax ID), then the merge.
        var merge = endpoints.MapGroup("/api/persons").RequireAuthorization(p => p.RequireRole(LegalDeskRoles.TenantAdmin)).WithTags("Clients");
        merge.MapGet("/merge-candidates", async (Guid? personId, string? taxId, PersonMergeService service, CancellationToken ct) =>
            Results.Ok(await service.CandidatesAsync(personId, taxId, ct)));
        merge.MapPost("/merge", async (MergeRequest request, PersonMergeService service, HttpContext http, CancellationToken ct) =>
            await service.MergeAsync(new MergePersons(request.KeepId, request.MergeIds, request.Person), ActorOf(http), ct) switch
            {
                { Value: { } kept } => Results.Ok(PersonResponse.From(kept)),
                var outcome => Results.UnprocessableEntity(new { message = "The merge needs attention.", problems = outcome.Problems }),
            });
    }

    internal static Actor ActorOf(HttpContext http) =>
        new(http.User.Identity?.Name ?? "unknown", http.User.FindAll(LegalDeskClaims.Roles).Select(c => c.Value).ToList());

    private static IResult ToHttp(Outcome<Client> outcome, bool created = false) => outcome switch
    {
        { NotFound: true } => Results.NotFound(),
        { Stale: true } => Results.Conflict(new { message = "This Client changed since you loaded it. Reload it and try again." }),
        { Value: { } client } => created ? Results.Created($"/api/clients/{client.Id}", ClientResponse.From(client)) : Results.Ok(ClientResponse.From(client)),
        _ => Results.UnprocessableEntity(new { message = "Some fields need attention.", problems = outcome.Problems }),
    };
}

internal sealed record CreateClientRequest(
    PersonData? Person, Guid? PersonId, ClientStage? Stage, DateOnly? OpenedOn, bool? AcceptsNewMatters, bool? Confidential, string? Notes, JsonObject? Custom)
{
    public ClientData ToData(DateOnly today) =>
        new(Stage ?? ClientStage.Active, OpenedOn ?? today, AcceptsNewMatters ?? true, Confidential ?? false, Notes, Custom);
}

internal sealed record UpdateClientRequest(
    int Version, int PersonVersion, PersonData Person, ClientStage Stage, DateOnly OpenedOn, bool AcceptsNewMatters, bool Confidential, string? Notes, JsonObject? Custom)
{
    public ClientData ToData() => new(Stage, OpenedOn, AcceptsNewMatters, Confidential, Notes, Custom);
}

internal sealed record StatusRequest(string? Reason, DateOnly? On);

/// <summary>Merge <paramref name="MergeIds"/> into <paramref name="KeepId"/>, with the identity values chosen (addresses are all kept).</summary>
internal sealed record MergeRequest(Guid KeepId, IReadOnlyList<Guid> MergeIds, PersonData Person);

internal sealed record ClientResponse(
    Guid Id, string Code, int Version, ClientStage Stage, OpenStatus Status, DateOnly OpenedOn, DateOnly? ClosedOn,
    bool AcceptsNewMatters, bool Confidential, string? Notes, JsonObject Custom, PersonResponse Person,
    string CreatedBy, DateTimeOffset CreatedAt, string UpdatedBy, DateTimeOffset UpdatedAt)
{
    public static ClientResponse From(Client c) => new(
        c.Id, c.Code, c.Version, c.Stage, c.Status, c.OpenedOn, c.ClosedOn, c.AcceptsNewMatters, c.Confidential, c.Notes,
        c.CustomFields, PersonResponse.From(c.Person), c.CreatedBy, c.CreatedAt, c.UpdatedBy, c.UpdatedAt);
}

internal sealed record PersonResponse(
    Guid Id, int Version, PersonKind Kind, string Name, string? TradeName, string? TaxId, string? StateRegistration,
    string? MunicipalRegistration, string? Email, string? Phone, IReadOnlyList<Address> Addresses)
{
    public static PersonResponse From(Person p) => new(
        p.Id, p.Version, p.Kind, p.Name, p.TradeName, p.TaxId, p.StateRegistration, p.MunicipalRegistration, p.Email, p.Phone, p.Addresses);
}
