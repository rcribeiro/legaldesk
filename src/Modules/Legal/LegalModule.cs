using LegalDesk.Platform.Tenancy.Contracts;
using LegalDesk.Modules.Legal.Infrastructure;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace LegalDesk.Modules.Legal;

/// <summary>Registers the Legal module with a host. Matters, Dossiers, Lawsuits, Instances, Deadlines, Publications.</summary>
public static class LegalModule
{
    /// <summary>Module name, used for its migrations history table in each Tenant schema.</summary>
    public const string Name = "legal";

    public static IServiceCollection AddLegalModule(this IServiceCollection services)
    {
        services.AddTenantDbContext<LegalDbContext>(Name);
        return services;
    }

    public static IEndpointRouteBuilder MapLegalEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGroup("/api/legal").RequireAuthorization();
        return endpoints;
    }
}
