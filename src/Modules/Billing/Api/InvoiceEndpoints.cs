using LegalDesk.Modules.Billing.Application;
using LegalDesk.Modules.Billing.Application.Invoices;
using LegalDesk.Platform.Identity.Contracts;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace LegalDesk.Modules.Billing.Api;

/// <summary>
/// The Faturas list and the Invoice page (docs/specs/invoices.md §3.4.5, §3.14): the list's tabs, totals, filters and keyset pages,
/// an Invoice's header, Matters and history. Who sees which Invoice is the service's (§3.13, as a Draft Invoice's); amounts need
/// <c>billing.view-amounts</c>.
/// </summary>
internal static class InvoiceEndpoints
{
    public static void Map(IEndpointRouteBuilder endpoints)
    {
        var invoices = endpoints.MapGroup("/api/invoices").WithTags("Invoices");
        invoices.MapGet("/", async (string? tab, string? sort, string[]? f, string? after, int? pageSize, InvoiceService service, HttpContext http, CancellationToken ct) =>
        {
            if (!InvoiceService.Fields.TryParse(sort, f, out var criteria, out var problems))
            {
                return ListResults.Problems(problems);
            }

            var actor = await ActorAsync(http);
            if (InvoiceService.NotPermitted(criteria, actor) is { Count: > 0 } refused)
            {
                return ListResults.Problems(refused);
            }

            if (criteria.CursorProblems(after) is { Count: > 0 } cursor)
            {
                return ListResults.Problems(cursor);
            }

            return Results.Ok(await service.ListAsync(new InvoiceQuery(Tab(tab), after, pageSize ?? 25), criteria, actor, ct));
        }).RequireAuthorization();
        invoices.MapGet("/{id:guid}", async (Guid id, InvoiceService service, HttpContext http, CancellationToken ct) =>
            await service.GetAsync(id, await ActorAsync(http), ct) is { } view ? Results.Ok(view) : Results.NotFound())
            .RequireAuthorization();
        invoices.MapGet("/{id:guid}/matters", async (Guid id, string? after, InvoiceService service, HttpContext http, CancellationToken ct) =>
            await service.MattersAsync(id, after, await ActorAsync(http), ct) is { } page ? Results.Ok(page) : Results.NotFound())
            .RequireAuthorization();
        invoices.MapGet("/{id:guid}/history", async (Guid id, Guid? before, InvoiceService service, HttpContext http, CancellationToken ct) =>
            await service.EventsAsync(id, before, await ActorAsync(http), ct) is { } page ? Results.Ok(page) : Results.NotFound())
            .RequireAuthorization();
    }

    /// <summary><c>issued</c>, <c>canceled</c>, or every Invoice (<i>Todas</i>) for anything else.</summary>
    internal static string? Tab(string? tab) => tab is InvoiceService.IssuedTab or InvoiceService.CanceledTab ? tab : null;

    private static async Task<Actor> ActorAsync(HttpContext http) => new(http.User.Identity?.Name ?? "unknown", (await http.AccessAsync()).Permissions);
}
