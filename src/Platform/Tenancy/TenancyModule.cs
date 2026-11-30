using LegalDesk.Platform.Tenancy.Api;
using LegalDesk.Platform.Tenancy.Application;
using LegalDesk.Platform.Tenancy.Contracts;
using LegalDesk.Platform.Tenancy.Infrastructure;
using Microsoft.AspNetCore.Builder;
using Microsoft.EntityFrameworkCore;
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
        services.AddSingleton<ITenantScopeFactory, TenantScopeFactory>();
        services.AddScoped<ITenantCatalog, TenantCatalog>();
        services.AddMemoryCache();
        return services;
    }

    /// <summary>Call after UseAuthentication and before UseAuthorization.</summary>
    public static IApplicationBuilder UseTenantResolution(this IApplicationBuilder app) =>
        app.UseMiddleware<TenantResolutionMiddleware>();
}

/// <summary>Acting for one Tenant outside an HTTP request (worker jobs, the migration host).</summary>
public static class TenantScopes
{
    /// <summary>A service scope whose ITenantContext is the given Tenant. Dispose it when the work is done.</summary>
    public static AsyncServiceScope CreateTenantScope(this IServiceProvider services, string slug)
    {
        if (!TenantSchema.IsValidSlug(slug))
        {
            throw new ArgumentException($"Invalid Tenant slug '{slug}'.", nameof(slug));
        }

        var scope = services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<TenantContext>().Slug = slug;
        return scope;
    }
}

internal sealed class TenantScopeFactory(IServiceProvider services) : ITenantScopeFactory
{
    public AsyncServiceScope CreateTenantScope(string slug) => services.CreateTenantScope(slug);
}

internal sealed class TenantCatalog(TenancyDbContext catalog) : ITenantCatalog
{
    public async Task<IReadOnlyList<string>> SlugsAsync(CancellationToken cancellationToken) =>
        await catalog.Tenants.AsNoTracking().OrderBy(t => t.Slug).Select(t => t.Slug).ToListAsync(cancellationToken);
}
