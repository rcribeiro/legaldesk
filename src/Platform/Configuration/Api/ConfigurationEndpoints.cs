using LegalDesk.Platform.Configuration.Application;
using LegalDesk.Platform.Configuration.Contracts;
using LegalDesk.Platform.Identity.Contracts;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;

namespace LegalDesk.Platform.Configuration.Api;

/// <summary>
/// Configuration API (ADR-0019). Anyone signed in reads the published configuration (screens need it);
/// only a Tenant Admin edits, publishes and rolls back.
/// </summary>
internal static class ConfigurationEndpoints
{
    public static void Map(IEndpointRouteBuilder endpoints)
    {
        var api = endpoints.MapGroup("/api/configuration").RequireAuthorization().WithTags("Configuration");

        api.MapGet("/", async (IConfigurationReader reader, CancellationToken ct) => TypedResults.Ok(await reader.GetPublishedAsync(ct)));

        var admin = api.MapGroup("").RequireAuthorization(p => p.RequireRole(LegalDeskRoles.TenantAdmin));

        admin.MapGet("/draft", async (ConfigurationService service, HttpContext http, CancellationToken ct) =>
            TypedResults.Ok(await service.GetDraftAsync(UserOf(http), ct)));

        admin.MapPut("/draft", async Task<Results<Ok<DraftView>, Conflict<ProblemMessage>>> (SaveDraftRequest request, ConfigurationService service, HttpContext http, CancellationToken ct) =>
            await service.SaveDraftAsync(request.Revision, request.Document, UserOf(http), ct) is { } draft
                ? TypedResults.Ok(draft)
                : TypedResults.Conflict(new ProblemMessage("The draft changed since you loaded it. Reload it and try again.")));

        admin.MapDelete("/draft", async (ConfigurationService service, CancellationToken ct) =>
        {
            await service.DiscardDraftAsync(ct);
            return TypedResults.NoContent();
        });

        admin.MapPost("/draft/publish", async (PublishRequest request, ConfigurationService service, HttpContext http, CancellationToken ct) =>
            ToHttp(await service.PublishAsync(request.Revision, request.Comment, UserOf(http), ct)));

        admin.MapGet("/versions", async (ConfigurationService service, CancellationToken ct) => TypedResults.Ok(await service.HistoryAsync(ct)));

        admin.MapGet("/versions/{number:int}", async Task<Results<Ok<ConfigurationDocument>, NotFound>> (int number, ConfigurationService service, CancellationToken ct) =>
            await service.GetVersionAsync(number, ct) is { } document ? TypedResults.Ok(document) : TypedResults.NotFound());

        admin.MapPost("/versions/{number:int}/rollback", async (int number, RollbackRequest? request, ConfigurationService service, HttpContext http, CancellationToken ct) =>
            await service.RollbackAsync(number, request?.Comment, UserOf(http), ct) is { } result ? ToHttp(result) : Results.NotFound());
    }

    private static IResult ToHttp(PublishResult result) => result switch
    {
        { Version: { } version } => TypedResults.Ok(new PublishedResponse(version)),
        { ConflictMessage: { } message } => TypedResults.Conflict(new ProblemMessage(message)),
        _ => TypedResults.UnprocessableEntity(new InvalidConfigurationResponse("The configuration has problems; fix them before publishing.", result.Problems)),
    };

    private static string UserOf(HttpContext http) => http.User.Identity?.Name ?? "unknown";
}

internal sealed record SaveDraftRequest(int Revision, ConfigurationDocument Document);

internal sealed record PublishRequest(int Revision, string? Comment);

internal sealed record RollbackRequest(string? Comment);

internal sealed record PublishedResponse(int Version);

internal sealed record ProblemMessage(string Message);

internal sealed record InvalidConfigurationResponse(string Message, IReadOnlyList<ConfigurationProblem> Problems);
