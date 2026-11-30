using LegalDesk.Modules.Legal.Application;
using LegalDesk.Modules.Legal.Contracts;
using LegalDesk.Modules.Legal.Domain;
using LegalDesk.Platform.Identity.Contracts;
using LegalDesk.Platform.Tenancy.Contracts.Lists;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace LegalDesk.Modules.Legal.Api;

/// <summary>
/// Reference Lists API (docs/specs/pilot-fields.md §1): <c>/api/reference-lists/{list}</c>. Any signed-in User reads (pickers
/// and lists need them); creating and changing entries needs <c>configuration.manage</c>. There is no delete.
/// </summary>
internal static class ReferenceListEndpoints
{
    public static void Map(IEndpointRouteBuilder endpoints)
    {
        var read = endpoints.MapGroup("/api/reference-lists/{list}").RequireAuthorization().WithTags("Reference Lists");
        var admin = endpoints.MapGroup("/api/reference-lists/{list}").RequirePermission(Permissions.ConfigurationManage).WithTags("Reference Lists");

        // ids: the entries with these ids (the labels of chosen filter values), at most 100.
        read.MapGet("/", (string list, string? search, bool? active, Guid? practiceAreaId, Guid[]? ids, int? page, int? pageSize, string? sort, string[]? f,
            ReferenceListService service, CancellationToken ct) =>
        {
            var query = new ReferenceEntryQuery(search, active, practiceAreaId, page ?? 1, pageSize ?? 25, ids?.Take(100).ToList());
            return Dispatch(list, new ListVisitor(service, query, sort, f, ct));
        });

        read.MapGet("/export", (string list, string? search, bool? active, Guid? practiceAreaId, string? sort, string[]? f,
            ReferenceListService service, LegalClock clock, CancellationToken ct) =>
            Dispatch(list, new ExportVisitor(service, new ReferenceEntryQuery(search, active, practiceAreaId, 1, 1), sort, f, list, clock.Today, ct)));

        read.MapGet("/{id:guid}", (string list, Guid id, ReferenceListService service, CancellationToken ct) =>
            Dispatch(list, new GetVisitor(service, id, ct)));

        admin.MapPost("/", (string list, ReferenceEntryRequest request, ReferenceListService service, HttpContext http, CancellationToken ct) =>
            Dispatch(list, new CreateVisitor(service, request, ClientEndpoints.ActorOf(http), list, ct)));

        admin.MapPut("/{id:guid}", (string list, Guid id, ReferenceEntryRequest request, ReferenceListService service, HttpContext http, CancellationToken ct) =>
            Dispatch(list, new UpdateVisitor(service, id, request, ClientEndpoints.ActorOf(http), ct)));
    }

    /// <summary>Runs <paramref name="visitor"/> with the entity type of <paramref name="list"/>; 404 for a list that doesn't exist.</summary>
    private static Task<IResult> Dispatch(string list, IVisitor visitor) => ReferenceLists.BySlug.TryGetValue(list, out var kind)
        ? kind switch
        {
            ReferenceList.Office => visitor.RunAsync<Office>(),
            ReferenceList.PracticeArea => visitor.RunAsync<PracticeArea>(),
            ReferenceList.PracticeSubarea => visitor.RunAsync<PracticeSubarea>(),
            ReferenceList.PracticeGroup => visitor.RunAsync<PracticeGroup>(),
            _ => visitor.RunAsync<ClientGroup>(),
        }
        : Task.FromResult(Results.NotFound());

    private interface IVisitor
    {
        Task<IResult> RunAsync<T>() where T : ReferenceListEntry, new();
    }

    private sealed class ListVisitor(ReferenceListService service, ReferenceEntryQuery query, string? sort, string[]? f, CancellationToken ct) : IVisitor
    {
        public async Task<IResult> RunAsync<T>() where T : ReferenceListEntry, new() =>
            ReferenceListFields<T>.Fields.TryParse(sort, f, out var criteria, out var problems)
                ? Results.Ok(await service.ListAsync(query, criteria, ct))
                : ListResults.Problems(problems);
    }

    private sealed class ExportVisitor(
        ReferenceListService service, ReferenceEntryQuery query, string? sort, string[]? f, string list, DateOnly today, CancellationToken ct) : IVisitor
    {
        public async Task<IResult> RunAsync<T>() where T : ReferenceListEntry, new() =>
            ReferenceListFields<T>.Fields.TryParse(sort, f, out var criteria, out var problems)
                ? ListResults.Export(await service.ExportAsync(query, criteria, ct), ListCsv.FileName(list, today), ct)
                : ListResults.Problems(problems);
    }

    private sealed class GetVisitor(ReferenceListService service, Guid id, CancellationToken ct) : IVisitor
    {
        public async Task<IResult> RunAsync<T>() where T : ReferenceListEntry, new() =>
            await service.GetAsync<T>(id, ct) is { } entry ? Results.Ok(entry) : Results.NotFound();
    }

    private sealed class CreateVisitor(ReferenceListService service, ReferenceEntryRequest request, Actor actor, string list, CancellationToken ct) : IVisitor
    {
        public async Task<IResult> RunAsync<T>() where T : ReferenceListEntry, new() =>
            ToHttp(await service.CreateAsync<T>(request.ToData(), request.PracticeAreaId, actor, ct), list, created: true);
    }

    private sealed class UpdateVisitor(ReferenceListService service, Guid id, ReferenceEntryRequest request, Actor actor, CancellationToken ct) : IVisitor
    {
        public async Task<IResult> RunAsync<T>() where T : ReferenceListEntry, new() =>
            ToHttp(await service.UpdateAsync<T>(id, request.Version ?? -1, request.ToData(), actor, ct), list: null);
    }

    private static IResult ToHttp(Outcome<ReferenceEntryView> outcome, string? list, bool created = false) => outcome switch
    {
        { NotFound: true } => Results.NotFound(),
        { Stale: true } => Results.Conflict(new { message = "This entry changed since you loaded it. Reload it and try again." }),
        { Value: { } entry } => created ? Results.Created($"/api/reference-lists/{list}/{entry.Id}", entry) : Results.Ok(entry),
        _ => Results.UnprocessableEntity(new { message = "Some fields need attention.", problems = outcome.Problems }),
    };
}

/// <summary>An entry as sent; <see cref="PracticeAreaId"/> only when creating a sub-area (it is fixed afterwards).</summary>
internal sealed record ReferenceEntryRequest(int? Version, string? Code, string? Name, string? NameEn, string? NameEs, bool? Active, Guid? PracticeAreaId)
{
    public ReferenceEntryData ToData() => new(Code, Name ?? "", NameEn, NameEs, Active ?? true);
}
