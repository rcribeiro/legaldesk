using LegalDesk.Modules.Billing.Application;
using LegalDesk.Modules.Billing.Domain;
using LegalDesk.Platform.Identity.Contracts;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace LegalDesk.Modules.Billing.Api;

/// <summary>
/// A Client's default Payment Terms (docs/specs/invoices.md §3.5): read with the arrangements' read permissions, changed with
/// <c>billing-arrangements.edit</c>, as the Client's instalment lead days. The arrangement's and the Payor's terms travel with the
/// arrangement (<c>paymentTerms</c>, <c>payors[].overrides.paymentTerms</c>).
/// </summary>
internal static class PaymentTermsEndpoints
{
    public static void Map(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/api/clients/{clientId:guid}/payment-terms", async (Guid clientId, ClientPaymentTermsService service, CancellationToken ct) =>
                await service.GetAsync(clientId, ct) is { } view ? Results.Ok(view) : Results.NotFound())
            .RequirePermission(BillingArrangementEndpoints.ReadPermissions).WithTags("Billing arrangements");
        endpoints.MapPut("/api/clients/{clientId:guid}/payment-terms", async (Guid clientId, ClientPaymentTermsRequest request, ClientPaymentTermsService service, HttpContext http, CancellationToken ct) =>
                (await service.SaveAsync(clientId, request.Version ?? 0, request.Terms, request.DaysNational, request.DaysForeign, FeeTypeEndpoints.ActorOf(http), ct)) switch
                {
                    { NotFound: true } => Results.NotFound(),
                    { Stale: true } => Results.Conflict(new { message = "These payment terms changed since you loaded them. Reload and try again." }),
                    { Value: { } view } => Results.Ok(view),
                    var outcome => Results.UnprocessableEntity(new { message = "Some fields need attention.", problems = outcome.Problems }),
                })
            .RequirePermission(Permissions.BillingArrangementsEdit).WithTags("Billing arrangements");
        endpoints.MapGet("/api/payment-terms/rules", async (Guid? arrangementId, ClientPaymentTermsService service, CancellationToken ct) =>
                Results.Ok(await service.RulesAsync(arrangementId, ct)))
            .RequirePermission(BillingArrangementEndpoints.ReadPermissions).WithTags("Billing arrangements");
    }
}

/// <summary>
/// A Client's default Payment Terms and own due days as sent; null <see cref="Terms"/> removes the terms, a null day the Client's own
/// days (the firm's default days apply).
/// </summary>
internal sealed record ClientPaymentTermsRequest(int? Version, PaymentTerms? Terms, int? DaysNational = null, int? DaysForeign = null);
