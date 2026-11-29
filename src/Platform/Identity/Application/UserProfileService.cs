using System.Security.Claims;
using LegalDesk.Platform.Identity.Contracts;
using LegalDesk.Platform.Identity.Domain;
using LegalDesk.Platform.Identity.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Platform.Identity.Application;

/// <summary>
/// Users' Profiles (ADR-0036): the signed-in User's own access and Profile switch, and, for Users whose Active Profile grants
/// <c>profiles.manage</c>, the list of the Tenant's Users and the Profiles each holds.
/// </summary>
internal sealed class UserProfileService(IdentityDbContext db, AccessResolver access, IdentityClock clock) : IProfileAssignments
{
    /// <summary>The signed-in User's access, recording that they were seen (so Tenant Admins find them in the list).</summary>
    public async Task<AccessSnapshot> MeAsync(ClaimsPrincipal principal, CancellationToken ct)
    {
        var snapshot = await access.OfAsync(principal, ct);
        if (snapshot.Login.Length == 0)
        {
            return snapshot;
        }

        var user = await db.Users.FirstOrDefaultAsync(u => u.Login == snapshot.Login, ct);
        if (user is null)
        {
            user = TenantUser.Create(snapshot.Login, clock.Now);
            db.Users.Add(user);
        }

        if (user.Seen(principal.FindFirst(LegalDeskClaims.Name)?.Value, principal.FindFirst(LegalDeskClaims.Email)?.Value, clock.Now))
        {
            try
            {
                await db.SaveChangesAsync(ct);
            }
            catch (DbUpdateException)
            {
                // Two first requests of the same User at once: the other one recorded them. Nothing is lost.
                db.ChangeTracker.Clear();
            }
        }

        return snapshot;
    }

    /// <summary>Switches the signed-in User's Active Profile to one they hold.</summary>
    public async Task<Outcome<AccessSnapshot>> SwitchAsync(ClaimsPrincipal principal, Guid profileId, CancellationToken ct)
    {
        var snapshot = await MeAsync(principal, ct);
        var target = snapshot.Profiles.FirstOrDefault(p => p.Id == profileId);
        if (target is null)
        {
            return Outcome<AccessSnapshot>.Invalid("profileId", "profile-not-held", "You don't hold this profile.");
        }

        if (snapshot.ActiveProfile?.Id == profileId)
        {
            return Outcome<AccessSnapshot>.Ok(snapshot);
        }

        var user = await db.Users.FirstAsync(u => u.Login == snapshot.Login, ct);
        user.Activate(profileId);
        db.Changes.Add(AccessChange.Record(AccessChangeKind.ActiveProfileSwitched, snapshot.Login, clock.Now, target.Id, target.Name, snapshot.Login,
            snapshot.ActiveProfile is { } from ? $"{from.Name} → {target.Name}" : target.Name));
        await db.SaveChangesAsync(ct);
        access.Forget(snapshot.Login);
        return Outcome<AccessSnapshot>.Ok(await access.OfAsync(principal, ct));
    }

    public async Task<UserPage> ListAsync(string? search, Guid? profileId, int page, int pageSize, CancellationToken ct)
    {
        page = Math.Max(page, 1);
        pageSize = Math.Clamp(pageSize, 1, 200);
        var query = db.Users.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(search))
        {
            var s = search.Trim().ToUpperInvariant();
            query = query.Where(u => u.Login.ToUpper().Contains(s) || (u.Name != null && u.Name.ToUpper().Contains(s)) || (u.Email != null && u.Email.ToUpper().Contains(s)));
        }

        if (profileId is { } p)
        {
            query = query.Where(u => u.Profiles.Any(x => x.ProfileId == p));
        }

