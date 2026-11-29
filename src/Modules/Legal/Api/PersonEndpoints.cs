using LegalDesk.Modules.Legal.Application;
using LegalDesk.Modules.Legal.Domain;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace LegalDesk.Modules.Legal.Api;

/// <summary>
/// A Person on its own (ADR-0033): created first when another module's role needs a new Person (e.g. a Professional), and
/// its identity edited from that role's screen. Any signed-in User of the Tenant, as for Clients.
/// </summary>
internal static class PersonEndpoints
{
    public static void Map(IEndpointRouteBuilder endpoints)
    {
        var persons = endpoints.MapGroup("/api/persons").RequireAuthorization().WithTags("Persons");

        persons.MapPost("/", async (PersonData request, PersonService service, HttpContext http, CancellationToken ct) =>
            ToHttp(await service.CreateAsync(request, ClientEndpoints.ActorOf(http), ct), created: true));

        persons.MapGet("/{id:guid}", async (Guid id, PersonService service, CancellationToken ct) =>
            await service.GetAsync(id, ct) is { } person ? Results.Ok(PersonResponse.From(person)) : Results.NotFound());

        persons.MapPut("/{id:guid}/identity", async (Guid id, UpdateIdentityRequest request, PersonService service, HttpContext http, CancellationToken ct) =>
            ToHttp(await service.UpdateIdentityAsync(id, request.Version, request.Person, ClientEndpoints.ActorOf(http), ct)));
    }

    private static IResult ToHttp(Outcome<Person> outcome, bool created = false) => outcome switch
    {
        { NotFound: true } => Results.NotFound(),
        { Stale: true } => Results.Conflict(new { message = "This Person changed since you loaded it. Reload it and try again." }),
        { Value: { } person } => created ? Results.Created($"/api/persons/{person.Id}", PersonResponse.From(person)) : Results.Ok(PersonResponse.From(person)),
        _ => Results.UnprocessableEntity(new { message = "Some fields need attention.", problems = outcome.Problems }),
    };
}

/// <summary>The identity values (addresses are ignored here) and the version they were read at.</summary>
internal sealed record UpdateIdentityRequest(int Version, PersonData Person);
