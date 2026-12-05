using System.Diagnostics;
using System.Text.Json;
using LegalDesk.Platform.Configuration.Contracts;
using LegalDesk.Platform.Configuration.WorkflowTemplates;
using LegalDesk.Platform.Identity.Contracts;

namespace LegalDesk.Configuration.Tests;

/// <summary>
/// The preview and the firm-adjustment rule (ADR-0059 §2-§3; docs/specs/workflow-templates.md §3.5-§3.6, §4 property tests), on
/// synthetic Profile states. Pure: no database.
/// </summary>
public sealed class WorkflowTemplatePlannerTests
{
    private static readonly WorkflowTemplateCatalog Catalog = new(WorkflowTemplateCatalog.EmbeddedFiles());
    private static readonly WorkflowTemplate Centralized = Catalog.Centralized;
    private static readonly WorkflowTemplate Small = Catalog.Find(WorkflowTemplateCatalog.SmallFirm)!;

    private const string Hold = "billing.holdPrebillsUntilTimeReviewed";
    private const string DraftApproval = "billing.draftApprovalRequired";

    private static readonly Dictionary<string, TenantSettingDefinition> Definitions = new(StringComparer.Ordinal)
    {
        [Hold] = new(Hold, TenantSettingType.Boolean, false, TemplateEligible: true),
        [DraftApproval] = new(DraftApproval, TenantSettingType.Boolean, true, TemplateEligible: true),
    };

    /// <summary>A Tenant whose built-in Profiles hold exactly what <paramref name="template"/> grants (out-of-scope keys apart).</summary>
    private static List<BuiltInProfileState> StateOf(WorkflowTemplate template, bool changeable = true) =>
        template.Grants.Select((g, i) => new BuiltInProfileState(
            new Guid($"00000000-0000-7000-8000-{i + 1:D12}"), g.Key, g.Key, 3, g.Value.ToHashSet(StringComparer.Ordinal), changeable, null, null)).ToList();

    private static PlannerInput Input(
        IReadOnlyList<BuiltInProfileState> profiles, Dictionary<(string, string), Baseline>? baselines = null, Dictionary<string, object?>? settings = null,
        bool interview = false)
    {
        var values = Definitions.ToDictionary(d => d.Key, d => TenantSettingValues.ToJson(settings is not null && settings.TryGetValue(d.Key, out var v) ? v : d.Value.Default));
        return new(new BuiltInProfileGrants(profiles, 7), new TenantSettingValues(4, values), Definitions, baselines ?? [], new Dictionary<string, (DateTimeOffset, string)>(), interview);
    }

    /// <summary>What the Profiles hold after applying the selected items.</summary>
    private static List<BuiltInProfileState> Apply(IReadOnlyList<BuiltInProfileState> profiles, WorkflowTemplatePreview preview, Func<PreviewItem, bool>? pick = null) =>
        profiles.Select(p =>
        {
            var granted = p.Granted.ToHashSet(StringComparer.Ordinal);
            foreach (var item in preview.Items.Where(i => i.Profile?.Id == p.Id && (pick ?? (i => i.Selected))(i)))
            {
                _ = item.Kind == PreviewItemKind.Grant ? granted.Add(item.Permission!) : granted.Remove(item.Permission!);
            }

            return p with { Granted = granted };
        }).ToList();

    /// <summary>The baselines an application records: every in-scope item at its resulting value, the unticked ones kept.</summary>
    private static Dictionary<(string, string), Baseline> Record(
        WorkflowTemplate template, IReadOnlyList<BuiltInProfileState> profiles, WorkflowTemplatePreview preview, Dictionary<(string, string), Baseline> old, Func<PreviewItem, bool>? pick = null)
    {
        var rows = new Dictionary<(string, string), Baseline>(old);
        var kept = preview.Items.Where(i => !(pick ?? (i => i.Selected))(i)).Select(i => (i.Profile!.BuiltInKey, i.Permission!)).ToHashSet();
        foreach (var p in profiles)
        {
            foreach (var permission in template.Scope.Where(s => !kept.Contains((p.BuiltInKey, s))))
            {
                rows[(p.BuiltInKey, permission)] = new(template.Has(p.BuiltInKey, permission) ? "true" : "false", BaselineOrigin.Template);
            }
        }

        return rows;
    }

    [Fact]
    public void A_Tenant_on_the_seeded_grants_previews_centralized_billing_empty_and_without_notices()
    {
        var preview = WorkflowTemplatePlanner.Preview(Centralized, Centralized, Input(StateOf(Centralized)));
        Assert.Empty(preview.Items);
        Assert.Empty(preview.Notices);
        Assert.Equal((7L, 4), (preview.Versions.AccessGeneration, preview.Versions.ConfigurationVersion));
    }

