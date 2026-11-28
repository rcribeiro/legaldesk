using LegalDesk.Platform.Automation.Infrastructure;
using LegalDesk.Platform.Tenancy.Contracts;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace LegalDesk.Platform.Automation;

/// <summary>Registers the Automation module with a host. The single Automation engine: event, condition, actions (ADR-0020).</summary>
public static class AutomationModule
{
    /// <summary>Module name, used for its migrations history table in each Tenant schema.</summary>
    public const string Name = "automation";

    public static IServiceCollection AddAutomationModule(this IServiceCollection services)
    {
        services.AddTenantDbContext<AutomationDbContext, OracleAutomationDbContext>(Name);
        return services;
    }

    public static IEndpointRouteBuilder MapAutomationEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGroup("/api/automation").RequireAuthorization();
        return endpoints;
    }
}
