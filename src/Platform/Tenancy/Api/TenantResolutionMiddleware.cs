using LegalDesk.Platform.Identity.Contracts;
using LegalDesk.Platform.Tenancy.Contracts;
using LegalDesk.Platform.Tenancy.Infrastructure;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace LegalDesk.Platform.Tenancy.Api;

/// <summary>Sets the request's Tenant from the signed-in User's token, after checking it exists in the catalog.</summary>
internal sealed class TenantResolutionMiddleware(RequestDelegate next)
{
    private static readonly TimeSpan CacheFor = TimeSpan.FromMinutes(5);

    public async Task InvokeAsync(HttpContext http, TenantContext tenant, TenancyDbContext catalog, IMemoryCache cache)
    {
        if (http.User.Identity?.IsAuthenticated == true)
        {
            var slug = http.User.FindFirst(LegalDeskClaims.Tenant)?.Value;
            if (slug is null || !TenantSchema.IsValidSlug(slug) || !await ExistsAsync(slug, catalog, cache, http.RequestAborted))
            {
                http.Response.StatusCode = StatusCodes.Status403Forbidden;
                return;
            }

            tenant.Slug = slug;
        }

        await next(http);
    }

    private static async Task<bool> ExistsAsync(string slug, TenancyDbContext catalog, IMemoryCache cache, CancellationToken ct)
    {
        var key = "tenant-exists:" + slug;
        if (cache.TryGetValue(key, out bool exists))
        {
            return exists;
        }

        exists = await catalog.Tenants.AnyAsync(t => t.Slug == slug, ct);
        cache.Set(key, exists, CacheFor);
        return exists;
    }
}

internal sealed class TenantContext : ITenantContext
{
    public string? Slug { get; set; }
}
