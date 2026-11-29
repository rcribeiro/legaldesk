using LegalDesk.Platform.Localities.Contracts;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace LegalDesk.Platform.Localities.Api;

/// <summary>Localities API (ADR-0032): reference data for address pickers. Any signed-in User of the Tenant.</summary>
internal static class LocalityEndpoints
{
    public static void Map(IEndpointRouteBuilder endpoints)
    {
        var api = endpoints.MapGroup("/api/localities").RequireAuthorization().WithTags("Localities");

        api.MapGet("/states", async (ILocalities localities, CancellationToken ct) => TypedResults.Ok(await localities.StatesAsync(ct)));

        api.MapGet("/countries", async (ILocalities localities, CancellationToken ct) => TypedResults.Ok(await localities.CountriesAsync(ct)));

        // ?uf=SP&search=campinas&limit=20: active Municipalities, accent- and case-insensitive.
        api.MapGet("/municipalities", async (string? uf, string? search, int? limit, ILocalities localities, CancellationToken ct) =>
            TypedResults.Ok(await localities.SearchMunicipalitiesAsync(uf, search, limit ?? 20, ct)));

        api.MapGet("/municipalities/{ibgeCode}", async (string ibgeCode, ILocalities localities, CancellationToken ct) =>
            (await localities.MunicipalitiesAsync([ibgeCode], ct)).TryGetValue(ibgeCode, out var municipality)
                ? Results.Ok(municipality)
                : Results.NotFound());
    }
}
