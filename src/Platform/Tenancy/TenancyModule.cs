using LegalDesk.Platform.Tenancy.Api;
using LegalDesk.Platform.Tenancy.Application;
using LegalDesk.Platform.Tenancy.Contracts;
using LegalDesk.Platform.Tenancy.Infrastructure;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace LegalDesk.Platform.Tenancy;

public static class TenancyModule
{
    public static IServiceCollection AddTenancy(this IServiceCollection services, IConfiguration configuration)
    {
        var connectionString = TenantDbContextExtensions.GetConnectionString(configuration);
        var provider = TenantDbContextExtensions.GetDatabaseProvider(configuration);
        services.AddScoped(_ => TenancyDbContext.Create(provider, connectionString));
        services.AddScoped<TenantContext>();
        services.AddScoped<ITenantContext>(sp => sp.GetRequiredService<TenantContext>());
        services.AddScoped<TenantProvisioner>();
        services.AddMemoryCache();
        return services;
    }

    /// <summary>Call after UseAuthentication and before UseAuthorization.</summary>
    public static IApplicationBuilder UseTenantResolution(this IApplicationBuilder app) =>
        app.UseMiddleware<TenantResolutionMiddleware>();
}
