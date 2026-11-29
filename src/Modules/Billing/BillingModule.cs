using LegalDesk.Modules.Billing.Api;
using LegalDesk.Modules.Billing.Application;
using LegalDesk.Modules.Billing.Infrastructure;
using LegalDesk.Platform.Tenancy.Contracts;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace LegalDesk.Modules.Billing;

/// <summary>
/// Registers the Billing module with a host: Fee Types and Billing Arrangements (ADR-0045); later Pre-bills, Invoices and Service
/// Tax Invoices. Registered after Legal and Time &amp; Expense, whose tables it references (ADR-0031).
/// </summary>
public static class BillingModule
{
    /// <summary>Module name, used for its migrations history table in each Tenant schema.</summary>
    public const string Name = "billing";

    public static IServiceCollection AddBillingModule(this IServiceCollection services)
    {
        services.AddTenantDbContext<BillingDbContext, OracleBillingDbContext>(Name);
        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton<BillingClock>();
        services.AddScoped<FeeTypeService>();
        return services;
    }

    public static IEndpointRouteBuilder MapBillingEndpoints(this IEndpointRouteBuilder endpoints)
    {
        FeeTypeEndpoints.Map(endpoints);
        return endpoints;
    }
}
