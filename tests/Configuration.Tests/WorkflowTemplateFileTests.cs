using System.Text.Json;
using LegalDesk.Platform.Configuration.WorkflowTemplates;
using LegalDesk.Platform.Identity.Contracts;

namespace LegalDesk.Configuration.Tests;

/// <summary>
/// The CI checks of every released Workflow Template file (ADR-0059 §7; docs/specs/workflow-templates.md §3.1-§3.3, §4). The checks that
/// need the composed modules (Settings eligible and valid, Faturamento centralizado previews empty) are in Host.Api.Tests.
/// </summary>
public sealed class WorkflowTemplateFileTests
{
    private static readonly IReadOnlyList<string> Files = WorkflowTemplateCatalog.EmbeddedFiles();
    private static readonly HashSet<string> Catalogue = Permissions.All.Select(p => p.Key).ToHashSet(StringComparer.Ordinal);

    public static TheoryData<string> Keys() => [.. Files.Select(f => WorkflowTemplateFile.Parse(f).Key)];

    private static WorkflowTemplateFile File(string key) => Files.Select(WorkflowTemplateFile.Parse).Single(f => f.Key == key);

    [Fact]
    public void The_two_first_templates_are_released_and_load()
    {
        var catalog = new WorkflowTemplateCatalog(Files);
        Assert.Equal([WorkflowTemplateCatalog.CentralizedBilling, WorkflowTemplateCatalog.SmallFirm], catalog.Templates.Select(t => t.Key));
        Assert.Same(catalog.Templates[0], catalog.Centralized);
    }

    [Fact]
    public void A_file_is_read_strictly_like_its_schema()
    {
        var schema = JsonDocument.Parse(ReadSchema()).RootElement;
        var required = schema.GetProperty("required").EnumerateArray().Select(e => e.GetString()!).Order(StringComparer.Ordinal);
        var properties = typeof(WorkflowTemplateFile).GetProperties().Select(p => JsonNamingPolicy.CamelCase.ConvertName(p.Name))
            .Where(n => n != "schema").Order(StringComparer.Ordinal);
        Assert.Equal(properties, required); // the schema and the record agree, so the strict reader is the schema's check

        var valid = Files[0];
        Assert.Throws<JsonException>(() => WorkflowTemplateFile.Parse(valid.Replace("\"version\"", "\"versão\"", StringComparison.Ordinal)));
        Assert.Throws<JsonException>(() => WorkflowTemplateFile.Parse(valid.Replace("\"key\":", "\"extra\": 1, \"key\":", StringComparison.Ordinal)));
    }

    [Theory]
    [MemberData(nameof(Keys))]
    public void Scope_and_outOfScope_cover_every_Permission_once(string key)
    {
        var file = File(key);
        var scope = WorkflowTemplateFile.Expand(file.Scope, Catalogue).ToList();
        var outOfScope = WorkflowTemplateFile.Expand(file.OutOfScope, Catalogue).ToList();
        Assert.Empty(scope.Intersect(outOfScope, StringComparer.Ordinal));
        Assert.Equal(scope.Count, scope.Distinct(StringComparer.Ordinal).Count());
        // A new Permission is decided in every template by the PR that adds it (ADR-0059 §4).
        Assert.Empty(Catalogue.Except(scope).Except(outOfScope).Order(StringComparer.Ordinal));
        Assert.DoesNotContain(Permissions.ProfilesManage, scope);
    }

    [Theory]
    [MemberData(nameof(Keys))]
    public void Every_key_is_shipped_or_pending_and_no_pending_key_has_shipped(string key)
    {
        var file = File(key);
        var keys = file.Scope.Concat(file.OutOfScope).Concat(file.Grants.Values.SelectMany(g => g)).Where(k => !k.EndsWith(".*", StringComparison.Ordinal));
        Assert.Empty(keys.Where(k => !Catalogue.Contains(k) && !file.Pending.ContainsKey(k)).Distinct().Order(StringComparer.Ordinal));
        // The PR that ships a key moves it out of "pending" (and increments the version): that is when its grants start to apply.
        Assert.Empty(file.Pending.Keys.Where(Catalogue.Contains).Order(StringComparer.Ordinal));
        Assert.All(file.Pending, p => Assert.False(string.IsNullOrWhiteSpace(p.Value)));
    }

