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
}