    [Fact]
    public void Switching_to_small_firm_ticks_every_change_on_partner_and_lawyer_only_and_no_Setting()
    {
        var preview = WorkflowTemplatePlanner.Preview(Small, Centralized, Input(StateOf(Centralized)));
        Assert.NotEmpty(preview.Items);
        Assert.All(preview.Items, i => Assert.True(i.Selected && i.Custom is null && i.Kind == PreviewItemKind.Grant, i.Id));
        Assert.Equal([BuiltInProfiles.Lawyer, BuiltInProfiles.Partner], preview.Items.Select(i => i.Profile!.BuiltInKey).Distinct().Order(StringComparer.Ordinal));
        Assert.Contains(preview.Items, i => i.Id == "grant:lawyer:clients.edit");
        Assert.DoesNotContain(preview.Items, i => i.Id == "grant:lawyer:prebills.cancel");
        Assert.Contains(preview.Items, i => i.Id == "grant:partner:prebills.cancel");
        Assert.DoesNotContain(preview.Items, i => i.Kind == PreviewItemKind.Setting);
    }

    [Fact]
    public void Apply_then_preview_is_empty_and_A_B_A_with_everything_ticked_returns_to_A()
    {
        var a = StateOf(Centralized);
        var baselines = new Dictionary<(string, string), Baseline>();
        foreach (var template in new[] { Small, Centralized, Small, Centralized })
        {
            var preview = WorkflowTemplatePlanner.Preview(template, Centralized, Input(a, baselines));
            Assert.All(preview.Items, i => Assert.True(i.Selected, i.Id));
            a = Apply(a, preview);
            baselines = Record(template, a, preview, baselines);
            Assert.Empty(WorkflowTemplatePlanner.Preview(template, Centralized, Input(a, baselines)).Items);
        }

        Assert.All(a, p => Assert.Equal(Centralized.Grants[p.BuiltInKey].Order(StringComparer.Ordinal), p.Granted.Order(StringComparer.Ordinal)));
    }

    [Fact]
    public void A_hand_change_after_an_application_is_a_firm_adjustment_and_starts_unticked()
    {
        // Example 3: small firm applied, then "invoices view" (any in-scope grant) removed by hand from the partner; applied again.
        var state = StateOf(Centralized);
        var preview = WorkflowTemplatePlanner.Preview(Small, Centralized, Input(state));
        state = Apply(state, preview);
        var baselines = Record(Small, state, preview, []);
        state = state.Select(p => p.BuiltInKey == BuiltInProfiles.Partner
            ? p with { Granted = p.Granted.Where(g => g != Permissions.DraftInvoicesCancel).ToHashSet(StringComparer.Ordinal), LastChangedAt = DateTimeOffset.UnixEpoch, LastChangedBy = "ana.admin" }
            : p).ToList();

        var again = WorkflowTemplatePlanner.Preview(Small, Centralized, Input(state, baselines));
        var item = Assert.Single(again.Items);
        Assert.Equal(("grant:partner:draft-invoices.cancel", false, CustomReason.Changed, "ana.admin"), (item.Id, item.Selected, item.Custom!.Reason, item.Custom.ChangedBy));

        // Kept unticked: the old baseline stays, so it is still an adjustment next time; switching back offers the rest ticked.
        baselines = Record(Small, state, again, baselines);
        Assert.False(Assert.Single(WorkflowTemplatePlanner.Preview(Small, Centralized, Input(state, baselines)).Items).Selected);
        var back = WorkflowTemplatePlanner.Preview(Centralized, Centralized, Input(state, baselines));
        Assert.All(back.Items, i => Assert.True(i.Selected, i.Id));
        Assert.DoesNotContain(back.Items, i => i.Id == "revoke:partner:draft-invoices.cancel"); // already not granted
    }