        var total = await query.CountAsync(ct);
        var users = await query.OrderBy(u => u.Login).Skip((page - 1) * pageSize).Take(pageSize)
            .Select(u => new { u.Login, u.Name, u.Email, u.LastSeenAt, u.Version, Ids = u.Profiles.Select(x => x.ProfileId).ToList() })
            .ToListAsync(ct);
        var names = await db.Profiles.AsNoTracking().Select(x => new { x.Id, x.Name, x.BuiltInKey }).ToDictionaryAsync(x => x.Id, ct);
        var items = users.Select(u => new UserView(u.Login, u.Name, u.Email, u.LastSeenAt, u.Version,
            u.Ids.Where(names.ContainsKey).Select(id => new ProfileRef(id, names[id].Name, names[id].BuiltInKey))
                .OrderBy(r => r.Name, StringComparer.CurrentCultureIgnoreCase).ToList())).ToList();
        return new UserPage(items, total, page, pageSize);
    }

    /// <summary>
    /// Replaces a User's Profiles. A User the Tenant hasn't seen yet is added by sign-in name, so a Tenant Admin can prepare
    /// someone's Profiles before their first sign-in.
    /// </summary>
    public async Task<Outcome<UserView>> SetProfilesAsync(string login, int? version, IReadOnlyList<Guid> profileIds, string by, CancellationToken ct)
    {
        var normalized = TenantUser.NormalizeLogin(login);
        if (normalized is null)
        {
            return Outcome<UserView>.Invalid("login", "required", "Enter the user's sign-in name.");
        }

        var user = await db.Users.Include(u => u.Profiles).FirstOrDefaultAsync(u => u.Login == normalized, ct);
        if (user is not null && version is { } v && user.Version != v)
        {
            return Outcome<UserView>.Conflict();
        }

        var wanted = profileIds.Distinct().ToList();
        var profiles = await db.Profiles.AsNoTracking().Where(p => wanted.Contains(p.Id)).Select(p => new { p.Id, p.Name, p.BuiltInKey }).ToDictionaryAsync(p => p.Id, ct);
        if (profiles.Count != wanted.Count)
        {
            return Outcome<UserView>.Invalid("profileIds", "unknown-profile", "One of the profiles no longer exists. Reload and try again.");
        }

        if (user is null)
        {
            user = TenantUser.Create(normalized, clock.Now);
            db.Users.Add(user);
        }

        var allNames = await db.Profiles.AsNoTracking().Select(p => new { p.Id, p.Name }).ToDictionaryAsync(p => p.Id, p => p.Name, ct);
        var (added, removed) = user.SetProfiles(wanted, by, clock.Now);
        if (added.Count + removed.Count > 0)
        {
            db.Changes.Add(AccessChange.Record(AccessChangeKind.UserProfilesChanged, by, clock.Now, login: normalized,
                detail: string.Join(' ', added.Select(id => "+" + allNames.GetValueOrDefault(id)).Concat(removed.Select(id => "-" + allNames.GetValueOrDefault(id, "?"))))));
        }

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Outcome<UserView>.Conflict();
        }
        catch (DbUpdateException) when (version is null)
        {
            return Outcome<UserView>.Conflict(); // added by someone else at the same time
        }

        return Outcome<UserView>.Ok(new UserView(user.Login, user.Name, user.Email, user.LastSeenAt, user.Version,
            wanted.Select(id => new ProfileRef(id, profiles[id].Name, profiles[id].BuiltInKey)).OrderBy(r => r.Name, StringComparer.CurrentCultureIgnoreCase).ToList()));
    }

    public async Task AssignBuiltInAsync(string login, string builtInKey, string by, CancellationToken cancellationToken)
    {
        var profile = await db.Profiles.AsNoTracking().FirstOrDefaultAsync(p => p.BuiltInKey == builtInKey, cancellationToken)
            ?? throw new InvalidOperationException($"The built-in profile '{builtInKey}' does not exist in this Tenant.");
        var normalized = TenantUser.NormalizeLogin(login) ?? throw new ArgumentException("A sign-in name is required.", nameof(login));
        var user = await db.Users.Include(u => u.Profiles).FirstOrDefaultAsync(u => u.Login == normalized, cancellationToken);
        if (user?.Profiles.Any(p => p.ProfileId == profile.Id) == true)
        {
            return;
        }

        await SetProfilesAsync(normalized, user?.Version, [.. user?.Profiles.Select(p => p.ProfileId) ?? [], profile.Id], by, cancellationToken);
    }
}

public sealed record UserView(string Login, string? Name, string? Email, DateTimeOffset? LastSeenAt, int Version, IReadOnlyList<ProfileRef> Profiles);

public sealed record UserPage(IReadOnlyList<UserView> Items, int Total, int Page, int PageSize);
