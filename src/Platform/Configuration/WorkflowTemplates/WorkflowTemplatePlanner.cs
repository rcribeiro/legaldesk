using System.Text.Json;
using System.Text.Json.Serialization;
using LegalDesk.Platform.Configuration.Contracts;
using LegalDesk.Platform.Identity.Contracts;

namespace LegalDesk.Platform.Configuration.WorkflowTemplates;

/// <summary>What an item does: grant or take away a Permission on a built-in Profile, or change a Setting.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<PreviewItemKind>))]
public enum PreviewItemKind
{
    Grant,
    Revoke,
    Setting,
}

/// <summary>Why an item is a firm adjustment (<i>ajuste do escritório</i>, ADR-0059 §3).</summary>
[JsonConverter(typeof(JsonStringEnumConverter<CustomReason>))]
public enum CustomReason
{
    /// <summary>Changed by hand since the platform last set it.</summary>
    Changed,

    /// <summary>Carried over from the legacy system by the Pre-load (<i>valor do sistema anterior</i>).</summary>
    Preload,

    /// <summary>Set by an answer of the interview (<i>respostas do assistente</i>).</summary>
    Interview,
}

/// <summary>
/// A firm adjustment: <paramref name="ChangedAt"/> and <paramref name="ChangedBy"/> come from the Profile's or Setting's latest history row,
/// for display only.
/// </summary>
public sealed record CustomChange(CustomReason Reason, DateTimeOffset? ChangedAt, string? ChangedBy);

/// <summary>
/// One change a template would make (docs/specs/workflow-templates.md §3.5). <paramref name="Requires"/>: items that must be applied with
/// this one (view follows edit), so the dialog ticks them together. <paramref name="Disabled"/>: why it can't be applied by this User.
/// </summary>
public sealed record PreviewItem(
    string Id, PreviewItemKind Kind, PreviewProfile? Profile, string? Permission, string? Setting, JsonElement Current, JsonElement Target,
    CustomChange? Custom, bool Selected, string? Disabled, IReadOnlyList<string> Requires);

/// <summary>A built-in Profile as the Tenant has it now: its current name (it may have been renamed) and its key.</summary>
public sealed record PreviewProfile(Guid Id, string BuiltInKey, string Name);

/// <summary>Something the Tenant Admin should know: a built-in Profile the firm deleted, or a billing step no built-in Profile can do.</summary>
public sealed record PreviewNotice(string Code, string? BuiltInKey = null, string? Step = null);

/// <summary>The versions a preview read; the apply sends them back and is refused with 409 <c>stale</c> if any moved.</summary>
public sealed record PreviewVersions(long AccessGeneration, IReadOnlyDictionary<Guid, int> ProfileVersions, int ConfigurationVersion);

public sealed record WorkflowTemplatePreview(
    string TemplateKey, int TemplateVersion, IReadOnlyList<PreviewItem> Items, IReadOnlyList<PreviewNotice> Notices, PreviewVersions Versions);

/// <summary>A recorded baseline value and its origin.</summary>
public sealed record Baseline(string Value, BaselineOrigin Origin);

/// <summary>Everything a preview depends on, read once (≤ 20 Profiles, ≤ 3,000 baselines).</summary>
public sealed record PlannerInput(
    BuiltInProfileGrants Profiles,
    TenantSettingValues Settings,
    IReadOnlyDictionary<string, TenantSettingDefinition> SettingDefinitions,
    IReadOnlyDictionary<(string Subject, string Item), Baseline> Baselines,
    IReadOnlyDictionary<string, (DateTimeOffset At, string By)> SettingLastChanges,
    bool FromInterview = false);

