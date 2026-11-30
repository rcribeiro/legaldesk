using LegalDesk.Modules.TimeExpense.Application;
using LegalDesk.Platform.Identity.Contracts;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace LegalDesk.Modules.TimeExpense.Api;

/// <summary>
/// Code Sets and E-billing Codes (ADR-0037 §1; docs/specs/ebilling.md). Any User reads them; changes need <c>ebilling.manage</c>
/// (ADR-0036 §10, the <c>ebilling.*</c> family).
/// </summary>
internal static class EbillingEndpoints
{
    public static void Map(IEndpointRouteBuilder endpoints)
    {
        var read = endpoints.MapGroup("/api/ebilling").RequireAuthorization().WithTags("E-billing");
        var manage = endpoints.MapGroup("/api/ebilling").RequirePermission(Permissions.EbillingManage).WithTags("E-billing");

        read.MapGet("/seed-sets", async (EbillingCodeSetService service, CancellationToken ct) => Results.Ok(await service.SeedSetsAsync(ct)));

        manage.MapPost("/seed-sets/{key}/activate", async (string key, EbillingCodeSetService service, HttpContext http, CancellationToken ct) =>
            ToHttp(await service.ActivateSeedAsync(key, await ActorOfAsync(http), ct), created: true));

        read.MapGet("/code-sets", async (bool? active, EbillingCodeSetService service, CancellationToken ct) => Results.Ok(await service.ListAsync(active, ct)));

        read.MapGet("/code-sets/{id:guid}", async (Guid id, EbillingCodeSetService service, CancellationToken ct) =>
            await service.GetAsync(id, ct) is { } set ? Results.Ok(set) : Results.NotFound());

        manage.MapPost("/code-sets", async (CodeSetRequest request, EbillingCodeSetService service, HttpContext http, CancellationToken ct) =>
            ToHttp(await service.CreateAsync(request.ToInput(), await ActorOfAsync(http), ct), created: true));

        manage.MapPut("/code-sets/{id:guid}", async (Guid id, CodeSetRequest request, EbillingCodeSetService service, HttpContext http, CancellationToken ct) =>
            ToHttp(await service.UpdateAsync(id, request.Version ?? 0, request.ToInput(), await ActorOfAsync(http), ct)));

        manage.MapPost("/code-sets/{id:guid}/codes", async (Guid id, CodeRequest request, EbillingCodeSetService service, HttpContext http, CancellationToken ct) =>
            ToHttp(await service.AddCodeAsync(id, request.Version ?? 0, request.ToInput(), await ActorOfAsync(http), ct)));

        manage.MapPut("/code-sets/{id:guid}/codes/{codeId:guid}", async (Guid id, Guid codeId, CodeRequest request, EbillingCodeSetService service, HttpContext http, CancellationToken ct) =>
            ToHttp(await service.UpdateCodeAsync(id, codeId, request.Version ?? 0, request.ToInput(), await ActorOfAsync(http), ct)));
    }

    private static async Task<Actor> ActorOfAsync(HttpContext http) =>
        new(http.User.Identity?.Name ?? "unknown", http.User.FindAll(LegalDeskClaims.Roles).Select(c => c.Value).ToList(), (await http.AccessAsync()).Permissions);

    private static IResult ToHttp(Outcome<CodeSetDetail> outcome, bool created = false) => outcome switch
    {
        { NotFound: true } => Results.NotFound(),
        { Stale: true } => Results.Conflict(new { message = "This Code Set changed since you loaded it. Reload it and try again." }),
        { Value: { } set } => created ? Results.Created($"/api/ebilling/code-sets/{set.Id}", set) : Results.Ok(set),
        _ => Results.UnprocessableEntity(new { message = "Some fields need attention.", problems = outcome.Problems }),
    };
}

/// <summary>A Code Set as sent; <see cref="Key"/> only on create (it never changes).</summary>
internal sealed record CodeSetRequest(int? Version, string? Key, string? Name, string? Description, bool? Active)
{
    public CodeSetInput ToInput() => new(Key, Name, Description, Active);
}

/// <summary>A code as sent, with the set's version read; type, code and phase only when adding it.</summary>
internal sealed record CodeRequest(int? Version, Domain.EbillingCodeType? Type, string? Code, string? Name, string? Phase, bool? Active)
{
    public CodeInput ToInput() => new(Type, Code, Name, Phase, Active);
}
