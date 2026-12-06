using LegalDesk.Modules.Billing.Application;
using LegalDesk.Modules.Billing.Application.Documents;
using LegalDesk.Modules.Billing.Domain;
using LegalDesk.Platform.Identity.Contracts;
using LegalDesk.Platform.Storage.Contracts;
using LegalDesk.Platform.Tenancy.Contracts;
using LegalDesk.Platform.Tenancy.Contracts.Lists;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace LegalDesk.Modules.Billing.Api;

/// <summary>
/// A Draft Invoice's or Invoice's document files (docs/specs/invoices.md §3.8.4, §3.14): the list, the download link (a POST, ADR-0048 §4
/// as amended, since a browser navigation can't carry the Bearer token), the one-use token's file for stores that can't sign links, and
/// <i>Gerar documento de novo</i>.
/// </summary>
internal static class InvoiceDocumentEndpoints
{
    public static void Map(IEndpointRouteBuilder endpoints)
    {
        MapOwner(endpoints.MapGroup("/api/invoices").WithTags("Invoices"), SeriesDocument.Invoice);
        MapOwner(endpoints.MapGroup("/api/draft-invoices").WithTags("Draft invoices"), SeriesDocument.Draft);

        // The file itself, behind the one-use token the download call issued (no Bearer header: it is a navigation).
        endpoints.MapGet("/api/invoice-documents/{id:guid}/file", async (Guid id, string? token, IServiceProvider services, HttpContext http, CancellationToken ct) =>
        {
            var dot = token?.IndexOf('.') ?? -1;
            if (dot <= 0 || !TenantSchema.IsValidSlug(token![..dot]))
            {
                return Results.NotFound();
            }

            var scope = services.GetRequiredService<ITenantScopeFactory>().CreateTenantScope(token[..dot]);
            http.Response.RegisterForDisposeAsync(scope);
            if (await scope.ServiceProvider.GetRequiredService<InvoiceDocumentService>().RedeemAsync(id, token[(dot + 1)..], ct) is not { } file)
            {
                return Results.NotFound();
            }

            var content = await scope.ServiceProvider.GetRequiredService<IFileStore>().OpenAsync(file.Key, ct);
            http.Response.Headers.CacheControl = "no-store";
            http.Response.Headers.XContentTypeOptions = "nosniff";
            return Results.Stream(content, "application/pdf", file.FileName, enableRangeProcessing: false);
        }).AllowAnonymous().WithTags("Invoices");
    }

    private static void MapOwner(RouteGroupBuilder group, SeriesDocument kind)
    {
        group.MapGet("/{id:guid}/documents", async (Guid id, InvoiceDocumentService service, HttpContext http, CancellationToken ct) =>
            await service.ListAsync(kind, id, await ActorAsync(http), ct) is { } list ? Results.Ok(list) : Results.NotFound())
            .RequireAuthorization();

        group.MapPost("/{id:guid}/documents/{documentId:guid}/download", async (Guid id, Guid documentId, InvoiceDocumentService service, HttpContext http, CancellationToken ct) =>
        {
            var outcome = await service.DownloadAsync(kind, id, documentId, await ActorAsync(http), ct);
            return outcome.Status switch
            {
                200 => Results.Ok(new { url = outcome.Url }),
                404 => Results.NotFound(),
                _ => Problem(outcome.Status, outcome.Code!),
            };
        }).RequireAuthorization();

        group.MapPost("/{id:guid}/regenerate-document", async (Guid id, InvoiceDocumentService service, HttpContext http, CancellationToken ct) =>
        {
            var (status, code, version) = await service.RegenerateAsync(kind, id, await ActorAsync(http), ct);
            return status switch
            {
                202 => Results.Accepted(value: new { version }),
                404 => Results.NotFound(),
                _ => Problem(status, code!),
            };
        }).RequireAuthorization();
    }

    private static IResult Problem(int status, string code) =>
        Results.Json(new { message = code, code, problems = new[] { new ListProblem("document", code, code) } }, statusCode: status);

    private static async Task<Actor> ActorAsync(HttpContext http) => new(http.User.Identity?.Name ?? "unknown", (await http.AccessAsync()).Permissions);
}
