using LegalDesk.Modules.Legal.Api;
using LegalDesk.Modules.Legal.Application;
using LegalDesk.Modules.Legal.Infrastructure;
using LegalDesk.Modules.Legal.Preload;
using LegalDesk.Platform.Configuration.Contracts;
using LegalDesk.Platform.Migration.Contracts;
using LegalDesk.Platform.Tenancy.Contracts;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace LegalDesk.Modules.Legal;

/// <summary>Registers the Legal module with a host. Clients and Matters (golden module), later Dossiers, Lawsuits, Deadlines, Publications.</summary>
public static class LegalModule
{
    /// <summary>Module name, used for its migrations history table in each Tenant schema.</summary>
    public const string Name = "legal";

    public static IServiceCollection AddLegalModule(this IServiceCollection services)
    {
        services.AddTenantDbContext<LegalDbContext, OracleLegalDbContext>(Name);
        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton<LegalClock>();
        services.AddSingleton<IConfigurableEntity, ClientEntity>();
        services.AddSingleton<IConfigurableEntity, MatterEntity>();
        services.AddScoped<ClientService>();
        services.AddScoped<MatterService>();
        services.AddScoped<IPreloadStep, ClientsAndMattersPreload>();
        return services;
    }

    public static IEndpointRouteBuilder MapLegalEndpoints(this IEndpointRouteBuilder endpoints)
    {
        ClientEndpoints.Map(endpoints);
        MatterEndpoints.Map(endpoints);
        return endpoints;
    }
}
