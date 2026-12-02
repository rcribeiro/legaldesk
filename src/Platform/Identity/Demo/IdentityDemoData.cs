using LegalDesk.Platform.Identity.Application;
using LegalDesk.Platform.Identity.Domain;
using LegalDesk.Platform.Identity.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace LegalDesk.Platform.Identity.Demo;

/// <summary>
/// The demo Tenant's custom Profiles (<c>make seed</c>; SYNTHETIC data only, ADR-0015), made through the same service as
/// Administração › Perfis. A Profile with the name already there is left as it is, so a re-run adds nothing.
/// </summary>
public sealed class IdentityDemoData(IServiceProvider services)
{
    /// <summary>
    /// A custom Profile named <paramref name="name"/> with the Permissions of the built-in Profile <paramref name="builtInKey"/>
    /// less <paramref name="without"/>, made if missing and given to nobody.
    /// </summary>
    public async Task<Guid> EnsureCopyAsync(string name, string description, string builtInKey, IReadOnlyCollection<string> without, CancellationToken ct)
    {
        var db = services.GetRequiredService<IdentityDbContext>();
        var key = Profile.KeyOf(name);
        if (await db.Profiles.AsNoTracking().Where(p => p.NameKey == key).Select(p => (Guid?)p.Id).FirstOrDefaultAsync(ct) is { } id)
        {
            return id;
        }

        var source = await db.Profiles.AsNoTracking().Include(p => p.Permissions).FirstOrDefaultAsync(p => p.BuiltInKey == builtInKey, ct)
            ?? throw new InvalidOperationException($"Demo seed: the built-in profile '{builtInKey}' does not exist in this Tenant.");
        var permissions = source.Granted().Except(without, StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList();
        var created = await services.GetRequiredService<ProfileService>()
            .CreateAsync(new ProfileData(name, description, IsDefault: false, permissions), new AccessActor("seed", IsAdministrator: true), ct);
        return created.Value?.Id ?? throw new InvalidOperationException($"Demo seed: could not create the profile {name}: " +
            string.Join("; ", created.Problems.Select(p => $"{p.Path} {p.Code}")));
    }
}
