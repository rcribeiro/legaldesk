using System.Text.Json;
using LegalDesk.Platform.Dashboard.Application;
using LegalDesk.Platform.Dashboard.Contracts;
using LegalDesk.Platform.Dashboard.Domain;
using LegalDesk.Platform.Identity.Contracts;
using LegalDesk.Platform.Tenancy.Contracts;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Json;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Options;

namespace LegalDesk.Platform.Dashboard.Api;

/// <summary>
/// Home Dashboard API (docs/specs/home-dashboard.md §3). Every endpoint acts for the session's User and Active Profile: none
/// takes a User, Profile, Professional or scope, and query-string parameters are never read (closes LegalDesk 12's gaps,
/// spec §8 "Coverage of LegalDesk 12's permission gaps").
/// </summary>
internal static class DashboardEndpoints
{
    public static void Map(IEndpointRouteBuilder endpoints)
    {
        var api = endpoints.MapGroup("/api/dashboard").RequireAuthorization().WithTags("Home Dashboard");

        api.MapGet("/", async (HomeDashboardService service, HttpContext http, CancellationToken ct) =>
            Results.Ok(await service.GetAsync(await http.AccessAsync(), ct)));

        api.MapPut("/", async (LayoutRequest request, HomeDashboardService service, HttpContext http, CancellationToken ct) =>
        {
            var outcome = await service.SaveAsync(await http.AccessAsync(), request.Version ?? 0, request.Widgets?.Select(w => w.ToLayout()).ToList(), ct);
            return outcome switch
            {
                { IsStale: true } => Results.Conflict(new { message = "Your Home Dashboard changed in another tab or device. It was reloaded." }),
                { Value: { } view } => Results.Ok(view),
                _ => Results.UnprocessableEntity(new { message = "Some widgets can't be saved.", problems = outcome.Problems }),
            };
        });

        api.MapDelete("/", async (HomeDashboardService service, HttpContext http, CancellationToken ct) =>
            Results.Ok(await service.ResetAsync(await http.AccessAsync(), ct)));

        api.MapGet("/catalogue", async (WidgetCatalogue catalogue, HttpContext http, CancellationToken ct) =>
            Results.Ok((await catalogue.OfferedAsync(await http.AccessAsync(), ct)).Select(CatalogueItem.From)));

        // One request per batch; one NDJSON line per Widget as soon as it is ready (spec §7.1-§7.2).
        api.MapPost("/data", async (BatchRequest request, WidgetBatch batch, ITenantContext tenant, IOptions<JsonOptions> json, HttpContext http, CancellationToken ct) =>
        {
            var widgets = request.Widgets ?? [];
            if (widgets.Count is 0 or > WidgetBatch.MaxKeys || widgets.Any(w => string.IsNullOrWhiteSpace(w?.Key)))
            {
                return Results.ValidationProblem(new Dictionary<string, string[]> { ["widgets"] = [$"Send 1 to {WidgetBatch.MaxKeys} widget keys."] });
            }

            if (widgets.Select(w => w.Key).Distinct(StringComparer.Ordinal).Count() != widgets.Count)
            {
                return Results.ValidationProblem(new Dictionary<string, string[]> { ["widgets"] = ["Each widget key once per batch."] });
            }

            var access = await http.AccessAsync();
            http.Response.ContentType = "application/x-ndjson; charset=utf-8";
            http.Response.Headers.CacheControl = "no-store, no-transform";
            http.Response.Headers["X-Accel-Buffering"] = "no"; // proxies must pass each line on as it comes
            await http.Response.StartAsync(ct);
            await foreach (var line in batch.RunAsync(tenant.Slug!, access, widgets.Select(w => new BatchWidget(w.Key!, w.Settings)).ToList(), request.Refresh ?? false, ct))
            {
                await JsonSerializer.SerializeAsync(http.Response.Body, line, json.Value.SerializerOptions, ct);
                await http.Response.Body.WriteAsync("\n"u8.ToArray(), ct);
                await http.Response.Body.FlushAsync(ct);
            }

            return Results.Empty;
        });
    }
}

internal sealed record LayoutRequest(int? Version, IReadOnlyList<LayoutWidgetRequest>? Widgets);

internal sealed record LayoutWidgetRequest(string? Key, WidgetSize? Size, Dictionary<string, string>? Settings)
{
    public LayoutWidget ToLayout() => new(Key!, Size ?? (WidgetSize)(-1), Settings);
}

internal sealed record BatchRequest(IReadOnlyList<BatchWidgetRequest>? Widgets, bool? Refresh);

internal sealed record BatchWidgetRequest(string? Key, Dictionary<string, string>? Settings);

/// <summary>A Widget of the Widget Catalogue. Built-in Widgets have their title and description in the browser's messages.</summary>
internal sealed record CatalogueItem(
    string Key, WidgetArea Area, WidgetVisual Visual, IReadOnlyList<WidgetSize> Sizes, WidgetSize DefaultSize, IReadOnlyList<WidgetSetting> Settings)
{
    public static CatalogueItem From(IWidgetDefinition w) => new(w.Key, w.Area, w.Visual, w.Sizes, w.DefaultSize, w.Settings);
}
