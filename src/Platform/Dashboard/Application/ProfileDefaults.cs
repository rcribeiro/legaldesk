using LegalDesk.Platform.Dashboard.Contracts;
using LegalDesk.Platform.Dashboard.Domain;
using LegalDesk.Platform.Identity.Contracts;

namespace LegalDesk.Platform.Dashboard.Application;

/// <summary>
/// Each built-in Profile's default Home Dashboard (docs/specs/home-dashboard.md §5), by the Profile's <c>built_in_key</c>, so a
/// renamed built-in Profile keeps it. A default lists only the Widgets the Profile can still see: a Widget whose Permission
/// the Tenant removed, or that no module registers yet, is skipped, never shown broken. A Profile the Tenant created has no
/// default until Tenant Admin › Área de trabalho padrão exists (slice 2): its Users start from the empty state.
/// </summary>
internal static class ProfileDefaults
{
    private static readonly LayoutWidget[] Timekeeper =
    [
        new("time.my-hours-target", WidgetSize.S),
        new("time.missing-time", WidgetSize.S),
        new("time.my-hours-by-matter", WidgetSize.M),
    ];

    private static readonly Dictionary<string, LayoutWidget[]> ByBuiltInKey = new(StringComparer.Ordinal)
    {
        [BuiltInProfiles.Lawyer] = Timekeeper,
        [BuiltInProfiles.Paralegal] = Timekeeper,
        [BuiltInProfiles.Trainee] = Timekeeper,
        [BuiltInProfiles.Partner] =
        [
            new("time.my-hours-target", WidgetSize.S),
            new("time.my-hours-by-matter", WidgetSize.M),
            new("time.unbilled", WidgetSize.L),
        ],
        [BuiltInProfiles.BillingClerk] = [new("time.unbilled", WidgetSize.L)],
        [BuiltInProfiles.Administrator] =
        [
            new("admin.migration-status", WidgetSize.M),
            new("admin.data-issues", WidgetSize.M),
        ],
    };

    /// <summary>The default for the Active Profile, limited to the Widgets offered to it.</summary>
    public static IReadOnlyList<LayoutWidget> For(ProfileRef? profile, ISet<string> offered) =>
        profile?.BuiltInKey is { } key && ByBuiltInKey.TryGetValue(key, out var widgets)
            ? widgets.Where(w => offered.Contains(w.Key)).ToList()
            : [];
}
