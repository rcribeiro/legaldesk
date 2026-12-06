using LegalDesk.Platform.Tenancy.Api;
using LegalDesk.Platform.Tenancy.Application;
using LegalDesk.Platform.Tenancy.Contracts;
using LegalDesk.Platform.Tenancy.Infrastructure;
using Microsoft.AspNetCore.Builder;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace LegalDesk.Platform.Tenancy;

public static class TenancyModule
{
    public static IServiceCollection AddTenancy(this IServiceCollection services, IConfiguration configuration)
    {
        services.TryAddSingleton(_ => TenantDatabase.From(configuration)); // one connection pool for the catalog and every Tenant
        services.AddScoped(sp => TenancyDbContext.Create(sp.GetRequiredService<TenantDatabase>()));
        services.AddScoped<TenantContext>();
        services.AddScoped<ITenantContext>(sp => sp.GetRequiredService<TenantContext>());
        services.AddScoped<TenantProvisioner>();
        services.AddSingleton<ITenantScopeFactory, TenantScopeFactory>();
        services.AddScoped<ITenantCatalog, TenantCatalog>();
        services.AddScoped<IWorkerHeartbeat, WorkerHeartbeats>();
        services.AddMemoryCache();
        return services;
    }

    /// <summary>
    /// First in the pipeline: a request the client abandoned ends as a cancellation on both databases, never as an error
    /// (<see cref="ClientAbortMiddleware"/>).
    /// </summary>
    public static IApplicationBuilder UseClientAbortHandling(this IApplicationBuilder app) =>
        app.UseMiddleware<ClientAbortMiddleware>();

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
