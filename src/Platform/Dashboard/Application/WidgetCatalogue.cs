using LegalDesk.Platform.Dashboard.Contracts;
using LegalDesk.Platform.Identity.Contracts;

namespace LegalDesk.Platform.Dashboard.Application;

/// <summary>
/// The Widget Catalogue (glossary): the built-in Widgets the User's Active Profile may use now (ADR-0040 §3). A Widget is
/// offered when the Profile satisfies every Dataset it reads, holds its extra Permissions, and the module agrees
/// (<see cref="IWidgetDefinition.IsOfferedAsync"/>). Resolved once per scope (request).
/// </summary>
internal sealed class WidgetCatalogue(IEnumerable<IWidgetDefinition> widgets, IEnumerable<IDataset> datasets)
{
    private readonly Dictionary<string, IWidgetDefinition> _widgets = widgets.ToDictionary(w => w.Key, StringComparer.Ordinal);
    private readonly Dictionary<string, IDataset> _datasets = datasets.ToDictionary(d => d.Key, StringComparer.Ordinal);
    private (AccessSnapshot Access, IReadOnlyList<IWidgetDefinition> Offered)? _resolved;

    public IReadOnlyDictionary<string, IWidgetDefinition> All => _widgets;

    public IDataset? Dataset(string key) => _datasets.GetValueOrDefault(key);

    /// <summary>True when the Active Profile grants at least one of the Dataset's Permissions.</summary>
    public static bool MayUse(IDataset dataset, AccessSnapshot access) => dataset.PermissionsAnyOf.Any(access.Has);

    /// <summary>The Widgets offered to <paramref name="access"/>, in a stable order (area, then key).</summary>
    public async Task<IReadOnlyList<IWidgetDefinition>> OfferedAsync(AccessSnapshot access, CancellationToken ct)
    {
        if (_resolved is { } resolved && ReferenceEquals(resolved.Access, access))
        {
            return resolved.Offered;
        }

        var offered = new List<IWidgetDefinition>();
        foreach (var widget in _widgets.Values.OrderBy(w => w.Area).ThenBy(w => w.Key, StringComparer.Ordinal))
        {
            if (access.ActiveProfile is null)
            {
                break;
            }

            var datasetsOk = widget.Datasets.All(key => _datasets.TryGetValue(key, out var d) && MayUse(d, access));
            if (datasetsOk && widget.ExtraPermissions.All(access.Has) && await widget.IsOfferedAsync(access, ct))
            {
                offered.Add(widget);
            }
        }

        _resolved = (access, offered);
        return offered;
    }

    public async Task<ISet<string>> OfferedKeysAsync(AccessSnapshot access, CancellationToken ct) =>
        (await OfferedAsync(access, ct)).Select(w => w.Key).ToHashSet(StringComparer.Ordinal);
}

/// <summary>Validates a Widget's settings against what it declares; fills in the defaults.</summary>
internal static class WidgetSettings
{
    /// <summary>Display-only setting every Widget accepts: a chart or its table ("Ver como tabela"). Never reaches the data.</summary>
    public const string View = "view";

    public static readonly WidgetSetting ViewSetting = new(View, ["chart", "table"], "chart");

    /// <summary>The settings as stored in a layout (display settings included), or null if any is unknown or out of range.</summary>
    public static IReadOnlyDictionary<string, string>? ForLayout(IWidgetDefinition widget, IReadOnlyDictionary<string, string>? given)
    {
        var all = widget.Settings.Append(ViewSetting).ToList();
        var result = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (var (name, value) in given ?? new Dictionary<string, string>())
        {
            var setting = all.FirstOrDefault(s => s.Name == name);
            if (setting is null || !setting.Values.Contains(value, StringComparer.Ordinal))
            {
                return null;
            }

            result[name] = value;
        }

        return result;
    }

    /// <summary>The settings a run uses: every declared one, with its default when not given; display settings dropped.</summary>
    public static IReadOnlyDictionary<string, string>? ForRun(IWidgetDefinition widget, IReadOnlyDictionary<string, string>? given)
    {
        if (ForLayout(widget, given) is not { } valid)
        {
            return null;
        }

        return widget.Settings.ToDictionary(s => s.Name, s => valid.TryGetValue(s.Name, out var v) ? v : s.Default, StringComparer.Ordinal);
    }

    /// <summary>A stable text form of the run settings, for cache keys.</summary>
    public static string Canonical(IReadOnlyDictionary<string, string> settings) =>
        string.Join('&', settings.OrderBy(s => s.Key, StringComparer.Ordinal).Select(s => $"{s.Key}={s.Value}"));
}