/// <summary>
/// Compares a template with the Tenant's current state (ADR-0059 §2-§3; docs/specs/workflow-templates.md §3.5-§3.6). Pure: a function
/// of the template files and the state read, so the preview and the apply always agree.
/// </summary>
public static class WorkflowTemplatePlanner
{
    /// <summary>The billing steps someone other than the Administrator must be able to do, and a Permission that does each.</summary>
    private static readonly (string Step, string[] AnyOf)[] FlowSteps =
    [
        ("generate", [Permissions.PrebillBatchesRun]),
        ("review", [Permissions.PrebillsReviewOwn, Permissions.PrebillsReviewEdit]),
        ("forward", [Permissions.PrebillsForward]),
        ("issue-drafts", [Permissions.DraftInvoicesIssue]),
        ("issue-invoices", [Permissions.InvoicesIssue]),
    ];

    public static WorkflowTemplatePreview Preview(WorkflowTemplate template, WorkflowTemplate centralized, PlannerInput input)
    {
        var items = new List<PreviewItem>();
        var notices = new List<PreviewNotice>();
        var present = input.Profiles.Profiles.ToDictionary(p => p.BuiltInKey, StringComparer.Ordinal);
        foreach (var key in template.Grants.Keys.Where(k => !present.ContainsKey(k)).Order(StringComparer.Ordinal))
        {
            notices.Add(new("built-in-deleted", BuiltInKey: key));
        }

        foreach (var profile in input.Profiles.Profiles.Where(p => template.Grants.ContainsKey(p.BuiltInKey)))
        {
            var profileItems = new List<PreviewItem>();
            var disabled = profile.ChangeableByActor ? null : "administrator-only";
            var view = new PreviewProfile(profile.Id, profile.BuiltInKey, profile.Name);
            foreach (var permission in template.Scope.Order(StringComparer.Ordinal))
            {
                var current = profile.Granted.Contains(permission);
                var target = template.Has(profile.BuiltInKey, permission);
                if (current == target)
                {
                    continue;
                }

                var central = centralized.Scope.Contains(permission) ? centralized.Has(profile.BuiltInKey, permission) : current;
                var reason = CustomOf(input, profile.BuiltInKey, permission, WorkflowTemplateBaseline.Grant(current), WorkflowTemplateBaseline.Grant(central));
                profileItems.Add(new(
                    ItemId(target ? PreviewItemKind.Grant : PreviewItemKind.Revoke, profile.BuiltInKey, permission),
                    target ? PreviewItemKind.Grant : PreviewItemKind.Revoke, view, permission, null,
                    Json(current), Json(target),
                    reason is { } r ? new CustomChange(r, profile.LastChangedAt, profile.LastChangedBy) : null,
                    Selected: reason is null && disabled is null, disabled, []));
            }

            items.AddRange(Pair(profile, profileItems));
        }

        foreach (var (key, target) in template.Settings.OrderBy(s => s.Key, StringComparer.Ordinal))
        {
            if (!input.SettingDefinitions.TryGetValue(key, out var definition))
            {
                continue; // a Setting the release removed: nothing to apply
            }

            var current = input.Settings.All.TryGetValue(key, out var value) ? value : TenantSettingValues.ToJson(definition.Default);
            if (current.GetRawText() == target.GetRawText())
            {
                continue;
            }

            var reason = CustomOf(input, WorkflowTemplateBaseline.SettingsSubject, key, current.GetRawText(), TenantSettingValues.ToJson(definition.Default).GetRawText());
            var last = input.SettingLastChanges.TryGetValue(key, out var l) ? l : default;
            items.Add(new(ItemId(PreviewItemKind.Setting, null, key), PreviewItemKind.Setting, null, null, key, current.Clone(), target.Clone(),
                reason is { } r ? new CustomChange(r, last == default ? null : last.At, last.By) : null, reason is null, null, []));
        }

        notices.AddRange(FlowNotices(input.Profiles.Profiles, items));
        var versions = new PreviewVersions(
            input.Profiles.AccessGeneration, input.Profiles.Profiles.ToDictionary(p => p.Id, p => p.Version), input.Settings.Version);
        return new(template.Key, template.Version, items, notices, versions);
    }

    public static string ItemId(PreviewItemKind kind, string? builtInKey, string key) => kind switch
    {
        PreviewItemKind.Setting => $"setting:{key}",
        _ => $"{(kind == PreviewItemKind.Grant ? "grant" : "revoke")}:{builtInKey}:{key}",
    };

