using LegalDesk.Platform.Configuration.Contracts.Expressions;
using LegalDesk.Platform.Configuration.Infrastructure;
using LegalDesk.Platform.Configuration.Infrastructure.Expressions;
using LegalDesk.Platform.Tenancy.Contracts;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace LegalDesk.Platform.Configuration;

/// <summary>Registers the Configuration module with a host. Runtime configuration engine: Dossier Types, Custom Fields, Custom Records, Layouts (ADR-0019).</summary>
public static class ConfigurationModule
{
    /// <summary>Module name, used for its migrations history table in each Tenant schema.</summary>
    public const string Name = "configuration";

    public static IServiceCollection AddConfigurationModule(this IServiceCollection services)
    {
        services.AddTenantDbContext<ConfigurationDbContext>(Name);
        services.AddSingleton<IExpressionEngine, CelExpressionEngine>();
        return services;
    }

    public static IEndpointRouteBuilder MapConfigurationEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGroup("/api/configuration").RequireAuthorization();
        return endpoints;
    }
}
