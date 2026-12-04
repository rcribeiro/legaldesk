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
internal sealed class UserProfileService(IdentityDbContext db, AccessResolver access, IdentityClock clock) : IProfileAssignments, ISignIns
{
    Task<AccessSnapshot> ISignIns.RecordAsync(ClaimsPrincipal user, CancellationToken cancellationToken) => MeAsync(user, cancellationToken);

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

        var name = principal.FindFirst(LegalDeskClaims.Name)?.Value;
        var email = principal.FindFirst(LegalDeskClaims.Email)?.Value;
        if (user.Seen(name, email, principal.IsInRole(LegalDeskRoles.TenantAdmin), clock.Now))
        {
            try
            {
                await db.SaveChangesAsync(ct);
            }
            catch (DbUpdateException)
            {
                // Recorded or changed by another request at the same time: last-seen bookkeeping only, nothing is lost.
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

        var user = await db.Users.FirstOrDefaultAsync(u => u.Login == snapshot.Login, ct);
        if (user is null)
        {
            return Outcome<AccessSnapshot>.Conflict();
        }

        user.Activate(profileId);
        db.Changes.Add(AccessChange.Record(AccessChangeKind.ActiveProfileSwitched, snapshot.Login, clock.Now, target.Id, target.Name, snapshot.Login,
            snapshot.ActiveProfile is { } from ? $"{from.Name} → {target.Name}" : target.Name));
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            return Outcome<AccessSnapshot>.Conflict(); // their Profiles changed meanwhile, or the Profile was deleted
        }

        access.Forget(snapshot.Login);
        return Outcome<AccessSnapshot>.Ok(await access.OfAsync(principal, ct));
    }

    /// <summary>
    /// The Tenant's Users by sign-in name, a keyset page at a time (ADR-0048: never OFFSET): <paramref name="after"/> is the page
    /// before's <see cref="UserPage.Next"/>, the last sign-in name it showed (sign-in names are unique).
    /// </summary>
    public async Task<UserPage> ListAsync(string? search, Guid? profileId, string? after, int pageSize, CancellationToken ct, bool count = true)
    {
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

        int? total = count ? await query.CountAsync(ct) : null; // on the first page: the next ones keep it
        if (!string.IsNullOrEmpty(after))
        {
            query = query.Where(u => string.Compare(u.Login, after) > 0);
        }

        var users = await query.OrderBy(u => u.Login).Take(pageSize + 1)
            .Select(u => new { u.Login, u.Name, u.Email, u.LastSeenAt, u.AssignmentVersion, u.SignInAdministrator, Ids = u.Profiles.Select(x => x.ProfileId).ToList() })
            .ToListAsync(ct);
        var names = await NamesAsync(ct);
        var items = users.Take(pageSize).Select(u => new UserView(u.Login, u.Name, u.Email, u.LastSeenAt, u.AssignmentVersion, u.SignInAdministrator, Refs(u.Ids, names))).ToList();
        return new UserPage(items, total, users.Count > pageSize ? items[^1].Login : null, pageSize);
    }

    /// <summary>One User, so a Tenant Admin edits their current Profiles (never overwrites them unseen).</summary>
    public async Task<UserView?> GetAsync(string login, CancellationToken ct)
    {
        var normalized = TenantUser.NormalizeLogin(login);
        var user = normalized is null ? null : await db.Users.AsNoTracking().Include(u => u.Profiles).FirstOrDefaultAsync(u => u.Login == normalized, ct);
        return user is null ? null
            : new UserView(user.Login, user.Name, user.Email, user.LastSeenAt, user.AssignmentVersion, user.SignInAdministrator,
                Refs(user.Profiles.Select(p => p.ProfileId), await NamesAsync(ct)));
    }

