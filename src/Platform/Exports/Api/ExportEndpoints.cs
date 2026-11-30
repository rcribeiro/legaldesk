using LegalDesk.Platform.Exports.Application;
using LegalDesk.Platform.Identity.Contracts;
using LegalDesk.Platform.Storage.Contracts;
using LegalDesk.Platform.Tenancy.Contracts;
using LegalDesk.Platform.Tenancy.Contracts.Lists;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace LegalDesk.Platform.Exports.Api;

/// <summary>Exports API (ADR-0048, docs/specs/exports.md §4).</summary>
internal static class ExportEndpoints
{
    public static void Map(IEndpointRouteBuilder endpoints)
    {
        var api = endpoints.MapGroup("/api/exports").WithTags("Exports");
        var signedIn = api.MapGroup("").RequireAuthorization();

        // Starts an Export of a list with its query string: 201 Ready (inline) or 202 Queued (worker). The request records the
        // sign-in first: the worker re-checks the requester from that record (AsProfileAsync), and an API client may never have
        // opened the web app (which records it through /api/me/access), or opened it last without the tenant-admin role.
        signedIn.MapPost("/", async (StartRequest request, ExportService service, ISignIns signIns, HttpContext http, CancellationToken ct) =>
        {
            var access = await signIns.RecordAsync(http.User, ct);
            var outcome = await service.StartAsync(request, access, http.User.IsInRole(LegalDeskRoles.TenantAdmin), ct);
            return outcome.Status switch
            {
                201 => Results.Created($"/api/exports/{outcome.Export!.Id}", outcome.Export),
                202 => Results.Accepted($"/api/exports/{outcome.Export!.Id}", outcome.Export),
                403 => Results.Forbid(),
                _ => Results.Json(new { message = outcome.Problems.FirstOrDefault()?.Message ?? "The export was refused.", problems = outcome.Problems }, statusCode: outcome.Status),
            };
        });

        // The limits the export button needs to ask before a background Export (ADR-0048 §3).
        signedIn.MapGet("/limits", (ExportsOptions options) =>
            Results.Ok(new { inlineRowLimit = options.InlineRowLimit, safetyLimit = options.SafetyLimit, perUser = options.PerUser }));

        // My Exports; ?scope=all for every User's (exports.view-all). tab: running, ready, all; f as in the other lists. Newest first,
        // in keyset pages: pass the answer's `next` as `after` for the following page.
        signedIn.MapGet("/", async (string? scope, string? tab, string? after, int? pageSize, string[]? f, ExportService service, HttpContext http, CancellationToken ct) =>
        {
            var access = await http.AccessAsync();
            var all = scope == "all";
            if (all && !access.Has(Permissions.ExportsViewAll))
            {
                return Results.Forbid();
            }

            return ExportService.Fields.TryParse(null, f, out var criteria, out var problems)
                ? Results.Ok(await service.ListAsync(new ExportListQuery(all, tab, criteria, after, pageSize ?? 50), access, ct))
                : Results.BadRequest(new { message = "Some list filters or sort keys are not valid.", problems });
        });

        signedIn.MapGet("/{id:guid}", async (Guid id, ExportService service, HttpContext http, CancellationToken ct) =>
            await service.GetAsync(id, await http.AccessAsync(), ct) is { } export ? Results.Ok(export) : Results.NotFound());

        signedIn.MapPost("/{id:guid}/cancel", async (Guid id, ExportService service, HttpContext http, CancellationToken ct) =>
            Result(await service.CancelAsync(id, await http.AccessAsync(), ct)));

        signedIn.MapDelete("/{id:guid}/file", async (Guid id, ExportService service, HttpContext http, CancellationToken ct) =>
            Result(await service.DeleteFileAsync(id, await http.AccessAsync(), ct)));

        // A 5-minute link to the file, which the browser opens as a normal navigation (its download manager saves it to disk): a
        // navigation can't carry the Bearer token, so this call returns the link rather than redirecting to it.
        signedIn.MapPost("/{id:guid}/download", async (Guid id, ExportService service, HttpContext http, CancellationToken ct) =>
        {
            var outcome = await service.DownloadAsync(id, await http.AccessAsync(), ct);
            return outcome.Status switch
            {
                200 => Results.Ok(new { url = outcome.Url }),
                404 => Results.NotFound(),
                _ => Results.Json(new { message = outcome.Code, problems = new[] { new ListProblem("export", outcome.Code!, outcome.Code!) } }, statusCode: outcome.Status),
            };
        });

        // The file itself, for stores that can't sign links: behind the one-use token the call above issued (no Bearer header).
        api.MapGet("/{id:guid}/file", async (Guid id, string? token, IServiceProvider services, HttpContext http, CancellationToken ct) =>
        {
            var dot = token?.IndexOf('.') ?? -1;
            if (dot <= 0 || !TenantSchema.IsValidSlug(token![..dot]))
            {
                return Results.NotFound();
            }

            var scope = services.GetRequiredService<ITenantScopeFactory>().CreateTenantScope(token[..dot]);
            http.Response.RegisterForDisposeAsync(scope);
            if (await scope.ServiceProvider.GetRequiredService<ExportService>().RedeemAsync(id, token[(dot + 1)..], ct) is not { } file)
            {
                return Results.NotFound();
            }

            var content = await scope.ServiceProvider.GetRequiredService<IFileStore>().OpenAsync(file.Key, ct);
            http.Response.Headers.CacheControl = "no-store";
            return Results.Stream(content, ListCsv.ContentType, file.FileName, enableRangeProcessing: false);
        }).AllowAnonymous();
    }

    private static IResult Result(ActionOutcome outcome) => outcome.Status switch
    {
        204 => Results.NoContent(),
        404 => Results.NotFound(),
        _ => Results.Conflict(new { message = outcome.Code, problems = new[] { new ListProblem("export", outcome.Code!, outcome.Code!) } }),
    };
}
