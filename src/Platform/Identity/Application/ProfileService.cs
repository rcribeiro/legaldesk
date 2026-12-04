using LegalDesk.Platform.Identity.Contracts;
using LegalDesk.Platform.Identity.Domain;
using LegalDesk.Platform.Identity.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Platform.Identity.Application;

/// <summary>Who changes access: their sign-in, and whether their Active Profile is the Administrator (ADR-0036 §6).</summary>
public sealed record AccessActor(string Login, bool IsAdministrator)
{
    public static AccessActor From(AccessSnapshot snapshot) => new(snapshot.Login, snapshot.ActsAsAdministrator);
}

/// <summary>
/// Profiles and their Permissions (ADR-0036), changed by Users whose Active Profile grants <c>profiles.manage</c>. Privileged
/// Profiles (the Administrator, or any granting <c>profiles.manage</c>) only by a User acting as Administrator.
/// </summary>
internal sealed class ProfileService(IdentityDbContext db, IdentityClock clock)
{
    private const string AdministratorOnly = "administrator-only";

    public async Task<IReadOnlyList<ProfileView>> ListAsync(CancellationToken ct)
    {
        var profiles = await db.Profiles.AsNoTracking().Include(p => p.Permissions).ToListAsync(ct);
        var holders = await db.UserProfiles.AsNoTracking().GroupBy(u => u.ProfileId).Select(g => new { g.Key, Count = g.Count() })
            .ToDictionaryAsync(g => g.Key, g => g.Count, ct);
        var implicitHolders = await ImplicitHoldersAsync(ct);
        return profiles.OrderBy(p => p.Name, StringComparer.InvariantCultureIgnoreCase).ThenBy(p => p.Id)
            .Select(p => ProfileView.From(p, holders.GetValueOrDefault(p.Id), p.IsDefault ? implicitHolders : 0)).ToList();
    }

    public async Task<ProfileView?> GetAsync(Guid id, CancellationToken ct)
    {
        var profile = await db.Profiles.AsNoTracking().Include(p => p.Permissions).FirstOrDefaultAsync(p => p.Id == id, ct);
        return profile is null ? null : await ViewAsync(profile, ct);
    }

    public async Task<Outcome<ProfileView>> CreateAsync(ProfileData data, AccessActor actor, CancellationToken ct)
    {
        var problems = await ValidateAsync(data, null, ct);
        if (problems.Count > 0)
        {
            return Outcome<ProfileView>.Invalid(problems);
        }

        if (!actor.IsAdministrator && data.Permissions.Contains(Permissions.ProfilesManage))
        {
            return Denied();
        }

        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        if (await ClearOtherDefaultsAsync(data, Guid.Empty, actor, ct) is { } refused)
        {
            return refused;
        }

        var profile = Profile.Create(data, actor.Login, clock.Now);
        db.Profiles.Add(profile);
        db.Changes.Add(AccessChange.Record(AccessChangeKind.ProfileCreated, actor.Login, clock.Now, profile.Id, profile.Name,
            detail: Diff(new HashSet<string>(), profile.Granted()) + (profile.IsDefault ? " (default)" : "")));
        if (!await TrySaveAsync(ct))
        {
            return Outcome<ProfileView>.Invalid("name", "duplicate-name", "Another profile already has this name."); // a concurrent save
        }

        await transaction.CommitAsync(ct);
        return Outcome<ProfileView>.Ok(await ViewAsync(profile, ct));
    }

    public async Task<Outcome<ProfileView>> UpdateAsync(Guid id, int version, ProfileData data, AccessActor actor, CancellationToken ct)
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
        if (profile.IsDefault && !data.IsDefault)
        {
            problems.Add(new("isDefault", "default-required", "Make another profile the default instead: Users without a profile need one."));
        }

        if (problems.Count > 0)
        {
            return Outcome<ProfileView>.Invalid(problems);
        }

        if (!actor.IsAdministrator && (profile.Privileged || data.Permissions.Contains(Permissions.ProfilesManage)))
        {
            return Denied();
        }

        var (before, oldName, wasDefault) = (profile.Granted(), profile.Name, profile.IsDefault);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        if (await ClearOtherDefaultsAsync(data, profile.Id, actor, ct) is { } refused)
        {
            return refused;
        }

