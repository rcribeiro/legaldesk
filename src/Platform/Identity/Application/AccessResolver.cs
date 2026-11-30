using System.Security.Claims;
using LegalDesk.Platform.Identity.Contracts;
using LegalDesk.Platform.Identity.Domain;
using LegalDesk.Platform.Identity.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Platform.Identity.Application;

/// <summary>
/// Resolves a User's access in the request's Tenant (ADR-0036 §3), once per request:
/// <list type="number">
/// <item>The Profiles assigned to the User; with the Keycloak realm role <c>tenant-admin</c>, the Administrator Profile too.</item>
/// <item>None: the Tenant's default Profile, if it has one.</item>
/// <item>The Active Profile: the one the User chose, if they still hold it; else the Administrator, if held; else the first by name.</item>
/// <item>The Permissions: the Active Profile's only. Holding a Profile grants nothing until the User switches to it.</item>
/// </list>
/// </summary>
internal sealed class AccessResolver(IdentityDbContext db) : IAccess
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

        var snapshot = await ResolveAsync(login, user.IsInRole(LegalDeskRoles.TenantAdmin), cancellationToken);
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

        var snapshot = await ResolveAsync(normalized!, user.SignInAdministrator, cancellationToken, profileId);
        return snapshot.ActiveProfile?.Id == profileId ? snapshot : null;
    }

    /// <summary>Forgets what was resolved in this request (after the User switched Profile).</summary>
    public void Forget(string login) => resolved.Remove(login);

    private async Task<AccessSnapshot> ResolveAsync(string login, bool tenantAdmin, CancellationToken ct, Guid? asProfile = null)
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
        return new AccessSnapshot(login, Ref(active), profiles.Select(Ref).ToList(), active.Granted(), defaultOnly, active.AllPermissions);
    }

    private static ProfileRef Ref(Profile p) => new(p.Id, p.Name, p.BuiltInKey);
}