    [Theory]
    [MemberData(nameof(Keys))]
    public void Grants_name_every_built_in_Profile_but_the_Administrator_and_stay_in_scope(string key)
    {
        var file = File(key);
        Assert.Equal(BuiltInProfiles.All.Where(k => k != BuiltInProfiles.Administrator).Order(StringComparer.Ordinal), file.Grants.Keys.Order(StringComparer.Ordinal));
        var scope = WorkflowTemplateFile.Expand(file.Scope, Catalogue).Concat(file.Scope).ToHashSet(StringComparer.Ordinal);
        Assert.All(file.Grants.Values.SelectMany(g => g), p => Assert.Contains(p, scope));
        Assert.All(file.Grants, g => Assert.Equal(g.Value.Count, g.Value.Distinct(StringComparer.Ordinal).Count()));
        Assert.True(file.Version >= 1);
        Assert.All([file.Name.PtBr, file.Name.En, file.Name.Es, file.Summary.PtBr, file.Summary.En, file.Summary.Es], t => Assert.False(string.IsNullOrWhiteSpace(t)));
    }

    [Theory]
    [MemberData(nameof(Keys))]
    public void View_follows_edit_in_every_Profile_pending_keys_included(string key)
    {
        foreach (var (profile, granted) in File(key).Grants)
        {
            var set = granted.ToHashSet(StringComparer.Ordinal);
            Assert.True(!ViewFollowsEdit.Missing(set).Any(), $"{key}/{profile}: {string.Join(", ", ViewFollowsEdit.Missing(set))}");
        }
    }

    [Theory]
    [MemberData(nameof(Keys))]
    public void Some_built_in_Profile_generates_reviews_forwards_and_issues_with_the_shipped_keys(string key)
    {
        var template = new WorkflowTemplateCatalog(Files).Find(key)!;
        bool Someone(params string[] anyOf) => template.Grants.Values.Any(g => anyOf.Any(g.Contains));
        Assert.True(Someone(Permissions.PrebillBatchesRun));
        Assert.True(Someone(Permissions.PrebillsReviewOwn, Permissions.PrebillsReviewEdit));
        Assert.True(Someone(Permissions.PrebillsForward));
        Assert.True(Someone(Permissions.DraftInvoicesIssue));
        if (Catalogue.Contains("invoices.issue"))
        {
            Assert.True(Someone("invoices.issue"));
        }
    }

    /// <summary>
    /// What each released template version applies (its shipped scope, grants and Settings), fingerprinted. A change to what a version
    /// applies (a key moved out of <c>pending</c>, a grant edited) needs a new <c>version</c>, so Tenants get the banner and the
    /// Notification of §3.7: add the new version's fingerprint here, never change an existing one.
    /// </summary>
    private static readonly Dictionary<string, string> Released = new(StringComparer.Ordinal)
    {
        ["centralized-billing@1"] = "9E061E7D4A9A4677D55081200AD1B824BF02C32F340365EC3595DBBE91DA33E4",
        ["small-firm@1"] = "6265B3F3C90C4436CAA8B68B7D966CCBE23194566B18293C80D1D776EEDB756A",
        ["centralized-billing@2"] = "CBC53467CD7A02D332EEABD89112ED67266658B99ADF19DDFAED16FBE5079A73", // #313: Edit Total shipped
        ["small-firm@2"] = "FDD958C61AB3132FAB0645F2037C244C6B2E97CD713C5A6477C4583DF48D902B",
        ["centralized-billing@3"] = "E7BD591F0547CFF72E474696ED827529A90BEC4AA82E3534BCC2147E3F6A6C65", // invoices.md step 4b: invoices.issue shipped
        ["small-firm@3"] = "8FC0A43F21C33D44ED8F0DB34859DC2BF69277CCADBAE173853B81D431418C0E",
        ["centralized-billing@4"] = "1175BD94AFC7A697D972605EF8A5D9BA10DF80D0847CD59BED8540EB5690E749", // invoices.md §3.4.6: invoices.issue-unapproved
        ["small-firm@4"] = "E614F2F516A1262F0827113760F3BEE2ED817A0EE9F7E084255D8126CD9C47E4",
        ["centralized-billing@5"] = "4548F6C4001A160C7F6442FC9967450C503A9AD1BBF255B896FEDF66D4454288", // invoices.md §3.7.5: invoices.reissue and invoices.cancel shipped
        ["small-firm@5"] = "6E2F72FE307CC58E94E9EDBFF687956FAFE8C04B6458B1F7DEB43DC3D3F719B7",
    };