        profile.Update(data, actor.Login, clock.Now);
        var detail = string.Join(' ', new[]
        {
            oldName != profile.Name ? $"name: {oldName} → {profile.Name}" : null,
            Diff(before, profile.Granted()),
            wasDefault != profile.IsDefault ? "(default)" : null,
        }.Where(s => !string.IsNullOrEmpty(s)));
        db.Changes.Add(AccessChange.Record(AccessChangeKind.ProfileChanged, actor.Login, clock.Now, profile.Id, profile.Name, detail: detail));
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Outcome<ProfileView>.Conflict();
        }
        catch (DbUpdateException)
        {
            return Outcome<ProfileView>.Invalid("name", "duplicate-name", "Another profile already has this name.");
        }

        await transaction.CommitAsync(ct);
        return Outcome<ProfileView>.Ok(await ViewAsync(profile, ct));
    }

    public async Task<Outcome<ProfileView>> DeleteAsync(Guid id, int? version, AccessActor actor, CancellationToken ct)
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

        if (profile.IsDefault)
        {
            return Outcome<ProfileView>.Invalid("id", "profile-is-default", "Users without a profile use this one. Make another profile the default first.");
        }

        if (!actor.IsAdministrator && profile.Privileged)
        {
            return Denied();
        }

        var holders = await db.UserProfiles.CountAsync(u => u.ProfileId == id, ct);
        if (holders > 0)
        {
            return InUse(holders);
        }

        var view = ProfileView.From(profile, 0, 0);
        db.Profiles.Remove(profile);
        db.Changes.Add(AccessChange.Record(AccessChangeKind.ProfileDeleted, actor.Login, clock.Now, profile.Id, profile.Name, detail: Diff(profile.Granted(), new HashSet<string>())));
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Outcome<ProfileView>.Conflict();
        }
        catch (DbUpdateException)
        {
            return InUse(1); // assigned to someone meanwhile: the foreign key refused
        }

        return Outcome<ProfileView>.Ok(view);
    }

    /// <summary>
    /// The change history, newest first, a keyset page at a time (ADR-0048: never OFFSET; the history only grows):
    /// <paramref name="after"/> is the page before's <see cref="AccessChangePage.Next"/>. Null when the cursor isn't one.
    /// </summary>
    public async Task<AccessChangePage?> ChangesAsync(string? after, int pageSize, CancellationToken ct, bool count = true)
    {
        pageSize = Math.Clamp(pageSize, 1, 200);
        var query = db.Changes.AsNoTracking();
        if (after is not null)
        {
            if (AccessChangeCursor.Parse(after) is not { } c)
            {
                return null;
            }

            query = c.Before(query);
        }

        int? total = count ? await db.Changes.CountAsync(ct) : null; // on the first page: the next ones keep it
        var rows = await query.OrderByDescending(c => c.OccurredAt).ThenByDescending(c => c.Id).Take(pageSize + 1)
            .Select(c => new AccessChangeView(c.Id, c.OccurredAt, c.ChangedBy, c.Kind, c.ProfileId, c.ProfileName, c.Login, c.Detail, c.Source))
            .ToListAsync(ct);
        var items = rows.Take(pageSize).ToList();
        return new AccessChangePage(items, total, rows.Count > pageSize ? new AccessChangeCursor(items[^1].OccurredAt, items[^1].Id).ToString() : null, pageSize);
    }

    private static Outcome<ProfileView> Denied() =>
        Outcome<ProfileView>.Denied("permissions", AdministratorOnly, "Only a User acting as Administrator may change profiles that manage profiles.");

    private static Outcome<ProfileView> InUse(int holders) =>
        Outcome<ProfileView>.Invalid("id", "profile-in-use", $"{holders} user(s) hold this profile. Take it away from them first.");

    private async Task<bool> TrySaveAsync(CancellationToken ct)
    {
        try
        {
            await db.SaveChangesAsync(ct);
            return true;
        }
        catch (DbUpdateException)
        {
            return false;
        }
    }

    /// <summary>Users seen by the Tenant who hold no Profile: they act with the default one.</summary>
    private Task<int> ImplicitHoldersAsync(CancellationToken ct) => db.Users.CountAsync(u => !u.Profiles.Any() && !u.SignInAdministrator, ct);

    private async Task<ProfileView> ViewAsync(Profile profile, CancellationToken ct) =>
        ProfileView.From(profile, await db.UserProfiles.CountAsync(u => u.ProfileId == profile.Id, ct), profile.IsDefault ? await ImplicitHoldersAsync(ct) : 0);

    /// <summary>
    /// A Tenant has at most one default Profile (a unique index): when <paramref name="data"/> makes a Profile the default,
    /// the old default is cleared and saved first, inside the caller's transaction, so the index never sees two. Taking the
    /// default from a privileged Profile needs an Administrator, like giving it to one.
    /// </summary>
    private async Task<Outcome<ProfileView>?> ClearOtherDefaultsAsync(ProfileData data, Guid exceptId, AccessActor actor, CancellationToken ct)
    {
        if (!data.IsDefault)
        {
            return null;
        }

        var others = await db.Profiles.Include(p => p.Permissions).Where(p => p.DefaultSlot != null && p.Id != exceptId).ToListAsync(ct);
        if (others.Count == 0)
        {
            return null;
        }

        if (!actor.IsAdministrator && others.Any(o => o.Privileged))
        {
            return Denied();
        }

        foreach (var other in others)
        {
            other.ClearDefault(actor.Login, clock.Now);
            db.Changes.Add(AccessChange.Record(AccessChangeKind.ProfileChanged, actor.Login, clock.Now, other.Id, other.Name, detail: "(no longer default)"));
        }

        try
        {
            await db.SaveChangesAsync(ct);
            return null;
        }
        catch (DbUpdateException)
        {
            return Outcome<ProfileView>.Conflict(); // the default changed meanwhile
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
            var key = Profile.KeyOf(name);
            var exceptId = existing?.Id ?? Guid.Empty;
            if (await db.Profiles.AnyAsync(p => p.Id != exceptId && p.NameKey == key, ct))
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

/// <remarks><see cref="ImplicitUsers"/>: on the default Profile, the Users who hold no Profile and so act with it.</remarks>
public sealed record ProfileView(
    Guid Id, int Version, string Name, string? Description, string? BuiltInKey, bool IsDefault, bool AllPermissions, bool Locked,
    IReadOnlyList<string> Permissions, int Users, int ImplicitUsers, string UpdatedBy, DateTimeOffset UpdatedAt)
{
    public static ProfileView From(Profile p, int users, int implicitUsers) => new(
        p.Id, p.Version, p.Name, p.Description, p.BuiltInKey, p.IsDefault, p.AllPermissions, p.Locked,
        p.Granted().Order(StringComparer.Ordinal).ToList(), users, implicitUsers, p.UpdatedBy, p.UpdatedAt);
}

/// <remarks><see cref="Source"/>: why, when not a hand edit, e.g. <c>workflow-template:small-firm@1</c> (ADR-0059 §2).</remarks>
public sealed record AccessChangeView(
    Guid Id, DateTimeOffset OccurredAt, string ChangedBy, AccessChangeKind Kind, Guid? ProfileId, string? ProfileName, string? Login, string? Detail,
    string? Source = null);

/// <summary>
/// A page of the access change history: <paramref name="Next"/> is the cursor of the next page (<c>after=</c>), null on the last one;
/// the total comes with the first page only.
/// </summary>
public sealed record AccessChangePage(IReadOnlyList<AccessChangeView> Items, int? Total, string? Next, int PageSize);

/// <summary>The last row of an access history page, as <c>ticks_id</c>: the next page starts after it (newest first).</summary>
internal readonly record struct AccessChangeCursor(DateTimeOffset At, Guid Id)
{
    public override string ToString() => $"{At.UtcTicks}_{Id:N}";

    /// <summary>
    /// The changes after this one, newest first: the leading bound (<c>occurred_at &lt;= @at</c>, one parameter, no OR) starts the
    /// index range on <c>(occurred_at, id)</c>, so a deep page reads only its own rows; the OR then drops the same-instant rows
    /// already shown.
    /// </summary>
    public IQueryable<AccessChange> Before(IQueryable<AccessChange> query)
    {
        var (at, id) = (At, Id);
        return query.Where(x => x.OccurredAt <= at && (x.OccurredAt < at || (x.OccurredAt == at && x.Id.CompareTo(id) < 0)));
    }

    public static AccessChangeCursor? Parse(string text) =>
        text.Split('_') is [var ticks, var id] && long.TryParse(ticks, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var t)
            && t >= DateTimeOffset.MinValue.UtcTicks && t <= DateTimeOffset.MaxValue.UtcTicks && Guid.TryParseExact(id, "N", out var g)
            ? new AccessChangeCursor(new DateTimeOffset(t, TimeSpan.Zero), g)
            : null;
}
