using LegalDesk.Platform.Tenancy.Contracts;

namespace LegalDesk.Platform.Identity.Domain;

/// <summary>
/// A User as the Tenant knows them (glossary: User), by the sign-in name Keycloak gives (<c>preferred_username</c>, lower
/// case). The row exists once the User has signed in or a Tenant Admin has given them a Profile. Keycloak keeps the
/// password, MFA and federation (ADR-0010); this keeps the User's Profiles and Active Profile (ADR-0036).
/// </summary>
public sealed class TenantUser : IVersioned
{
    public const int LoginMaxLength = 200;

    private readonly List<UserProfile> profiles = [];

    private TenantUser()
    {
        Login = "";
    }

    public string Login { get; private set; }

    /// <summary>The name in the User's last token, for lists; null until they sign in.</summary>
    public string? Name { get; private set; }

    public string? Email { get; private set; }

    /// <summary>The Profile the User chose in the profile switcher; null to use the first one they hold (ADR-0036 §3).</summary>
    public Guid? ActiveProfileId { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset? LastSeenAt { get; private set; }

    public IReadOnlyCollection<UserProfile> Profiles => profiles;

    public int Version { get; private set; }

    void IVersioned.IncrementVersion() => Version++;

    /// <summary>The sign-in name as stored: trimmed and lower case, as Keycloak compares it.</summary>
    public static string? NormalizeLogin(string? login)
    {
        var trimmed = login?.Trim().ToLowerInvariant();
        return string.IsNullOrEmpty(trimmed) || trimmed.Length > LoginMaxLength ? null : trimmed;
    }

    public static TenantUser Create(string login, DateTimeOffset now) => new() { Login = login, CreatedAt = now };

    /// <summary>Refreshes what the token says about the User; returns false when nothing changed (no write needed).</summary>
    public bool Seen(string? name, string? email, DateTimeOffset now)
    {
        name = string.IsNullOrWhiteSpace(name) ? Name : name.Trim()[..Math.Min(name.Trim().Length, 200)];
        email = string.IsNullOrWhiteSpace(email) ? Email : email.Trim()[..Math.Min(email.Trim().Length, 320)];
        // Last seen is kept to the hour: a list of Users needs no more, and it spares a write on every page load.
        var changed = name != Name || email != Email || LastSeenAt is null || now - LastSeenAt.Value >= TimeSpan.FromHours(1);
        (Name, Email) = (name, email);
        if (changed)
        {
            LastSeenAt = now;
        }

        return changed;
    }

    public void Activate(Guid? profileId) => ActiveProfileId = profileId;

    /// <summary>Replaces the User's Profiles; the Active Profile is dropped when the User no longer holds it.</summary>
    public (IReadOnlyList<Guid> Added, IReadOnlyList<Guid> Removed) SetProfiles(IReadOnlyCollection<Guid> profileIds, string by, DateTimeOffset now)
    {
        var removed = profiles.Where(p => !profileIds.Contains(p.ProfileId)).Select(p => p.ProfileId).ToList();
        var added = profileIds.Where(id => profiles.All(p => p.ProfileId != id)).Distinct().ToList();
        profiles.RemoveAll(p => removed.Contains(p.ProfileId));
        profiles.AddRange(added.Select(id => new UserProfile(Login, id, by, now)));
        if (ActiveProfileId is { } active && !profileIds.Contains(active))
        {
            ActiveProfileId = null;
        }

        return (added, removed);
    }
}

/// <summary>A Profile a User holds (LegalDesk 12 <c>SIS_USUARIOPERFIL</c>).</summary>
public sealed class UserProfile(string login, Guid profileId, string assignedBy, DateTimeOffset assignedAt)
{
    public string Login { get; private set; } = login;

    public Guid ProfileId { get; private set; } = profileId;

    public string AssignedBy { get; private set; } = assignedBy;

    public DateTimeOffset AssignedAt { get; private set; } = assignedAt;
}