    /// <summary>
    /// Whether an item is a firm adjustment (ADR-0059 §3): its baseline came from the Pre-load, or from the interview while a plain
    /// template is applied, or its current value differs from the baseline. With no row, the baseline is Faturamento centralizado's grant
    /// (what the migrations grant) or the Setting's default.
    /// </summary>
    private static CustomReason? CustomOf(PlannerInput input, string subject, string item, string current, string defaultBaseline)
    {
        if (!input.Baselines.TryGetValue((subject, item), out var baseline))
        {
            return current == defaultBaseline ? null : CustomReason.Changed;
        }

        return baseline.Origin switch
        {
            BaselineOrigin.Preload => CustomReason.Preload,
            BaselineOrigin.Interview when !input.FromInterview => CustomReason.Interview,
            _ => current == baseline.Value ? null : CustomReason.Changed,
        };
    }

    /// <summary>
    /// View follows edit: taking away a view needs the Profile's edits that need it taken away too; granting an edit needs its view granted
    /// too. Such items require each other, and an item is unticked by default when anything it requires is.
    /// </summary>
    private static List<PreviewItem> Pair(BuiltInProfileState profile, List<PreviewItem> items)
    {
        var byId = items.ToDictionary(i => i.Id, StringComparer.Ordinal);
        var paired = items.Select(item =>
        {
            var requires = new List<string>();
            if (item.Kind == PreviewItemKind.Revoke)
            {
                requires.AddRange(ViewFollowsEdit.ViewOf.Where(p => p.Value == item.Permission && profile.Granted.Contains(p.Key))
                    .Select(p => ItemId(PreviewItemKind.Revoke, profile.BuiltInKey, p.Key)).Where(byId.ContainsKey));
            }
            else if (ViewFollowsEdit.ViewOf.TryGetValue(item.Permission!, out var view) && !profile.Granted.Contains(view))
            {
                var grantView = ItemId(PreviewItemKind.Grant, profile.BuiltInKey, view);
                if (byId.ContainsKey(grantView))
                {
                    requires.Add(grantView);
                }
            }

            return item with { Requires = requires.Order(StringComparer.Ordinal).ToList() };
        }).ToList();

        // Untick, to a fixed point, whatever requires an unticked item (≤ 150 items per Profile).
        var selected = paired.Where(i => i.Selected).Select(i => i.Id).ToHashSet(StringComparer.Ordinal);
        bool changed;
        do
        {
            changed = false;
            foreach (var item in paired.Where(i => selected.Contains(i.Id) && i.Requires.Any(r => !selected.Contains(r))))
            {
                selected.Remove(item.Id);
                changed = true;
            }
        }
        while (changed);

        return paired.Select(i => i with { Selected = selected.Contains(i.Id) }).ToList();
    }

    /// <summary>The billing steps no built-in Profile (the Administrator apart) could do after the default selection.</summary>
    private static IEnumerable<PreviewNotice> FlowNotices(IReadOnlyList<BuiltInProfileState> profiles, List<PreviewItem> items)
    {
        var after = profiles.Select(p =>
        {
            var granted = p.Granted.ToHashSet(StringComparer.Ordinal);
            foreach (var item in items.Where(i => i.Selected && i.Profile?.Id == p.Id))
            {
                if (item.Kind == PreviewItemKind.Grant)
                {
                    granted.Add(item.Permission!);
                }
                else
                {
                    granted.Remove(item.Permission!);
                }
            }

            return granted;
        }).ToList();
        var shipped = Permissions.All.Select(p => p.Key).ToHashSet(StringComparer.Ordinal);
        return FlowSteps
            .Where(s => s.AnyOf.Any(shipped.Contains) && !after.Any(g => s.AnyOf.Any(g.Contains)))
            .Select(s => new PreviewNotice("nobody-can", Step: s.Step));
    }

    private static JsonElement Json(bool value) => JsonSerializer.SerializeToElement(value);
}