    [Fact]
    public void An_item_equal_to_the_template_when_applied_gets_a_baseline_so_a_later_hand_change_is_an_adjustment()
    {
        // Re-review item 1: prebills.view added to the lawyer by hand, small firm applied (no item: already equal), then removed by hand.
        var state = StateOf(Centralized).Select(p => p.BuiltInKey == BuiltInProfiles.Lawyer ? p with { Granted = p.Granted.Append(Permissions.PrebillsView).ToHashSet(StringComparer.Ordinal) } : p).ToList();
        var preview = WorkflowTemplatePlanner.Preview(Small, Centralized, Input(state));
        Assert.DoesNotContain(preview.Items, i => i.Id == "grant:lawyer:prebills.view");
        state = Apply(state, preview);
        var baselines = Record(Small, state, preview, []);
        Assert.Equal("true", baselines[(BuiltInProfiles.Lawyer, Permissions.PrebillsView)].Value);

        state = state.Select(p => p.BuiltInKey == BuiltInProfiles.Lawyer ? p with { Granted = p.Granted.Where(g => g != Permissions.PrebillsView).ToHashSet(StringComparer.Ordinal) } : p).ToList();
        var item = WorkflowTemplatePlanner.Preview(Small, Centralized, Input(state, baselines)).Items.Single(i => i.Id == "grant:lawyer:prebills.view");
        Assert.Equal(CustomReason.Changed, item.Custom!.Reason);
        Assert.False(item.Selected);
    }

    [Fact]
    public void Without_a_baseline_the_seeded_grant_is_not_an_adjustment_and_a_hand_grant_is()
    {
        // Example 15: a grant a migration made (centralized's value) has no row and is not an adjustment; its revoke is ticked.
        var state = StateOf(Small);
        var back = WorkflowTemplatePlanner.Preview(Centralized, Centralized, Input(state));
        Assert.All(back.Items, i => Assert.Equal(CustomReason.Changed, i.Custom?.Reason)); // nothing recorded: enxuto grants look hand-made
        var seeded = WorkflowTemplatePlanner.Preview(Small, Centralized, Input(StateOf(Centralized)));
        Assert.All(seeded.Items, i => Assert.Null(i.Custom));
    }

    [Fact]
    public void A_Setting_from_the_Pre_load_is_an_adjustment_even_when_it_equals_the_default()
    {
        // Example 14 with a test template whose value is off.
        var json = Centralized.Content.Replace($"\"{DraftApproval}\": true", $"\"{DraftApproval}\": false", StringComparison.Ordinal).Replace("\"centralized-billing\"", "\"test-off\"", StringComparison.Ordinal);
        var test = new WorkflowTemplateCatalog([Centralized.Content, json]).Find("test-off")!;
        var baselines = new Dictionary<(string, string), Baseline> { [(WorkflowTemplateBaseline.SettingsSubject, DraftApproval)] = new("true", BaselineOrigin.Preload) };

        var item = Assert.Single(WorkflowTemplatePlanner.Preview(test, Centralized, Input(StateOf(Centralized), baselines)).Items);
        Assert.Equal(("setting:billing.draftApprovalRequired", false, CustomReason.Preload), (item.Id, item.Selected, item.Custom!.Reason));
        Assert.Equal(JsonValueKind.True, item.Current.ValueKind);

        var plain = Assert.Single(WorkflowTemplatePlanner.Preview(test, Centralized, Input(StateOf(Centralized))).Items);
        Assert.True(plain.Selected); // the default, never touched: not an adjustment
    }

    [Fact]
    public void An_interview_baseline_is_an_adjustment_for_a_plain_template_and_compared_by_value_for_the_interview()
    {
        var state = StateOf(Small).Select(p => p.BuiltInKey == BuiltInProfiles.Lawyer ? p with { Granted = p.Granted.Where(g => g != Permissions.PrebillsReviewEdit).ToHashSet(StringComparer.Ordinal) } : p).ToList();
        var baselines = Record(Small, StateOf(Small), WorkflowTemplatePlanner.Preview(Small, Centralized, Input(StateOf(Small))), []);
        baselines[(BuiltInProfiles.Lawyer, Permissions.PrebillsReviewEdit)] = new("false", BaselineOrigin.Interview);

        var plain = WorkflowTemplatePlanner.Preview(Small, Centralized, Input(state, baselines)).Items.Single(i => i.Id == "grant:lawyer:prebills.review-edit");
        Assert.Equal((false, CustomReason.Interview), (plain.Selected, plain.Custom!.Reason));
        var interview = WorkflowTemplatePlanner.Preview(Small, Centralized, Input(state, baselines, interview: true)).Items.Single(i => i.Id == "grant:lawyer:prebills.review-edit");
        Assert.Null(interview.Custom);
    }