    [Theory]
    [MemberData(nameof(Keys))]
    public void What_a_released_version_applies_never_changes_without_a_new_version(string key)
    {
        var template = new WorkflowTemplateCatalog(Files).Find(key)!;
        var text = new System.Text.StringBuilder();
        text.AppendJoin(' ', template.Scope.Order(StringComparer.Ordinal)).Append('\n');
        foreach (var (profile, granted) in template.Grants.OrderBy(g => g.Key, StringComparer.Ordinal))
        {
            text.Append(profile).Append(':').AppendJoin(' ', granted.Order(StringComparer.Ordinal)).Append('\n');
        }

        foreach (var (setting, value) in template.Settings.OrderBy(s => s.Key, StringComparer.Ordinal))
        {
            text.Append(setting).Append('=').Append(value.GetRawText()).Append('\n');
        }

        var fingerprint = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(text.ToString())));
        var release = $"{key}@{template.Version}";
        Assert.True(Released.TryGetValue(release, out var expected),
            $"{release} is not recorded: if it is a new version, add [\"{release}\"] = \"{fingerprint}\".");
        Assert.True(expected == fingerprint,
            $"What {release} applies changed: raise its \"version\" and record the new version's fingerprint {fingerprint}.");
    }

    [Fact]
    public void Small_firm_differs_from_centralized_billing_only_on_partner_and_lawyer()
    {
        var (centralized, small) = (File(WorkflowTemplateCatalog.CentralizedBilling), File(WorkflowTemplateCatalog.SmallFirm));
        Assert.Equal(centralized.Scope, small.Scope);
        Assert.Equal(centralized.OutOfScope, small.OutOfScope);
        Assert.Equal(centralized.Pending.OrderBy(p => p.Key), small.Pending.OrderBy(p => p.Key));
        var differ = centralized.Grants.Keys.Where(k => !centralized.Grants[k].Order().SequenceEqual(small.Grants[k].Order())).Order(StringComparer.Ordinal);
        Assert.Equal([BuiltInProfiles.Lawyer, BuiltInProfiles.Partner], differ);
        // Only the Sócio revisor gets the irreversible or firm-wide acts (ADR-0059 §5; Spec §3.3, O5).
        string[] partnerOnly = [Permissions.PrebillsCancel, Permissions.InvoicesCancel, Permissions.BillingArrangementsEdit, Permissions.BillingArrangementsFeeTypes,
            Permissions.RatesEdit, "prebill-batches.manage-all", "prebill-batches.schedule", Permissions.TimeEntriesBillingReviewAny];
        Assert.All(partnerOnly, p => Assert.Contains(p, small.Grants[BuiltInProfiles.Partner]));
        Assert.All(partnerOnly, p => Assert.DoesNotContain(p, small.Grants[BuiltInProfiles.Lawyer]));
        // Expenses follow the fee path in every template: no template sets an expense rule or the approval Setting (owner, O2).
        Assert.All(Files.Select(WorkflowTemplateFile.Parse), f => Assert.DoesNotContain(f.Settings.Keys, k => k.Contains("expense", StringComparison.OrdinalIgnoreCase)));
        Assert.Equal(centralized.Settings.Keys.Order(), small.Settings.Keys.Order());
    }

    private static string ReadSchema()
    {
        var assembly = typeof(WorkflowTemplateCatalog).Assembly;
        using var stream = assembly.GetManifestResourceStream("WorkflowTemplates.workflow-template.schema.json")!;
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}
