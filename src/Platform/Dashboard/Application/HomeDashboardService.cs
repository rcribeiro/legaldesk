using LegalDesk.Platform.Dashboard.Domain;
using LegalDesk.Platform.Dashboard.Infrastructure;
using LegalDesk.Platform.Identity.Contracts;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Platform.Dashboard.Application;

/// <summary>
/// The session User's Home Dashboard for their Active Profile (ADR-0040 §4). Every method takes the User and Profile from the
/// <see cref="AccessSnapshot"/> of the session only: no endpoint names a User, Profile or Professional.
/// </summary>
internal sealed class HomeDashboardService(DashboardDbContext db, WidgetCatalogue catalogue, TimeProvider time)
{
    /// <summary>At most this many Widgets on one Home Dashboard (docs/specs/home-dashboard.md §7.7).</summary>
    public const int MaxWidgets = 24;

    public async Task<LayoutView> GetAsync(AccessSnapshot access, CancellationToken ct)
    {
        var offered = await catalogue.OfferedKeysAsync(access, ct);
        var stored = await FindAsync(access, ct);
        if (stored is null)
        {
            return new LayoutView(ProfileOf(access), 0, true, ProfileDefaults.For(access.ActiveProfile, offered));
        }

        // Widgets the Profile no longer sees stay stored, hidden, and come back with the Permission.
        return new LayoutView(ProfileOf(access), stored.Version, false, stored.Widgets.Where(w => offered.Contains(w.Key)).Take(MaxWidgets).ToList());
    }

    public async Task<LayoutOutcome> SaveAsync(AccessSnapshot access, int version, IReadOnlyList<LayoutWidget>? widgets, CancellationToken ct)
    {
        if (access.ActiveProfile is not { } profile)
        {
            return LayoutOutcome.Invalid(new LayoutProblem("profile", "no-active-profile", "You hold no Profile, so there is no Home Dashboard to save."));
        }

        widgets ??= [];
        var offered = await catalogue.OfferedKeysAsync(access, ct);
        var problems = new List<LayoutProblem>();
        if (widgets.Count > MaxWidgets)
        {
            problems.Add(new("widgets", "too-many-widgets", $"A Home Dashboard holds at most {MaxWidgets} widgets."));
        }

        var seen = new HashSet<string>(StringComparer.Ordinal);
        var valid = new List<LayoutWidget>();
        for (var i = 0; i < widgets.Count; i++)
        {
            var w = widgets[i];
            var path = $"widgets[{i}]";
            if (w?.Key is null || !catalogue.All.TryGetValue(w.Key, out var definition) || !offered.Contains(w.Key))
            {
                problems.Add(new(path, "widget-not-available", "This widget isn't available to your profile."));
                continue;
            }

            if (!seen.Add(w.Key))
            {
                problems.Add(new(path, "duplicate-widget", "This widget is already on the Home Dashboard."));
                continue;
            }

            if (!definition.Sizes.Contains(w.Size))
            {
                problems.Add(new($"{path}.size", "invalid-size", "This widget doesn't come in that size."));
                continue;
            }

            if (WidgetSettings.ForLayout(definition, w.Settings) is not { } settings)
            {
                problems.Add(new($"{path}.settings", "invalid-setting", "One of this widget's settings is unknown or has a value it doesn't accept."));
                continue;
            }

            valid.Add(new LayoutWidget(w.Key, w.Size, settings.Count > 0 ? settings : null));
        }

        if (problems.Count > 0)
        {
            return LayoutOutcome.Invalid([.. problems]);
        }

        var stored = await FindAsync(access, ct, tracked: true);
        var now = time.GetUtcNow();
        if ((stored?.Version ?? 0) != version)
        {
            return LayoutOutcome.Stale;
        }

        // Hidden Widgets stay stored, so they count towards the limit too.
        var merged = stored is null ? valid : KeepHidden(stored.Widgets, valid, offered);
        if (merged.Count > MaxWidgets)
        {
            return LayoutOutcome.Invalid(new LayoutProblem("widgets", "too-many-widgets",
                $"A Home Dashboard holds at most {MaxWidgets} widgets, counting the ones your profile can't see now."));
        }

        try
        {
            if (stored is null)
            {
                db.Layouts.Add(HomeDashboardLayout.Create(access.Login, profile.Id, valid, now));
            }
            else
            {
                stored.Replace(merged, now);
            }

            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            // Another tab saved first (a concurrency token mismatch, or the unique (user, profile) row created meanwhile).
            return LayoutOutcome.Stale;
        }

        return LayoutOutcome.Ok(await GetAsync(access, ct));
    }

    /// <summary>Back to the Active Profile's default: the stored arrangement is removed.</summary>
    public async Task<LayoutView> ResetAsync(AccessSnapshot access, CancellationToken ct)
    {
        if (await FindAsync(access, ct, tracked: true) is { } stored)
        {
            db.Layouts.Remove(stored);
            await db.SaveChangesAsync(ct);
        }

        return await GetAsync(access, ct);
    }

    /// <summary>
    /// The saved Widgets with the hidden ones (stored, not offered now) put back where they were, so a Widget whose Permission
    /// returns reappears in the same position (docs/specs/home-dashboard.md, Example 10).
    /// </summary>
    internal static List<LayoutWidget> KeepHidden(IReadOnlyList<LayoutWidget> stored, IReadOnlyList<LayoutWidget> saved, ISet<string> offered)
    {
        var result = saved.ToList();
        for (var i = 0; i < stored.Count; i++)
        {
            var w = stored[i];
            if (!offered.Contains(w.Key) && result.All(r => r.Key != w.Key))
            {
                result.Insert(Math.Min(i, result.Count), w);
            }
        }

        return result;
    }

    private async Task<HomeDashboardLayout?> FindAsync(AccessSnapshot access, CancellationToken ct, bool tracked = false)
    {
        if (access.ActiveProfile is not { } profile)
        {
            return null;
        }

        var layouts = tracked ? db.Layouts : db.Layouts.AsNoTracking();
        return await layouts.FirstOrDefaultAsync(l => l.UserLogin == access.Login && l.ProfileId == profile.Id, ct);
    }

    private static ProfileView? ProfileOf(AccessSnapshot access) =>
        access.ActiveProfile is { } p ? new ProfileView(p.Id, p.Name, p.BuiltInKey) : null;
}

internal sealed record ProfileView(Guid Id, string Name, string? BuiltInKey);

/// <summary>What <c>GET /api/dashboard</c> returns: version 0 and <see cref="IsDefault"/> when nothing is stored.</summary>
internal sealed record LayoutView(ProfileView? Profile, int Version, bool IsDefault, IReadOnlyList<LayoutWidget> Widgets);

internal sealed record LayoutProblem(string Path, string Code, string Message);

internal sealed record LayoutOutcome(LayoutView? Value, IReadOnlyList<LayoutProblem> Problems, bool IsStale)
{
    public static LayoutOutcome Stale { get; } = new(null, [], true);

    public static LayoutOutcome Ok(LayoutView view) => new(view, [], false);

    public static LayoutOutcome Invalid(params LayoutProblem[] problems) => new(null, problems, false);
}
