using System.Collections.Frozen;
using System.Security.Claims;
using LegalDesk.Platform.Identity.Contracts;
using LegalDesk.Platform.Identity.Domain;
using LegalDesk.Platform.Identity.Infrastructure;
using LegalDesk.Platform.Tenancy.Contracts;
using LegalDesk.Platform.Tenancy.Contracts.Caching;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace LegalDesk.Platform.Identity.Application;

/// <summary>
/// Resolves a User's access in the request's Tenant (ADR-0036 §3), once per request:
/// <list type="number">
/// <item>The Profiles assigned to the User; with the Keycloak realm role <c>tenant-admin</c>, the Administrator Profile too.</item>
/// <item>None: the Tenant's default Profile, if it has one.</item>
/// <item>The Active Profile: the one the User chose, if they still hold it; else the Administrator, if held; else the first by name.</item>
/// <item>The Permissions: the Active Profile's only. Holding a Profile grants nothing until the User switches to it.</item>
/// </list>
/// Across requests, the result is cached (<see cref="AccessCache"/>) under the Tenant, the User, the bootstrap role and the
/// Tenant's <see cref="AccessGeneration"/>, which every access change increments in its own transaction. A request reads that
/// one row (a primary-key lookup) instead of resolving again (2-3 queries), and the first request after a change, on any API
/// instance, misses the cache and resolves afresh: a revoked Permission is refused at once.
/// </summary>
internal sealed class AccessResolver(IdentityDbContext db, ITenantContext tenant, BoundedCache<AccessCache> cache, ITenantScopeFactory scopes) : IAccess
{
    private readonly Dictionary<string, AccessSnapshot> resolved = new(StringComparer.Ordinal);

    public async Task<AccessSnapshot> OfAsync(ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var login = TenantUser.NormalizeLogin(user.Identity?.IsAuthenticated == true ? user.Identity.Name : null);
        if (login is null)
        {
            return AccessSnapshot.None("");
        }

        if (resolved.TryGetValue(login, out var cached))
        {
            return cached;
        }

        var tenantAdmin = user.IsInRole(LegalDeskRoles.TenantAdmin);
        if (db.Database.CurrentTransaction is not null)
        {
            // Inside an Identity transaction the data may be uncommitted: resolve here, and cache nothing.
            return resolved[login] = await ResolveAsync(db, login, tenantAdmin, cancellationToken);
        }

        // The stamp first, then the data: a change committed in between leaves fresher data under the older stamp, never the reverse.
        var generation = await db.Generation.AsNoTracking().Where(g => g.Id == AccessGeneration.RowId).Select(g => g.Value).FirstOrDefaultAsync(cancellationToken);
        var snapshot = await cache.Cache.GetOrLoadAsync(
            new AccessCache.Key(tenant.SchemaName, login, tenantAdmin, generation),
            () => LoadAsync(tenant.Slug!, login, tenantAdmin),
            AccessCache.Expiry,
            AccessCache.SizeOf,
            cancellationToken);
        resolved[login] = snapshot;
        return snapshot;
    }

    public async Task<AccessSnapshot?> AsProfileAsync(string login, Guid profileId, CancellationToken cancellationToken)
    {
        var normalized = TenantUser.NormalizeLogin(login);
        var user = normalized is null ? null
            : await db.Users.AsNoTracking().Where(u => u.Login == normalized).Select(u => new { u.SignInAdministrator }).FirstOrDefaultAsync(cancellationToken);
        if (user is null)
        {
            return null;
        }

        var snapshot = await ResolveAsync(db, normalized!, user.SignInAdministrator, cancellationToken, profileId);
        return snapshot.ActiveProfile?.Id == profileId ? snapshot : null;
    }

    /// <summary>Forgets what was resolved in this request (after the User switched Profile).</summary>
    public void Forget(string login) => resolved.Remove(login);

    /// <summary>
    /// The shared load of a missing cache entry, in its own Tenant scope: concurrent requests wait for it, so it never uses the
    /// first caller's DbContext, which that request may dispose (aborted) while the others still wait.
    /// </summary>
    private async Task<AccessSnapshot> LoadAsync(string slug, string login, bool tenantAdmin)
    {
        await using var scope = scopes.CreateTenantScope(slug);
        return await ResolveAsync(scope.ServiceProvider.GetRequiredService<IdentityDbContext>(), login, tenantAdmin, CancellationToken.None);
    }

    private static async Task<AccessSnapshot> ResolveAsync(IdentityDbContext db, string login, bool tenantAdmin, CancellationToken ct, Guid? asProfile = null)
    {
        var stored = await db.Users.AsNoTracking().Where(u => u.Login == login)
            .Select(u => new { u.ActiveProfileId, Ids = u.Profiles.Select(p => p.ProfileId).ToList() })
            .FirstOrDefaultAsync(ct);
        var ids = stored?.Ids ?? [];
        var profiles = await db.Profiles.AsNoTracking().Include(p => p.Permissions)
            .Where(p => ids.Contains(p.Id) || (tenantAdmin && p.BuiltInKey == BuiltInProfiles.Administrator))
            .ToListAsync(ct);
        var defaultOnly = false;
        if (profiles.Count == 0)
        {
            profiles = await db.Profiles.AsNoTracking().Include(p => p.Permissions).Where(p => p.DefaultSlot != null)
                .OrderBy(p => p.NameKey).ThenBy(p => p.Id).Take(1).ToListAsync(ct);
            defaultOnly = profiles.Count > 0;
        }

        if (profiles.Count == 0)
        {
            return AccessSnapshot.None(login);
        }

        profiles = profiles.OrderBy(p => p.Name, StringComparer.InvariantCultureIgnoreCase).ThenBy(p => p.Id).ToList();
        var active = profiles.FirstOrDefault(p => p.Id == (asProfile ?? stored?.ActiveProfileId))
            ?? profiles.FirstOrDefault(p => p.AllPermissions)
            ?? profiles[0];
        return new AccessSnapshot(login, Ref(active), profiles.Select(Ref).ToList(), active.Granted().ToFrozenSet(StringComparer.Ordinal), defaultOnly, active.AllPermissions);
    }

    private static ProfileRef Ref(Profile p) => new(p.Id, p.Name, p.BuiltInKey);
}

/// <summary>
/// Resolved access across requests, for every Tenant of the process (a <see cref="BoundedCache"/>). Bounded at 32 MB: about
/// 30,000 Users' access at once, a few hundred bytes to a few KB each.
/// </summary>
internal sealed class AccessCache
{
    public const long SizeLimitBytes = 32L * 1024 * 1024;

    /// <summary>
    /// Only bounds memory: every change made through the platform, and every Tenant migration (which may grant Permissions to
    /// built-in Profiles with SQL), moves the generation on, so it takes effect at once. Only a manual SQL edit of the access
    /// tables waits for the expiry.
    /// </summary>
    public static readonly TimeSpan Expiry = TimeSpan.FromSeconds(60);

    public static long SizeOf(AccessSnapshot snapshot) =>
        256 + (snapshot.Login.Length * 2) + (snapshot.Profiles.Count * 96) + snapshot.Permissions.Sum(p => 48 + (p.Length * 2));

    public sealed record Key(string Schema, string Login, bool TenantAdmin, long Generation);
}
