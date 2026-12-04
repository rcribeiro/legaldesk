using LegalDesk.Platform.Identity.Contracts;
using LegalDesk.Platform.Tenancy.Contracts;

namespace LegalDesk.Platform.Identity.Domain;

/// <summary>
/// A named set of Permissions a Tenant Admin assigns to Users (glossary: Profile; LegalDesk 12 <c>SIS_PERFIL</c>; ADR-0036).
/// Every Tenant starts with the built-in Profiles (<see cref="BuiltInProfiles"/>) and may rename, change or delete them, or
/// add its own. The Administrator Profile always grants every Permission, including ones added later, and can't be changed
/// or deleted.
/// </summary>
public sealed class Profile : IVersioned
{
    public const int NameMaxLength = 100;
    public const int DescriptionMaxLength = 500;

    private readonly List<ProfilePermission> permissions = [];

    private Profile()
    {
        Name = CreatedBy = UpdatedBy = "";
    }

    public Guid Id { get; private set; }

    /// <summary>The built-in Profile this row started as (<see cref="BuiltInProfiles"/>); null for a Tenant's own Profiles.</summary>
    public string? BuiltInKey { get; private set; }

    public string Name { get; private set; }

    /// <summary>The name upper-cased: unique per Tenant, so two Profiles never share a name ignoring case (enforced by an index).</summary>
    public string NameKey { get; private set; } = "";

    public string? Description { get; private set; }

    /// <summary>Held by every User who has no Profile assigned. At most one Profile of a Tenant is the default.</summary>
    public bool IsDefault => DefaultSlot is not null;

    /// <summary>"default" on the default Profile, null on the others: a unique index keeps one default per Tenant.</summary>
    public string? DefaultSlot { get; private set; }

    /// <summary>Grants every Permission, present and future: the Administrator Profile only.</summary>
    public bool AllPermissions { get; private set; }

    public IReadOnlyCollection<ProfilePermission> Permissions => permissions;

    public string CreatedBy { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public string UpdatedBy { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }

    /// <summary>Optimistic concurrency (ADR-0026): checked on update, incremented on every save.</summary>
    public int Version { get; private set; }

    void IVersioned.IncrementVersion() => Version++;

    public const string DefaultSlotValue = "default";

    /// <summary>True for the Administrator Profile, which nobody may change or delete.</summary>
    public bool Locked => AllPermissions;

    /// <summary>
    /// The Administrator, or any Profile that grants <c>profiles.manage</c>: only a User acting as Administrator may grant,
    /// revoke, change or delete it, or make it the default (ADR-0036 §6), so nobody can raise their own access.
    /// </summary>
    public bool Privileged => AllPermissions || permissions.Any(p => p.Permission == Contracts.Permissions.ProfilesManage);

    /// <summary>A name as its unique key: trimmed and upper-cased.</summary>
    public static string KeyOf(string name) => name.Trim().ToUpperInvariant();

    /// <summary>What this Profile grants: the stored Permissions, or every Permission for the Administrator.</summary>
    public IReadOnlySet<string> Granted() =>
        AllPermissions
            ? Contracts.Permissions.All.Select(p => p.Key).ToHashSet(StringComparer.Ordinal)
            : permissions.Select(p => p.Permission).Where(Contracts.Permissions.IsKnown).ToHashSet(StringComparer.Ordinal);

    public static Profile Create(ProfileData data, string user, DateTimeOffset now)
    {
        var profile = new Profile { Id = Guid.CreateVersion7(now), CreatedBy = user, CreatedAt = now };
        profile.Update(data, user, now);
        return profile;
    }

    public void Update(ProfileData data, string user, DateTimeOffset now)
    {
        if (Locked)
        {
            throw new InvalidOperationException("The Administrator Profile can't be changed.");
        }

        Name = data.Name.Trim();
        NameKey = KeyOf(Name);
        Description = string.IsNullOrWhiteSpace(data.Description) ? null : data.Description.Trim();
        DefaultSlot = data.IsDefault ? DefaultSlotValue : null;
        var wanted = data.Permissions.Distinct(StringComparer.Ordinal).ToHashSet(StringComparer.Ordinal);
        permissions.RemoveAll(p => !wanted.Contains(p.Permission));
        foreach (var permission in wanted.Where(w => permissions.All(p => p.Permission != w)).Order(StringComparer.Ordinal))
        {
            permissions.Add(new ProfilePermission(Id, permission));
        }

        UpdatedBy = user;
        UpdatedAt = now;
    }

    /// <summary>Grants <paramref name="add"/> and takes away <paramref name="remove"/>, keeping the rest (a Workflow Template, ADR-0059 §2).</summary>
    public void ChangeGrants(IReadOnlySet<string> add, IReadOnlySet<string> remove, string user, DateTimeOffset now)
    {
        if (Locked)
        {
            throw new InvalidOperationException("The Administrator Profile can't be changed.");
        }

        permissions.RemoveAll(p => remove.Contains(p.Permission));
        foreach (var permission in add.Where(a => !remove.Contains(a) && permissions.All(p => p.Permission != a)).Order(StringComparer.Ordinal))
        {
            permissions.Add(new ProfilePermission(Id, permission));
        }

        UpdatedBy = user;
        UpdatedAt = now;
    }

    /// <summary>Another Profile became the default.</summary>
    public void ClearDefault(string user, DateTimeOffset now)
    {
        DefaultSlot = null;
        UpdatedBy = user;
        UpdatedAt = now;
    }
}

/// <summary>One Permission a Profile grants.</summary>
public sealed class ProfilePermission(Guid profileId, string permission)
{
    public Guid ProfileId { get; private set; } = profileId;

    public string Permission { get; private set; } = permission;
}

/// <summary>A Profile as a Tenant Admin sends it.</summary>
public sealed record ProfileData(string Name, string? Description, bool IsDefault, IReadOnlyList<string> Permissions);
