using LegalDesk.Platform.Identity.Contracts;
using LegalDesk.Platform.Identity.Domain;
using LegalDesk.Platform.Identity.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Platform.Identity.Application;

/// <summary>Known Users by sign-in name, for other modules that name Users (e.g. Reclassification Windows, ADR-0042).</summary>
internal sealed class UserDirectory(IdentityDbContext db) : IUserDirectory
{
    public async Task<IReadOnlySet<string>> KnownAsync(IReadOnlyCollection<string> logins, CancellationToken ct)
    {
        var wanted = logins.Select(TenantUser.NormalizeLogin).OfType<string>().Distinct().ToList();
        if (wanted.Count == 0)
        {
            return new HashSet<string>(StringComparer.Ordinal);
        }

        return (await db.Users.AsNoTracking().Where(u => wanted.Contains(u.Login)).Select(u => u.Login).ToListAsync(ct)).ToHashSet(StringComparer.Ordinal);
    }

    public async Task<UserContact?> ContactAsync(string login, CancellationToken ct)
    {
        var normalized = TenantUser.NormalizeLogin(login);
        return normalized is null
            ? null
            : await db.Users.AsNoTracking().Where(u => u.Login == normalized).Select(u => new UserContact(u.Login, u.Name, u.Email)).FirstOrDefaultAsync(ct);
    }

    public async Task<IReadOnlyList<string>> HoldersOfAsync(string permission, CancellationToken ct)
    {
        var profiles = db.Profiles.Where(p => p.AllPermissions || p.Permissions.Any(x => x.Permission == permission)).Select(p => p.Id);
        var holders = await db.UserProfiles.AsNoTracking().Where(u => profiles.Contains(u.ProfileId)).Select(u => u.Login).ToListAsync(ct);
        // Sign-in Administrators (the identity provider's tenant-admin role) hold every Permission (ADR-0036).
        holders.AddRange(await db.Users.AsNoTracking().Where(u => u.SignInAdministrator).Select(u => u.Login).ToListAsync(ct));
        return holders.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList();
    }

    public async Task<IReadOnlySet<string>> HoldingAsync(IReadOnlyCollection<string> anyOf, CancellationToken ct)
    {
        var logins = await db.Users.AsNoTracking().Select(u => u.Login).ToListAsync(ct);
        return await MayEverAsync(logins, anyOf, ct);
    }

    public async Task<IReadOnlySet<string>> DefaultOnlyAsync(IReadOnlyCollection<string> logins, CancellationToken ct)
    {
        var wanted = logins.Select(TenantUser.NormalizeLogin).OfType<string>().Distinct().ToList();
        var holding = new HashSet<string>(StringComparer.Ordinal);
        foreach (var chunk in wanted.Chunk(500))
        {
            holding.UnionWith(await db.Users.AsNoTracking().Where(u => chunk.Contains(u.Login) && (u.SignInAdministrator || u.Profiles.Any()))
                .Select(u => u.Login).ToListAsync(ct));
        }

        return wanted.Where(l => !holding.Contains(l)).ToHashSet(StringComparer.Ordinal);
    }

    public async Task<IReadOnlySet<string>> MayEverAsync(IReadOnlyCollection<string> logins, IReadOnlyCollection<string> anyOf, CancellationToken ct)
    {
        var wanted = logins.Select(TenantUser.NormalizeLogin).OfType<string>().Distinct().ToList();
        var result = new HashSet<string>(StringComparer.Ordinal);
        if (wanted.Count == 0)
        {
            return result;
        }

        // A Tenant has at most a few hundred Profiles: read them all once, as AccessResolver would for each User.
        var profiles = await db.Profiles.AsNoTracking().Include(p => p.Permissions).ToListAsync(ct);
        var granting = profiles.Where(p => p.AllPermissions || p.Granted().Overlaps(anyOf)).ToList();
        var grantingIds = granting.Select(p => p.Id).ToHashSet();
        var administrator = granting.Any(p => p.BuiltInKey == BuiltInProfiles.Administrator);
        var defaultGrants = granting.Any(p => p.DefaultSlot != null);
        var users = new Dictionary<string, (bool Bootstrap, List<Guid> Ids)>(StringComparer.Ordinal);
        foreach (var chunk in wanted.Chunk(500))
        {
            foreach (var u in await db.Users.AsNoTracking().Where(u => chunk.Contains(u.Login))
                .Select(u => new { u.Login, u.SignInAdministrator, Ids = u.Profiles.Select(p => p.ProfileId).ToList() }).ToListAsync(ct))
            {
                users[u.Login] = (u.SignInAdministrator, u.Ids);
            }
        }

        foreach (var login in wanted)
        {
            var found = users.TryGetValue(login, out var u);
            var holdsNone = !found || (u.Ids.Count == 0 && !u.Bootstrap);
            if ((holdsNone && defaultGrants) || (found && ((u.Bootstrap && administrator) || u.Ids.Any(grantingIds.Contains))))
            {
                result.Add(login);
            }
        }

        return result;
    }
}
