using LegalDesk.Modules.Billing.Application;
using LegalDesk.Modules.Billing.Domain;
using LegalDesk.Platform.Identity.Contracts;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace LegalDesk.Modules.Billing.Api;

/// <summary>
/// A Client's E-billing Profile (ADR-0037 §2; docs/specs/ebilling.md). Any signed-in User reads it; changing it needs
/// <c>ebilling.manage</c> (ADR-0036 §10).
/// </summary>
internal static class EbillingProfileEndpoints
{
    public static void Map(IEndpointRouteBuilder endpoints)
    {
        // A Client's billing requirements: billing data (docs/specs/access-by-permission.md §3.3); those who manage them read them too.
        var read = endpoints.MapGroup("/api/clients/{clientId:guid}/ebilling-profile")
            .RequirePermission([.. BillingArrangementEndpoints.ReadPermissions, Permissions.EbillingManage]).WithTags("E-billing");
        var manage = endpoints.MapGroup("/api/clients/{clientId:guid}/ebilling-profile").RequirePermission(Permissions.EbillingManage).WithTags("E-billing");

        read.MapGet("/", async (Guid clientId, EbillingProfileService service, CancellationToken ct) =>
            await service.GetAsync(clientId, ct) is { } profile ? Results.Ok(profile) : Results.NotFound());

        manage.MapPut("/", async (Guid clientId, EbillingProfileRequest request, EbillingProfileService service, HttpContext http, CancellationToken ct) =>
            await service.SaveAsync(clientId, request.Version ?? 0, request.ToInput(), FeeTypeEndpoints.ActorOf(http), ct) switch
            {
                { NotFound: true } => Results.NotFound(),
                { Stale: true } => Results.Conflict(new { message = "This Client's e-billing changed since you loaded it. Reload it and try again." }),
                { Value: { } profile } => Results.Ok(profile),
                var outcome => Results.UnprocessableEntity(new { message = "Some fields need attention.", problems = outcome.Problems }),
            });
    }
}

/// <summary>A Client's E-billing Profile as sent, with the version read (0 when it has none yet).</summary>
internal sealed record EbillingProfileRequest(int? Version, bool? Enabled, Guid? CodeSetId, bool? RequiresTask, bool? RequiresActivity, bool? RequiresExpense, LedesFormat? Format)
{
    public EbillingProfileInput ToInput() => new(Enabled, CodeSetId, RequiresTask, RequiresActivity, RequiresExpense, Format);
}
