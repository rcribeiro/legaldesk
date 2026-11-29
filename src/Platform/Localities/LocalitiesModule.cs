using LegalDesk.Platform.Localities.Api;
using LegalDesk.Platform.Localities.Application;
using LegalDesk.Platform.Localities.Contracts;
using LegalDesk.Platform.Localities.Infrastructure;
using LegalDesk.Platform.Tenancy.Contracts;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace LegalDesk.Platform.Localities;

/// <summary>Registers the Localities module: countries, states and IBGE Municipalities (ADR-0032).</summary>
public static class LocalitiesModule
{
    /// <summary>Module name, used for its migrations history table in each Tenant schema.</summary>
    public const string Name = "localities";

    public static IServiceCollection AddLocalitiesModule(this IServiceCollection services)
    {
        services.AddTenantDbContext<LocalitiesDbContext, OracleLocalitiesDbContext>(Name);
        services.AddScoped<ILocalities, LocalityService>();
        return services;
    }

    public static IEndpointRouteBuilder MapLocalityEndpoints(this IEndpointRouteBuilder endpoints)
    {
        LocalityEndpoints.Map(endpoints);
        return endpoints;
    }
}
