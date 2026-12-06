using LegalDesk.Modules.Billing.Application;
using LegalDesk.Modules.Billing.Application.Invoices;
using LegalDesk.Modules.Billing.Application.Prebills;
using LegalDesk.Modules.Billing.Domain;
using LegalDesk.Platform.Identity.Contracts;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace LegalDesk.Modules.Billing.Api;

/// <summary>
/// <i>Reemitir</i> an Invoice and the two cancels of a Pre-bill's Invoices (docs/specs/invoices.md §3.7, §3.7.5). A refusal is a 409 with
/// its code (and the values the screen words it with, <c>params</c>); a lock held past 5 s is a 409 <c>busy</c>; nothing is kept.
/// </summary>
internal static class InvoiceCancelEndpoints
{
    public static void Map(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapPost("/api/invoices/{id:guid}/reissue", async (Guid id, ReissueRequest request, InvoiceCancelService service, HttpContext http, CancellationToken ct) =>
            await Busy(async () => Http(await service.ReissueAsync(id, request.Version ?? 0, request.Reason, request.Texts, request.DueDate, await ActorAsync(http), ct,
                request.SeenTaxId is null && request.SeenDueDate is null ? null : new ReissueSeen(request.SeenTaxId, request.SeenDueDate)))))
            .WithTags("Invoices").RequirePermission(Permissions.InvoicesReissue);
        // Visibility first (404), then invoices.reissue (403), as GET /api/invoices/{id} (§3.13, §3.14).
        endpoints.MapGet("/api/invoices/{id:guid}/reissue-preview", async (Guid id, InvoiceCancelService service, HttpContext http, CancellationToken ct) =>
            await service.PreviewAsync(id, await ActorAsync(http), ct) switch
            {
                { NotFound: true } => Results.NotFound(),
                { Forbidden: true } => Results.Forbid(),
                { Value: { } preview } => Results.Ok(preview),
                _ => Results.NotFound(),
            })
            .WithTags("Invoices").RequireAuthorization();
        var prebills = endpoints.MapGroup("/api/prebills").WithTags("Invoices");
        prebills.MapPost("/{id:guid}/invoices/cancel-and-correct", async (Guid id, CancelInvoicesRequest request, InvoiceCancelService service, HttpContext http, CancellationToken ct) =>
            await Busy(async () => Http(await service.CancelAsync(id, InvoiceCancelWay.Corrected, request.Version ?? 0, request.InvoiceIds, request.Reason, request.Instruction, await ActorAsync(http), ct))))
            .RequirePermission(Permissions.InvoicesCancel);
        prebills.MapPost("/{id:guid}/invoices/cancel-and-release", async (Guid id, CancelInvoicesRequest request, InvoiceCancelService service, HttpContext http, CancellationToken ct) =>
            await Busy(async () => Http(await service.CancelAsync(id, InvoiceCancelWay.Released, request.Version ?? 0, request.InvoiceIds, request.Reason, null, await ActorAsync(http), ct))))
            .RequirePermission(Permissions.InvoicesCancel);
    }

    private static async Task<Actor> ActorAsync(HttpContext http)
    {
        var access = await http.AccessAsync();
        return new(http.User.Identity?.Name ?? "unknown", access.Permissions, access.ActiveProfile?.Id);
    }

    private static async Task<IResult> Busy(Func<Task<IResult>> act)
    {
        try
        {
            return await act();
        }
        catch (PrebillBusyException)
        {
            return Results.Conflict(new { message = "Someone else is saving this prebill; try again.", code = PrebillBusyException.Code });
        }
    }

    private static IResult Http<T>(Outcome<T> outcome) => outcome switch
    {
        { NotFound: true } => Results.NotFound(),
        { Stale: true, Problems: [var p] } => Results.Conflict(new { message = p.Message, code = p.Code, @params = p.Params }),
        { Stale: true } => Results.Conflict(new { message = "This changed since you loaded it. Reload it and try again.", code = "stale" }),
        { Value: { } value } => Results.Ok(value),
        _ => Results.UnprocessableEntity(new { message = "Some fields need attention.", problems = outcome.Problems }),
    };
}

/// <param name="Texts">The invoice texts the new Invoice prints instead of the Pre-bill's; null keeps the Pre-bill's.</param>
/// <param name="DueDate">The new due date; null recomputes it from the Payment Terms on the new issue date (§3.7.5 (iv)).</param>
/// <param name="SeenTaxId">The Payor's tax ID the dialog showed (the preview's <c>taxIdAfter</c>); another one now is refused <c>stale</c>.</param>
/// <param name="SeenDueDate">The computed due date the dialog showed; another one now (no due date typed) is refused <c>stale</c>.</param>
internal sealed record ReissueRequest(int? Version, string? Reason, string? Texts, DateOnly? DueDate, string? SeenTaxId = null, DateOnly? SeenDueDate = null);

/// <param name="Version">The Pre-bill's version.</param>
/// <param name="InvoiceIds">The issued Invoices the User saw: any other set is refused <c>stale</c> (§3.7.5).</param>
/// <param name="Instruction">What to correct (<i>Cancelar e corrigir</i> only; required there).</param>
internal sealed record CancelInvoicesRequest(int? Version, IReadOnlyList<Guid>? InvoiceIds, string? Reason, string? Instruction);
