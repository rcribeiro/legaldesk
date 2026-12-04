using System.Text.Json;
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

        var admin = api.MapGroup("").RequirePermission(Permissions.ConfigurationManage);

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

        // Tenant Settings (ADR-0044): each change publishes a new version with only the settings changed.
        admin.MapGet("/settings", async (ITenantSettings settings, ConfigurationValidator validator, CancellationToken ct) =>
            TypedResults.Ok(SettingsResponse.From(await settings.GetAsync(ct), validator, await settings.WarningsAsync(ct))));

        admin.MapGet("/settings/history", async (ConfigurationService service, CancellationToken ct) =>
            TypedResults.Ok((await service.SettingsHistoryAsync(ct)).Select(c => new SettingChangeResponse(c.VersionNumber, c.Key, c.OldValue, c.NewValue, c.ChangedBy, c.ChangedAt, c.Source))));

        admin.MapPut("/settings", async (ChangeSettingsRequest request, ITenantSettings settings, ConfigurationValidator validator, HttpContext http, CancellationToken ct) =>
        {
            if (request.BasedOn is not { } basedOn)
            {
                return Results.UnprocessableEntity(new InvalidConfigurationResponse("Send the version read, so a newer change isn't overwritten unseen.",
                    [new ConfigurationProblem("basedOn", "required", "The version read is required.")]));
            }

            var result = await settings.ChangeAsync(basedOn, request.Values ?? new Dictionary<string, JsonElement>(), UserOf(http), request.Comment, ct);
            return result switch
            {
                { ConflictMessage: { } conflict } => Results.Conflict(new ProblemMessage(conflict)),
                { Version: null } => Results.UnprocessableEntity(new InvalidConfigurationResponse("Some settings need attention.", result.Problems)),
                _ => Results.Ok(SettingsResponse.From(await settings.GetAsync(ct), validator, await settings.WarningsAsync(ct))),
            };
        });

        admin.MapGet("/versions", async (ConfigurationService service, CancellationToken ct) => TypedResults.Ok(await service.HistoryAsync(ct)));

        admin.MapGet("/versions/{number:int}", async Task<Results<Ok<ConfigurationDocument>, NotFound>> (int number, ConfigurationService service, CancellationToken ct) =>
            await service.GetVersionAsync(number, ct) is { } document ? TypedResults.Ok(document) : TypedResults.NotFound());

        admin.MapPost("/versions/{number:int}/rollback", async (int number, RollbackRequest? request, ConfigurationService service, HttpContext http, CancellationToken ct) =>
            await service.RollbackAsync(number, request?.Comment, request?.IncludeSettings ?? false, UserOf(http), ct) is { } result ? ToHttp(result) : Results.NotFound());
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

/// <summary><see cref="IncludeSettings"/>: also restore that version's Tenant Settings (default: keep the current ones, ADR-0044).</summary>
internal sealed record RollbackRequest(string? Comment, bool? IncludeSettings);

internal sealed record PublishedResponse(int Version);

internal sealed record ProblemMessage(string Message);

/// <summary>A change of Tenant Settings: <see cref="BasedOn"/> is the version read; a null value sets a setting back to its default.</summary>
internal sealed record ChangeSettingsRequest(int? BasedOn, Dictionary<string, JsonElement>? Values, string? Comment);

/// <summary><see cref="Warnings"/>: stored values that no longer pass their module's checks (e.g. a Client that is gone).</summary>
internal sealed record SettingsResponse(
    int Version, IReadOnlyDictionary<string, JsonElement> Values, IReadOnlyList<SettingDefinitionResponse> Definitions, IReadOnlyList<ConfigurationProblem> Warnings)
{
    public static SettingsResponse From(TenantSettingValues values, ConfigurationValidator validator, IReadOnlyList<ConfigurationProblem> warnings) => new(
        values.Version, values.All,
        validator.Settings.Values.OrderBy(d => d.Key, StringComparer.Ordinal)
            .Select(d => new SettingDefinitionResponse(d.Key, d.Type, TenantSettingValues.ToJson(d.Default), d.Min, d.Max, d.TemplateEligible)).ToList(),
        warnings);
}

/// <summary>One audited setting change: values as JSON text, null meaning the default; <see cref="Source"/>: why, when not a hand edit (ADR-0059).</summary>
internal sealed record SettingChangeResponse(int Version, string Key, string? Before, string? After, string ChangedBy, DateTimeOffset ChangedAt, string? Source);

internal sealed record SettingDefinitionResponse(string Key, TenantSettingType Type, JsonElement Default, long? Min, long? Max, bool TemplateEligible);

internal sealed record InvalidConfigurationResponse(string Message, IReadOnlyList<ConfigurationProblem> Problems);
