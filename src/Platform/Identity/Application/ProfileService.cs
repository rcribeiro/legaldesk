using LegalDesk.Platform.Identity.Contracts;
using LegalDesk.Platform.Identity.Domain;
using LegalDesk.Platform.Identity.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Platform.Identity.Application;

/// <summary>Profiles and their Permissions (ADR-0036), changed by Users whose Active Profile grants <c>profiles.manage</c>.</summary>
internal sealed class ProfileService(IdentityDbContext db, IdentityClock clock)
{
    public async Task<IReadOnlyList<ProfileView>> ListAsync(CancellationToken ct)
    {
        var profiles = await db.Profiles.AsNoTracking().Include(p => p.Permissions).ToListAsync(ct);
        var holders = await db.UserProfiles.AsNoTracking().GroupBy(u => u.ProfileId).Select(g => new { g.Key, Count = g.Count() })
            .ToDictionaryAsync(g => g.Key, g => g.Count, ct);
        return profiles.OrderBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase).ThenBy(p => p.Id)
            .Select(p => ProfileView.From(p, holders.GetValueOrDefault(p.Id))).ToList();
    }

    public async Task<ProfileView?> GetAsync(Guid id, CancellationToken ct)
    {
        var profile = await db.Profiles.AsNoTracking().Include(p => p.Permissions).FirstOrDefaultAsync(p => p.Id == id, ct);
        return profile is null ? null : ProfileView.From(profile, await db.UserProfiles.CountAsync(u => u.ProfileId == id, ct));
    }

    public async Task<Outcome<ProfileView>> CreateAsync(ProfileData data, string by, CancellationToken ct)
    {
        var problems = await ValidateAsync(data, null, ct);
        if (problems.Count > 0)
        {
            return Outcome<ProfileView>.Invalid(problems);
        }

        var profile = Profile.Create(data, by, clock.Now);
        await ClearOtherDefaultsAsync(profile, by, ct);
        db.Profiles.Add(profile);
        db.Changes.Add(AccessChange.Record(AccessChangeKind.ProfileCreated, by, clock.Now, profile.Id, profile.Name,
            detail: Diff(new HashSet<string>(), profile.Granted()) + (profile.IsDefault ? " (default)" : "")));
        await db.SaveChangesAsync(ct);
        return Outcome<ProfileView>.Ok(ProfileView.From(profile, 0));
    }

    public async Task<Outcome<ProfileView>> UpdateAsync(Guid id, int version, ProfileData data, string by, CancellationToken ct)
    {
        var profile = await db.Profiles.Include(p => p.Permissions).FirstOrDefaultAsync(p => p.Id == id, ct);
        if (profile is null)
        {
            return Outcome<ProfileView>.Missing();
        }

        if (profile.Version != version)
        {
            return Outcome<ProfileView>.Conflict();
        }

        if (profile.Locked)
        {
            return Outcome<ProfileView>.Invalid("id", "profile-locked", "The Administrator profile always grants everything and can't be changed.");
        }

        var problems = await ValidateAsync(data, profile, ct);
        if (problems.Count > 0)
        {
            return Outcome<ProfileView>.Invalid(problems);
        }

        var (before, oldName, wasDefault) = (profile.Granted(), profile.Name, profile.IsDefault);
        profile.Update(data, by, clock.Now);
        await ClearOtherDefaultsAsync(profile, by, ct);
        var detail = string.Join(' ', new[]
        {
            oldName != profile.Name ? $"name: {oldName} → {profile.Name}" : null,
            Diff(before, profile.Granted()),
            wasDefault != profile.IsDefault ? (profile.IsDefault ? "(default)" : "(no longer default)") : null,
        }.Where(s => !string.IsNullOrEmpty(s)));
        db.Changes.Add(AccessChange.Record(AccessChangeKind.ProfileChanged, by, clock.Now, profile.Id, profile.Name, detail: detail));
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Outcome<ProfileView>.Conflict();
        }

        return Outcome<ProfileView>.Ok(ProfileView.From(profile, await db.UserProfiles.CountAsync(u => u.ProfileId == id, ct)));
    }

    public async Task<Outcome<ProfileView>> DeleteAsync(Guid id, int? version, string by, CancellationToken ct)
    {
        var profile = await db.Profiles.Include(p => p.Permissions).FirstOrDefaultAsync(p => p.Id == id, ct);
        if (profile is null)
        {
            return Outcome<ProfileView>.Missing();
        }

        if (version is null)
        {
            return Outcome<ProfileView>.Invalid("version", "required", "Send the version read, so a changed profile isn't deleted unseen.");
        }

        if (profile.Version != version)
        {
            return Outcome<ProfileView>.Conflict();
        }

        if (profile.Locked)
        {
            return Outcome<ProfileView>.Invalid("id", "profile-locked", "The Administrator profile can't be deleted.");
        }

        var holders = await db.UserProfiles.CountAsync(u => u.ProfileId == id, ct);
        if (holders > 0)
        {
            return Outcome<ProfileView>.Invalid("id", "profile-in-use", $"{holders} user(s) hold this profile. Take it away from them first.");
        }

        var view = ProfileView.From(profile, 0);
        db.Profiles.Remove(profile);
        db.Changes.Add(AccessChange.Record(AccessChangeKind.ProfileDeleted, by, clock.Now, profile.Id, profile.Name, detail: Diff(profile.Granted(), new HashSet<string>())));
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Outcome<ProfileView>.Conflict();
        }

        return Outcome<ProfileView>.Ok(view);
    }

    /// <summary>The change history, newest first.</summary>
    public async Task<AccessChangePage> ChangesAsync(int page, int pageSize, CancellationToken ct)
    {
        page = Math.Max(page, 1);
        pageSize = Math.Clamp(pageSize, 1, 200);
        var total = await db.Changes.CountAsync(ct);
        var items = await db.Changes.AsNoTracking().OrderByDescending(c => c.OccurredAt).ThenByDescending(c => c.Id)
            .Skip((page - 1) * pageSize).Take(pageSize)
            .Select(c => new AccessChangeView(c.Id, c.OccurredAt, c.ChangedBy, c.Kind, c.ProfileId, c.ProfileName, c.Login, c.Detail))
            .ToListAsync(ct);
        return new AccessChangePage(items, total, page, pageSize);
    }

    /// <summary>A Tenant has at most one default Profile: the one just saved as default wins.</summary>
    private async Task ClearOtherDefaultsAsync(Profile profile, string by, CancellationToken ct)
    {
        if (!profile.IsDefault)
        {
            return;
        }

        foreach (var other in await db.Profiles.Where(p => p.IsDefault && p.Id != profile.Id).ToListAsync(ct))
        {
            other.ClearDefault(by, clock.Now);
            db.Changes.Add(AccessChange.Record(AccessChangeKind.ProfileChanged, by, clock.Now, other.Id, other.Name, detail: "(no longer default)"));
        }
    }

    private async Task<List<FieldProblem>> ValidateAsync(ProfileData data, Profile? existing, CancellationToken ct)
    {
        var problems = new List<FieldProblem>();
        var name = data.Name?.Trim() ?? "";
        if (name.Length == 0)
        {
            problems.Add(new("name", "required", "The name is required."));
        }
        else if (name.Length > Profile.NameMaxLength)
        {
            problems.Add(new("name", "too-long", $"At most {Profile.NameMaxLength} characters."));
        }
        else
        {
            var upper = name.ToUpperInvariant();
            var exceptId = existing?.Id ?? Guid.Empty;
            if (await db.Profiles.AnyAsync(p => p.Id != exceptId && p.Name.ToUpper() == upper, ct))
            {
                problems.Add(new("name", "duplicate-name", "Another profile already has this name."));
            }
        }

        if (data.Description?.Trim().Length > Profile.DescriptionMaxLength)
        {
            problems.Add(new("description", "too-long", $"At most {Profile.DescriptionMaxLength} characters."));
        }

        foreach (var unknown in (data.Permissions ?? []).Where(p => !Permissions.IsKnown(p)).Distinct())
        {
            problems.Add(new("permissions", "unknown-permission", $"Unknown permission '{unknown}'."));
        }

        return problems;
    }

    /// <summary>"+a +b -c": what a change granted and took away.</summary>
    internal static string Diff(IReadOnlySet<string> before, IReadOnlySet<string> after) =>
        string.Join(' ', after.Except(before).Order(StringComparer.Ordinal).Select(p => "+" + p)
            .Concat(before.Except(after).Order(StringComparer.Ordinal).Select(p => "-" + p)));
}

public sealed record ProfileView(
    Guid Id, int Version, string Name, string? Description, string? BuiltInKey, bool IsDefault, bool AllPermissions, bool Locked,
    IReadOnlyList<string> Permissions, int Users, string UpdatedBy, DateTimeOffset UpdatedAt)
{
    public static ProfileView From(Profile p, int users) => new(
        p.Id, p.Version, p.Name, p.Description, p.BuiltInKey, p.IsDefault, p.AllPermissions, p.Locked,
        p.Granted().Order(StringComparer.Ordinal).ToList(), users, p.UpdatedBy, p.UpdatedAt);
}

public sealed record AccessChangeView(
    Guid Id, DateTimeOffset OccurredAt, string ChangedBy, AccessChangeKind Kind, Guid? ProfileId, string? ProfileName, string? Login, string? Detail);

public sealed record AccessChangePage(IReadOnlyList<AccessChangeView> Items, int Total, int Page, int PageSize);
