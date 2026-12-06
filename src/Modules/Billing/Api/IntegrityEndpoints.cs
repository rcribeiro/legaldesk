using LegalDesk.Modules.Billing.Application.Integrity;
using LegalDesk.Platform.Identity.Contracts;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace LegalDesk.Modules.Billing.Api;

/// <summary>
/// Administração › Integridade do faturamento (docs/specs/billing-integrity-check.md §3): the nightly check's findings, read-only, for
/// Tenant Admins (<c>configuration.manage</c>).
/// </summary>
internal static class IntegrityEndpoints
{
    public static void Map(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/api/billing/integrity-findings", async (string? tab, string? after, int? pageSize, IntegrityFindings findings, CancellationToken ct) =>
                await findings.ListAsync(tab, after, pageSize, ct) is { } page
                    ? Results.Ok(page)
                    : Results.BadRequest(new { message = "Unknown tab or cursor.", code = "invalid-query" }))
            .RequirePermission(Permissions.ConfigurationManage).WithTags("Billing");
    }
}