    [Fact]
    public void View_follows_edit_pairs_items_and_unticks_a_view_removal_whose_edit_is_kept()
    {
        // Back to centralized from small firm, with the lawyer's "forward" a firm adjustment: removing prebills.view would break it.
        var state = StateOf(Small);
        var baselines = Record(Small, state, WorkflowTemplatePlanner.Preview(Small, Centralized, Input(StateOf(Centralized))), []);
        baselines[(BuiltInProfiles.Lawyer, Permissions.PrebillsForward)] = new("false", BaselineOrigin.Template); // granted by hand since
        var items = WorkflowTemplatePlanner.Preview(Centralized, Centralized, Input(state, baselines)).Items.ToDictionary(i => i.Id);

        var view = items["revoke:lawyer:prebills.view"];
        Assert.Contains("revoke:lawyer:prebills.forward", view.Requires);
        Assert.False(items["revoke:lawyer:prebills.forward"].Selected);
        Assert.False(view.Selected);
        Assert.True(items["revoke:lawyer:draft-invoices.issue"].Selected);
        Assert.Empty(items["revoke:lawyer:draft-invoices.issue"].Requires);

        var grant = WorkflowTemplatePlanner.Preview(Small, Centralized, Input(StateOf(Centralized))).Items.Single(i => i.Id == "grant:lawyer:prebills.forward");
        Assert.Equal(["grant:lawyer:prebills.view"], grant.Requires);
    }

    [Fact]
    public void A_privileged_built_in_is_disabled_for_a_User_not_acting_as_Administrator()
    {
        var state = StateOf(Centralized).Select(p => p.BuiltInKey == BuiltInProfiles.Partner ? p with { ChangeableByActor = false } : p).ToList();
        var preview = WorkflowTemplatePlanner.Preview(Small, Centralized, Input(state));
        Assert.All(preview.Items.Where(i => i.Profile!.BuiltInKey == BuiltInProfiles.Partner), i => Assert.Equal(("administrator-only", false), (i.Disabled, i.Selected)));
        Assert.All(preview.Items.Where(i => i.Profile!.BuiltInKey == BuiltInProfiles.Lawyer), i => Assert.True(i.Selected));
    }

    [Fact]
    public void A_deleted_built_in_is_a_notice_and_a_step_nobody_can_do_is_warned()
    {
        var state = StateOf(Centralized).Where(p => p.BuiltInKey != BuiltInProfiles.BillingClerk).ToList();
        var preview = WorkflowTemplatePlanner.Preview(Centralized, Centralized, Input(state));
        Assert.Contains(new PreviewNotice("built-in-deleted", BuiltInKey: BuiltInProfiles.BillingClerk), preview.Notices);

        var noIssuers = StateOf(Centralized).Where(p => p.BuiltInKey is not (BuiltInProfiles.BillingClerk or BuiltInProfiles.BillingAdmin)).ToList();
        Assert.Contains(new PreviewNotice("nobody-can", Step: "issue-drafts"),
            WorkflowTemplatePlanner.Preview(Centralized, Centralized, Input(noIssuers)).Notices);
    }

    [Fact]
    public void The_preview_is_a_function_of_the_state_read_and_fast_at_the_largest_volume()
    {
        // 20 built-ins × 150 in-scope keys = 3,000 items (Spec §4: < 200 ms).
        var keys = Permissions.All.Select(p => p.Key).ToList();
        var scope = Enumerable.Range(0, 150).Select(i => keys[i % keys.Count]).Distinct().ToList();
        var profiles = Enumerable.Range(0, 20).Select(i => $"p{i:D2}").ToList();
        var big = JsonSerializer.Serialize(new
        {
            key = "large",
            version = 1,
            name = new Dictionary<string, string> { ["pt-BR"] = "G", ["en"] = "L", ["es"] = "G" },
            summary = new Dictionary<string, string> { ["pt-BR"] = "G", ["en"] = "L", ["es"] = "G" },
            scope,
            outOfScope = Array.Empty<string>(),
            pending = new Dictionary<string, string>(),
            grants = profiles.ToDictionary(p => p, _ => scope),
            settings = new Dictionary<string, object>(),
        });
        var template = WorkflowTemplate.From(big, keys.ToHashSet(StringComparer.Ordinal));
        var state = profiles.Select((p, i) => new BuiltInProfileState(Guid.CreateVersion7(), p, p, 1, new HashSet<string>(), true, null, null)).ToList();
        var watch = Stopwatch.StartNew();
        var preview = WorkflowTemplatePlanner.Preview(template, Centralized, Input(state));
        watch.Stop();
        Assert.Equal(profiles.Count * template.Scope.Count, preview.Items.Count);
        Assert.True(watch.ElapsedMilliseconds < 200, $"{watch.ElapsedMilliseconds} ms");
        Assert.Equal(preview.Items.Select(i => i.Id), WorkflowTemplatePlanner.Preview(template, Centralized, Input(state)).Items.Select(i => i.Id));
    }
}
