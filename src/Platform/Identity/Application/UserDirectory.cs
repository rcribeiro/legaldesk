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
}