    /// <summary>
    /// Replaces a User's Profiles. A User the Tenant hasn't seen yet is added by sign-in name, so a Tenant Admin can prepare
    /// someone's Profiles before their first sign-in; a known User needs the version read (409 otherwise). Granting or
    /// revoking a privileged Profile needs a User acting as Administrator, and the last explicit Administrator stays.
    /// </summary>
    public async Task<Outcome<UserView>> SetProfilesAsync(string login, int? version, IReadOnlyList<Guid> profileIds, AccessActor actor, CancellationToken ct)
    {
        var normalized = TenantUser.NormalizeLogin(login);
        if (normalized is null)
        {
            return Outcome<UserView>.Invalid("login", "required", "Enter the user's sign-in name.");
        }

        var user = await db.Users.Include(u => u.Profiles).FirstOrDefaultAsync(u => u.Login == normalized, ct);
        if (user is not null && (version is null || user.AssignmentVersion != version))
        {
            return Outcome<UserView>.Conflict(); // never replace a known User's Profiles without having read them
        }

        var wanted = profileIds.Distinct().ToList();
        var profiles = await db.Profiles.AsNoTracking().Include(p => p.Permissions).ToDictionaryAsync(p => p.Id, ct);
        if (wanted.Any(id => !profiles.ContainsKey(id)))
        {
            return Outcome<UserView>.Invalid("profileIds", "unknown-profile", "One of the profiles no longer exists. Reload and try again.");
        }

        var current = user?.Profiles.Select(p => p.ProfileId).ToList() ?? [];
        var changed = wanted.Except(current).Concat(current.Except(wanted)).ToList();
        if (!actor.IsAdministrator && changed.Any(id => profiles.TryGetValue(id, out var p) && p.Privileged))
        {
            return Outcome<UserView>.Denied("profileIds", "administrator-only", "Only a User acting as Administrator may grant or take away profiles that manage profiles.");
        }

        var administrator = profiles.Values.FirstOrDefault(p => p.AllPermissions);
        if (administrator is not null && current.Contains(administrator.Id) && !wanted.Contains(administrator.Id)
            && await db.UserProfiles.CountAsync(u => u.ProfileId == administrator.Id, ct) <= 1)
        {
            return Outcome<UserView>.Invalid("profileIds", "last-administrator", "This is the last user holding the Administrator profile. Give it to someone else first.");
        }

        if (user is null)
        {
            user = TenantUser.Create(normalized, clock.Now);
            db.Users.Add(user);
        }

        var (added, removed) = user.SetProfiles(wanted, actor.Login, clock.Now);
        if (added.Count + removed.Count > 0)
        {
            db.Changes.Add(AccessChange.Record(AccessChangeKind.UserProfilesChanged, actor.Login, clock.Now, login: normalized,
                detail: string.Join(' ', added.Select(id => "+" + profiles[id].Name).Concat(removed.Select(id => "-" + profiles[id].Name)))));
        }

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            return Outcome<UserView>.Conflict(); // changed or added by someone else, or a Profile deleted meanwhile
        }

        return Outcome<UserView>.Ok(new UserView(user.Login, user.Name, user.Email, user.LastSeenAt, user.AssignmentVersion, user.SignInAdministrator,
            Refs(wanted, profiles.ToDictionary(p => p.Key, p => (p.Value.Name, p.Value.BuiltInKey)))));
    }

    public async Task AssignBuiltInAsync(string login, string builtInKey, string by, CancellationToken cancellationToken)
    {
        var profile = await db.Profiles.AsNoTracking().FirstOrDefaultAsync(p => p.BuiltInKey == builtInKey, cancellationToken)
            ?? throw new InvalidOperationException($"The built-in profile '{builtInKey}' does not exist in this Tenant.");
        var normalized = TenantUser.NormalizeLogin(login) ?? throw new ArgumentException("A sign-in name is required.", nameof(login));
        var user = await db.Users.AsNoTracking().Include(u => u.Profiles).FirstOrDefaultAsync(u => u.Login == normalized, cancellationToken);
        if (user?.Profiles.Any(p => p.ProfileId == profile.Id) == true)
        {
            return;
        }

        // The seed acts as Administrator: it runs as a maintenance verb, never on a User's behalf.
        await SetProfilesAsync(normalized, user?.AssignmentVersion, [.. user?.Profiles.Select(p => p.ProfileId) ?? [], profile.Id],
            new AccessActor(by, IsAdministrator: true), cancellationToken);
    }

    private async Task<Dictionary<Guid, (string Name, string? BuiltInKey)>> NamesAsync(CancellationToken ct) =>
        (await db.Profiles.AsNoTracking().Select(x => new { x.Id, x.Name, x.BuiltInKey }).ToListAsync(ct))
            .ToDictionary(x => x.Id, x => (x.Name, x.BuiltInKey));

    private static List<ProfileRef> Refs(IEnumerable<Guid> ids, Dictionary<Guid, (string Name, string? BuiltInKey)> names) =>
        ids.Where(names.ContainsKey).Select(id => new ProfileRef(id, names[id].Name, names[id].BuiltInKey))
            .OrderBy(r => r.Name, StringComparer.InvariantCultureIgnoreCase).ToList();
}

/// <remarks>
/// <see cref="Version"/>: of the User's Profiles, to send back when changing them. <see cref="SignInAdministrator"/>: their
/// sign-in carries the tenant-admin realm role, so they hold the Administrator Profile whatever is assigned here.
/// </remarks>
public sealed record UserView(
    string Login, string? Name, string? Email, DateTimeOffset? LastSeenAt, int Version, bool SignInAdministrator, IReadOnlyList<ProfileRef> Profiles);

/// <summary>A page of Users: <paramref name="Next"/> is the cursor of the next page (<c>after=</c>), null on the last one; the total comes with the first page only.</summary>
public sealed record UserPage(IReadOnlyList<UserView> Items, int? Total, string? Next, int PageSize);
