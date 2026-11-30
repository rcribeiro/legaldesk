using LegalDesk.Modules.Billing.Application;
using LegalDesk.Modules.Billing.Domain;
using LegalDesk.Platform.Identity.Contracts;
using LegalDesk.Platform.Tenancy.Contracts.Lists;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace LegalDesk.Modules.Billing.Api;

/// <summary>
/// Fee Types API (docs/specs/billing-arrangements.md §4, §7). Any signed-in User reads them (pickers need them); changing them
/// needs <c>billing-arrangements.fee-types</c> (ADR-0036 §10).
/// </summary>
internal static class FeeTypeEndpoints
{
    public static void Map(IEndpointRouteBuilder endpoints)
    {
        var types = endpoints.MapGroup("/api/fee-types").RequireAuthorization().WithTags("Billing arrangements");
        var typesAdmin = endpoints.MapGroup("/api/fee-types").RequirePermission(Permissions.BillingArrangementsFeeTypes).WithTags("Billing arrangements");

        // sort and f as in /api/clients (docs/ux/list-parity.md).
        types.MapGet("/", async (bool? active, string? sort, string[]? f, FeeTypeService service, CancellationToken ct) =>
            FeeTypeService.Fields.TryParse(sort, f, out var criteria, out var problems)
                ? Results.Ok((await service.ListAsync(active, criteria, ct)).Select(FeeTypeResponse.From))
                : ListResults.Problems(problems));

        types.MapGet("/export", async (bool? active, string? sort, string[]? f, FeeTypeService service, BillingClock clock, CancellationToken ct) =>
            FeeTypeService.Fields.TryParse(sort, f, out var criteria, out var problems)
                ? ListResults.Export(await service.ExportAsync(active, criteria, ct), ListCsv.FileName("tipos-de-honorario", clock.Today), ct)
                : ListResults.Problems(problems));

        types.MapGet("/{id:guid}", async (Guid id, FeeTypeService service, CancellationToken ct) =>
            await service.GetAsync(id, ct) is { } type ? Results.Ok(FeeTypeResponse.From(type)) : Results.NotFound());

        typesAdmin.MapPost("/", async (FeeTypeRequest request, FeeTypeService service, HttpContext http, CancellationToken ct) =>
            ToHttp(await service.CreateAsync(request.ToData(), ActorOf(http), ct), created: true));

        typesAdmin.MapPut("/{id:guid}", async (Guid id, FeeTypeRequest request, FeeTypeService service, HttpContext http, CancellationToken ct) =>
            ToHttp(await service.UpdateAsync(id, request.Version ?? 0, request.ToData(), ActorOf(http), ct)));
    }

    internal static Actor ActorOf(HttpContext http) => new(http.User.Identity?.Name ?? "unknown");

    private static IResult ToHttp(Outcome<FeeType> outcome, bool created = false) => outcome switch
    {
        { NotFound: true } => Results.NotFound(),
        { Stale: true } => Results.Conflict(new { message = "This Fee Type changed since you loaded it. Reload it and try again." }),
        { Value: { } type } => created ? Results.Created($"/api/fee-types/{type.Id}", FeeTypeResponse.From(type)) : Results.Ok(FeeTypeResponse.From(type)),
        _ => Results.UnprocessableEntity(new { message = "Some fields need attention.", problems = outcome.Problems }),
    };
}

/// <summary>
/// A Fee Type as sent. <see cref="Method"/> is one of the platform's billing methods, e.g. <c>Hourly</c>, <c>Mixed</c>; any other
/// text is answered with 422 <c>invalid-method</c>, like every other field problem.
/// </summary>
internal sealed record FeeTypeRequest(int? Version, string? Code, string? Name, string? NameEn, string? NameEs, string? Method, bool? Active)
{
    public FeeTypeData ToData() => new(Code ?? "", Name ?? "", NameEn, NameEs,
        Enum.TryParse<BillingMethod>(Method, ignoreCase: false, out var method) && Enum.IsDefined(method) && !int.TryParse(Method, out _) ? method : (BillingMethod)(-1),
        Active ?? true);
}

internal sealed record FeeTypeResponse(
    Guid Id, int Version, string Code, string Name, string? NameEn, string? NameEs, BillingMethod Method, bool Active, string? LegacyId)
{
    public static FeeTypeResponse From(FeeType t) => new(t.Id, t.Version, t.Code, t.Name, t.NameEn, t.NameEs, t.Method, t.Active, t.LegacyId);
}
