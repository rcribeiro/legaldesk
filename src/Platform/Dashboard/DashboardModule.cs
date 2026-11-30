using LegalDesk.Platform.Dashboard.Api;
using LegalDesk.Platform.Dashboard.Application;
using LegalDesk.Platform.Dashboard.Infrastructure;
using LegalDesk.Platform.Tenancy.Contracts;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace LegalDesk.Platform.Dashboard;

/// <summary>
/// Registers the Home Dashboard (ADR-0040): layouts per User and Active Profile, the Widget Catalogue and the batched data
/// request. Modules publish Datasets and Widgets through <c>Dashboard.Contracts</c>; this module is registered after them.
/// </summary>
public static class DashboardModule
{
    /// <summary>Module name, used for its migrations history table in each Tenant schema.</summary>
    public const string Name = "dashboard";

    public static IServiceCollection AddDashboardModule(this IServiceCollection services)
    {
        services.AddTenantDbContext<DashboardDbContext, OracleDashboardDbContext>(Name);
        services.TryAddSingleton(TimeProvider.System);
        services.AddMemoryCache();
        services.TryAddSingleton(DashboardOptions.Default);
        services.AddScoped<WidgetCatalogue>();
        services.AddScoped<HomeDashboardService>();
        services.AddScoped<WidgetBatch>();
        return services;
    }

    public static IEndpointRouteBuilder MapDashboardEndpoints(this IEndpointRouteBuilder endpoints)
    {
        DashboardEndpoints.Map(endpoints);
        return endpoints;
    }
}
