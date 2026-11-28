using LegalDesk.Modules.Billing.Infrastructure;
using LegalDesk.Platform.Tenancy.Contracts;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace LegalDesk.Modules.Billing;

/// <summary>Registers the Billing module with a host. Pre-invoices, Invoices and Service Tax Invoices.</summary>
public static class BillingModule
{
    /// <summary>Module name, used for its migrations history table in each Tenant schema.</summary>
    public const string Name = "billing";

    public static IServiceCollection AddBillingModule(this IServiceCollection services)
    {
        services.AddTenantDbContext<BillingDbContext, OracleBillingDbContext>(Name);
        return services;
    }

    public static IEndpointRouteBuilder MapBillingEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGroup("/api/billing").RequireAuthorization();
        return endpoints;
    }
}
