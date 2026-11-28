using LegalDesk.Modules.ReceivablesPayables.Infrastructure;
using LegalDesk.Platform.Tenancy.Contracts;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace LegalDesk.Modules.ReceivablesPayables;

/// <summary>Registers the ReceivablesPayables module with a host. Receivables, payables, cash and bank reconciliation.</summary>
public static class ReceivablesPayablesModule
{
    /// <summary>Module name, used for its migrations history table in each Tenant schema.</summary>
    public const string Name = "receivables_payables";

    public static IServiceCollection AddReceivablesPayablesModule(this IServiceCollection services)
    {
        services.AddTenantDbContext<ReceivablesPayablesDbContext, OracleReceivablesPayablesDbContext>(Name);
        return services;
    }

    public static IEndpointRouteBuilder MapReceivablesPayablesEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGroup("/api/receivables-payables").RequireAuthorization();
        return endpoints;
    }
}
