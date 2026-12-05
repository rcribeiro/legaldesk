using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using LegalDesk.Platform.Configuration.Application;
using LegalDesk.Platform.Configuration.Contracts;
using LegalDesk.Platform.Configuration.WorkflowTemplates;
using LegalDesk.Platform.Identity.Contracts;
using LegalDesk.Platform.Tenancy;
using LegalDesk.Platform.Tenancy.Application;
using LegalDesk.TestSupport;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace LegalDesk.Host.Api.Tests;

/// <summary>
/// Workflow Templates: preview, apply and their audit (ADR-0059; docs/specs/workflow-templates.md §3.5-§3.6, §5 Examples 1-8, 12-14, 16-18).
/// Synthetic Tenants and Users only.
/// </summary>
public sealed class WorkflowTemplateApiTests(DatabaseFixture database)
{
    private const string Centralized = WorkflowTemplateCatalog.CentralizedBilling;
    private const string Small = WorkflowTemplateCatalog.SmallFirm;

    [Fact]
    public async Task A_fresh_Tenant_previews_centralized_empty_switches_to_small_firm_keeps_a_hand_change_and_switches_back()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = new ApiFactory(database);
        var admin = await StartAsync(factory, "wt_flow", ct);
        var seeded = await GrantsAsync(admin, ct);

        // Example 1: nothing applied yet; centralized billing is the seed, so its preview is empty; applying records 0 items.
        var list = await WorkGroupTeam.JsonAsync(await admin.GetAsync("/api/workflow-templates", ct), ct);
        Assert.Null(list["applied"]);
        Assert.Equal([Centralized, Small], list["templates"]!.AsArray().Select(t => (string)t!["key"]!));
        var empty = await PreviewAsync(admin, Centralized, ct);
        Assert.Empty(empty["items"]!.AsArray());
        Assert.Empty(empty["notices"]!.AsArray());
        var first = await ApplyAsync(admin, Centralized, empty, [], ct);
        Assert.Equal((0, 0), ((int)first["permissionsChanged"]!, (int)first["kept"]!));
        list = await WorkGroupTeam.JsonAsync(await admin.GetAsync("/api/workflow-templates", ct), ct);
        Assert.Equal((Centralized, Released(Centralized), "ana.admin", 0), ((string)list["applied"]!["templateKey"]!, (int)list["applied"]!["templateVersion"]!, (string)list["applied"]!["appliedBy"]!, (int)list["applied"]!["adjustments"]!));

        // Example 2: small firm; every item ticked, on the partner and the lawyer only, no Setting; the lawyer may generate Pre-bills.
        var small = await PreviewAsync(admin, Small, ct);
        var items = small["items"]!.AsArray();
        Assert.All(items, i => Assert.True((bool)i!["selected"]!));
        Assert.Equal([BuiltInProfiles.Lawyer, BuiltInProfiles.Partner], items.Select(i => (string)i!["profile"]!["builtInKey"]!).Distinct().Order(StringComparer.Ordinal));
        var key = Guid.NewGuid().ToString();
        var applied = await ApplyAsync(admin, Small, small, Selected(small), ct, key);
        Assert.Equal((items.Count, 2, 0, 0), ((int)applied["permissionsChanged"]!, (int)applied["profilesChanged"]!, (int)applied["settingsChanged"]!, (int)applied["kept"]!));
        var lawyer = (await factory.CreateClient().As("bruno.lawyer", "wt_flow", "user").GetFromJsonAsync<JsonObject>("/api/me/access", ct))!;
        Assert.Contains(Permissions.PrebillBatchesRun, lawyer["permissions"]!.AsArray().Select(p => (string)p!));

        // A retry with the same Idempotency-Key gets the first answer and changes nothing.
        var replay = await ApplyAsync(admin, Small, small, Selected(small), ct, key);
        Assert.Equal((string)applied["applicationId"]!, (string)replay["applicationId"]!);

        // The Profiles history says why: one row per Profile, with the template as its source.
        var changes = (await admin.GetFromJsonAsync<JsonObject>("/api/access/changes", ct))!["items"]!.AsArray();
        Assert.Equal(2, changes.Count(c => (string?)c!["source"] == $"workflow-template:small-firm@{Released(Small)}"));

        // Example 3: a hand change is a firm adjustment, unticked; applying without it keeps it.
        await WorkGroupTeam.ChangeAsync(admin, BuiltInProfiles.Partner, [], [Permissions.DraftInvoicesCancel], ct);
        var again = await PreviewAsync(admin, Small, ct);
        var adjustment = Assert.Single(again["items"]!.AsArray())!;
        Assert.Equal(("grant:partner:draft-invoices.cancel", false, "Changed", "ana.admin"),
            ((string)adjustment["id"]!, (bool)adjustment["selected"]!, (string)adjustment["custom"]!["reason"]!, (string)adjustment["custom"]!["changedBy"]!));
        Assert.Equal(1, (int)(await ApplyAsync(admin, Small, again, [], ct))["kept"]!);

        // Example 4: back to centralized billing: every removal ticked; the result is the seed (the partner never had draft-invoices.cancel).
        var back = await PreviewAsync(admin, Centralized, ct);
        Assert.All(back["items"]!.AsArray(), i => Assert.True((bool)i!["selected"]!, (string)i!["id"]!));
        await ApplyAsync(admin, Centralized, back, Selected(back), ct);
        Assert.Equal(seeded, await GrantsAsync(admin, ct));

        // The history: newest first, with the items applied and kept.
        var history = await WorkGroupTeam.JsonAsync(await admin.GetAsync("/api/workflow-templates/applications", ct), ct);
        Assert.Equal(4, (int)history["total"]!);
        Assert.Equal([Centralized, Small, Small, Centralized], history["items"]!.AsArray().Select(a => (string)a!["templateKey"]!));
        Assert.Single(history["items"]![1]!["kept"]!.AsArray());
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.GetAsync("/api/workflow-templates/applications?after=nope", ct)).StatusCode);
    }

    [Fact]
    public async Task Stale_versions_both_Permissions_privileged_and_deleted_built_ins()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = new ApiFactory(database);
        const string tenant = "wt_guards";
        var admin = await StartAsync(factory, tenant, ct);

        // Example 5: someone changes a Profile after the preview: 409 stale, nothing written.
        var preview = await PreviewAsync(admin, Small, ct);
        await WorkGroupTeam.ChangeAsync(admin, BuiltInProfiles.Lawyer, [Permissions.RatesView], null, ct);
        var stale = await admin.PostAsJsonAsync($"/api/workflow-templates/{Small}/apply", Body(preview, Selected(preview)), ct);
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
        Assert.Contains("\"stale\"", await stale.Content.ReadAsStringAsync(ct), StringComparison.Ordinal);
        Assert.Null((await WorkGroupTeam.JsonAsync(await admin.GetAsync("/api/workflow-templates", ct), ct))["applied"]);

        // Example 6: configuration.manage alone is not enough, and nobody without either sees it.
        var configurator = await CustomProfileAsync(admin, "Configurador", [Permissions.ConfigurationManage], ct);
        var carlos = factory.CreateClient().As("carlos.config", tenant, "user");
        await carlos.GetAsync("/api/me/access", ct);
        await WorkGroupTeam.JsonAsync(await admin.PutAsJsonAsync("/api/access/users/carlos.config/profiles",
            new { version = await WorkGroupTeam.VersionAsync(admin, "carlos.config", ct), profileIds = new[] { configurator } }, ct), ct);
        Assert.Equal(HttpStatusCode.Forbidden, (await carlos.GetAsync("/api/workflow-templates", ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await carlos.PostAsJsonAsync($"/api/workflow-templates/{Small}/apply", new { }, ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await factory.CreateClient().As("bruno.lawyer", tenant, "user").GetAsync($"/api/workflow-templates/{Small}/preview", ct)).StatusCode);

        // Example 13: a built-in that manages Profiles is privileged: a Tenant Admin acting with another Profile can't change it.
        await WorkGroupTeam.ChangeAsync(admin, BuiltInProfiles.Partner, [Permissions.ProfilesManage], null, ct);
        var manager = await CustomProfileAsync(admin, "Gestor de acessos", [Permissions.ProfilesManage, Permissions.ConfigurationManage], ct);
        var marina = factory.CreateClient().As("marina.manager", tenant, "user");
        await marina.GetAsync("/api/me/access", ct);
        await WorkGroupTeam.JsonAsync(await admin.PutAsJsonAsync("/api/access/users/marina.manager/profiles",
            new { version = await WorkGroupTeam.VersionAsync(admin, "marina.manager", ct), profileIds = new[] { manager } }, ct), ct);
        var hers = await PreviewAsync(marina, Small, ct);
        var partnerItems = hers["items"]!.AsArray().Where(i => (string)i!["profile"]!["builtInKey"]! == BuiltInProfiles.Partner).ToList();
        Assert.NotEmpty(partnerItems);
        Assert.All(partnerItems, i => Assert.Equal(("administrator-only", false), ((string?)i!["disabled"], (bool)i["selected"]!)));
        var refused = await marina.PostAsJsonAsync($"/api/workflow-templates/{Small}/apply", Body(hers, [(string)partnerItems[0]!["id"]!]), ct);
        Assert.Equal(HttpStatusCode.Forbidden, refused.StatusCode);
        Assert.Contains("administrator-only", await refused.Content.ReadAsStringAsync(ct), StringComparison.Ordinal);
        var lawyerOnly = await ApplyAsync(marina, Small, hers, Selected(hers), ct); // the rest applies
        Assert.Equal(1, (int)lawyerOnly["profilesChanged"]!);
        var mine = await PreviewAsync(admin, Small, ct);
        Assert.All(mine["items"]!.AsArray(), i => Assert.Null((string?)i!["disabled"]));
        await ApplyAsync(admin, Small, mine, Selected(mine), ct);

        // Example 7 and 8: custom Profiles never appear; a deleted built-in is a notice, and the rest applies.
        var clerk = await WorkGroupTeam.ProfileIdAsync(admin, BuiltInProfiles.BillingClerk, ct);
        var clerkVersion = (int)(await admin.GetFromJsonAsync<JsonObject>($"/api/access/profiles/{clerk}", ct))!["version"]!;
        Assert.Equal(HttpStatusCode.NoContent, (await admin.DeleteAsync($"/api/access/profiles/{clerk}?version={clerkVersion}", ct)).StatusCode);
        var afterDelete = await PreviewAsync(admin, Centralized, ct);
        Assert.Contains(afterDelete["notices"]!.AsArray(), n => (string)n!["code"]! == "built-in-deleted" && (string?)n["builtInKey"] == BuiltInProfiles.BillingClerk);
        Assert.DoesNotContain(afterDelete["items"]!.AsArray(), i => (string?)i!["profile"]?["builtInKey"] is null or BuiltInProfiles.BillingClerk);
        var rest = await ApplyAsync(admin, Centralized, afterDelete, Selected(afterDelete), ct);
        Assert.Equal(2, (int)rest["profilesChanged"]!);
        Assert.Empty((await PreviewAsync(admin, Centralized, ct))["items"]!.AsArray());
    }

    [Fact]
    public async Task A_refused_apply_writes_nothing_and_an_open_Profile_editor_gets_409_after_an_apply()
    {
        var ct = TestContext.Current.CancellationToken;
        const string tenant = "wt_rollback";
        var small = new WorkflowTemplateCatalog(WorkflowTemplateCatalog.EmbeddedFiles()).Find(Small)!.Content;
        string Variant(string key, string value) => small
            .Replace("\"billing.draftApprovalRequired\": true", $"\"billing.draftApprovalRequired\": {value}", StringComparison.Ordinal)
            .Replace("\"key\": \"small-firm\"", $"\"key\": \"{key}\"", StringComparison.Ordinal);
        await using var factory = new ApiFactory(database);
        await using var withTest = factory.WithWebHostBuilder(b => b.ConfigureServices(s => s.AddSingleton(new WorkflowTemplateCatalog(
            [.. WorkflowTemplateCatalog.EmbeddedFiles(), Variant("test-bad", "\"nope\""), Variant("test-mix", "false")]))));
        var admin = await StartAsync(withTest, tenant, ct);

        // An invalid Setting is refused after the grants were written: the whole apply rolls back (ADR-0059 §2, one transaction).
        var seeded = await StateAsync(admin, ct);
        var bad = await PreviewAsync(admin, "test-bad", ct);
        Assert.Contains(bad["items"]!.AsArray(), i => (string)i!["id"]! == "setting:billing.draftApprovalRequired");
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await admin.PostAsJsonAsync("/api/workflow-templates/test-bad/apply", Body(bad, Selected(bad)), ct)).StatusCode);
        Assert.Equal(seeded, await StateAsync(admin, ct));

        // A configuration published after the preview: 409 stale, after the grants were written; nothing stays.
        var mix = await PreviewAsync(admin, "test-mix", ct);
        var settings = (await admin.GetFromJsonAsync<JsonObject>("/api/configuration/settings", ct))!;
        Assert.Equal(HttpStatusCode.OK, (await admin.PutAsJsonAsync("/api/configuration/settings",
            new { basedOn = (int)settings["version"]!, values = new Dictionary<string, object> { ["billing.instalmentLeadDays"] = 60 } }, ct)).StatusCode);
        var stale = await admin.PostAsJsonAsync("/api/workflow-templates/test-mix/apply", Body(mix, Selected(mix)), ct);
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
        Assert.Equal(seeded with { ConfigurationVersion = seeded.ConfigurationVersion + 1 }, await StateAsync(admin, ct));

        // A Profile editor opened before an apply gets 409 on save: the apply incremented the Profile's version.
        var lawyer = await WorkGroupTeam.ProfileIdAsync(admin, BuiltInProfiles.Lawyer, ct);
        var editor = (await admin.GetFromJsonAsync<JsonObject>($"/api/access/profiles/{lawyer}", ct))!;
        var preview = await PreviewAsync(admin, Small, ct);
        var key = Guid.NewGuid().ToString();
        await ApplyAsync(admin, Small, preview, Selected(preview), ct, key);
        var save = await admin.PutAsJsonAsync($"/api/access/profiles/{lawyer}", new
        {
            version = (int)editor["version"]!,
            name = (string)editor["name"]!,
            description = (string?)editor["description"],
            isDefault = (bool)editor["isDefault"]!,
            permissions = editor["permissions"]!.AsArray().Select(p => (string)p!).ToArray(),
        }, ct);
        Assert.Equal(HttpStatusCode.Conflict, save.StatusCode);

        // The same Idempotency-Key sent to another template is refused, never answered with the first template's application.
        var back = await PreviewAsync(admin, Centralized, ct);
        using (var reused = new HttpRequestMessage(HttpMethod.Post, $"/api/workflow-templates/{Centralized}/apply") { Content = JsonContent.Create(Body(back, Selected(back))) })
        {
            reused.Headers.Add("Idempotency-Key", key);
            var answer = await admin.SendAsync(reused, ct);
            Assert.Equal(HttpStatusCode.UnprocessableEntity, answer.StatusCode);
            Assert.Contains("idempotency-key-reused", await answer.Content.ReadAsStringAsync(ct), StringComparison.Ordinal);
        }

        // View follows edit: taking away the lawyer's view of Pre-bills while their Pre-bill edits stay is refused, and nothing is written.
        var afterSmall = await StateAsync(admin, ct);
        var view = back["items"]!.AsArray().Single(i => (string)i!["id"]! == "revoke:lawyer:prebills.view")!;
        Assert.NotEmpty(view["requires"]!.AsArray());
        var refused = await admin.PostAsJsonAsync($"/api/workflow-templates/{Centralized}/apply", Body(back, [(string)view["id"]!]), ct);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, refused.StatusCode);
        Assert.Contains("view-follows-edit", await refused.Content.ReadAsStringAsync(ct), StringComparison.Ordinal);
        Assert.Equal(afterSmall, await StateAsync(admin, ct));

        // The application records the resulting in-scope state (ADR-0059 §2).
        await using var scope = withTest.Services.CreateTenantScope(tenant);
        var db = scope.ServiceProvider.GetRequiredService<LegalDesk.Platform.Configuration.Infrastructure.ConfigurationDbContext>();
        var state = JsonNode.Parse((await db.Set<WorkflowTemplateApplication>().SingleAsync(ct)).ResultingState)!;
        Assert.Contains(Permissions.PrebillBatchesRun, state["profiles"]![BuiltInProfiles.Lawyer]!.AsArray().Select(p => (string)p!));
        Assert.True((bool)state["settings"]!["billing.draftApprovalRequired"]!);
    }

    [Fact]
    public async Task A_newer_version_of_the_applied_template_shows_and_changes_nothing_until_applied()
    {
        // Example 12: a release ships small-firm version 5; the Tenant applied version 4.
        var ct = TestContext.Current.CancellationToken;
        const string tenant = "wt_version";
        await using var factory = new ApiFactory(database);
        var admin = await StartAsync(factory, tenant, ct);
        var preview = await PreviewAsync(admin, Small, ct);
        await ApplyAsync(admin, Small, preview, Selected(preview), ct);
        Assert.False((bool)(await WorkGroupTeam.JsonAsync(await admin.GetAsync("/api/workflow-templates", ct), ct))["applied"]!["newerVersion"]!);

        var files = WorkflowTemplateCatalog.EmbeddedFiles();
        var version2 = files.Select(f => f.Contains("\"key\": \"small-firm\"", StringComparison.Ordinal)
            ? f.Replace("\"version\": 4,", "\"version\": 5,", StringComparison.Ordinal)
            : f).ToList();
        await using var release = factory.WithWebHostBuilder(b => b.ConfigureServices(s => s.AddSingleton(new WorkflowTemplateCatalog(version2))));
        var admin2 = release.CreateClient().As("ana.admin", tenant, "tenant-admin", "user");
        var before = await StateAsync(admin2, ct);
        var list = await WorkGroupTeam.JsonAsync(await admin2.GetAsync("/api/workflow-templates", ct), ct);
        Assert.Equal((4, true), ((int)list["applied"]!["templateVersion"]!, (bool)list["applied"]!["newerVersion"]!));
        Assert.Equal(before, await StateAsync(admin2, ct));

        var newer = await PreviewAsync(admin2, Small, ct);
        Assert.Equal(5, (int)newer["templateVersion"]!);
        await ApplyAsync(admin2, Small, newer, Selected(newer), ct);
        list = await WorkGroupTeam.JsonAsync(await admin2.GetAsync("/api/workflow-templates", ct), ct);
        Assert.Equal((5, false), ((int)list["applied"]!["templateVersion"]!, (bool)list["applied"]!["newerVersion"]!));
    }

    [Fact]
    public async Task Template_Settings_are_eligible_valid_and_a_Pre_load_value_is_never_overridden_by_default()
    {
        var ct = TestContext.Current.CancellationToken;
        const string tenant = "wt_settings";
        var catalog = new WorkflowTemplateCatalog(WorkflowTemplateCatalog.EmbeddedFiles());
        var off = catalog.Centralized.Content
            .Replace("\"billing.draftApprovalRequired\": true", "\"billing.draftApprovalRequired\": false", StringComparison.Ordinal)
            .Replace("\"centralized-billing\"", "\"test-off\"", StringComparison.Ordinal);
        await using var factory = new ApiFactory(database);
        await using var withTest = factory.WithWebHostBuilder(b => b.ConfigureServices(s =>
            s.AddSingleton(new WorkflowTemplateCatalog([.. WorkflowTemplateCatalog.EmbeddedFiles(), off]))));
        var admin = await StartAsync(withTest, tenant, ct);

        // Every template Setting exists, is template-eligible and has a valid value (ADR-0059 §7).
        await using (var scope = withTest.Services.CreateTenantScope(tenant))
        {
            var validator = scope.ServiceProvider.GetRequiredService<ConfigurationValidator>();
            foreach (var template in catalog.Templates)
            {
                Assert.All(template.File.Settings.Keys.Where(k => !template.File.Pending.ContainsKey(k)), k => Assert.True(validator.Settings[k].TemplateEligible, k));
                Assert.Empty(validator.Validate(new ConfigurationDocument([], [], template.Settings)));
            }

            // Example 14: the Pre-load maps APROVACAOMINUTA = S, equal to the default.
            var change = await scope.ServiceProvider.GetRequiredService<ITenantSettings>().PreloadAsync(
                new Dictionary<string, JsonElement> { ["billing.draftApprovalRequired"] = TenantSettingValues.ToJson(true) }, "migration", "Pre-load", ct);
            Assert.NotNull(change.Version);
        }

        var preview = await PreviewAsync(admin, "test-off", ct);
        var item = Assert.Single(preview["items"]!.AsArray())!;
        Assert.Equal(("setting:billing.draftApprovalRequired", false, "Preload"), ((string)item["id"]!, (bool)item["selected"]!, (string)item["custom"]!["reason"]!));

        // Ticked on purpose, it publishes one configuration version whose audit names the template.
        var applied = await ApplyAsync(admin, "test-off", preview, [(string)item["id"]!], ct);
        Assert.Equal(1, (int)applied["settingsChanged"]!);
        var settings = (await admin.GetFromJsonAsync<JsonObject>("/api/configuration/settings", ct))!;
        Assert.False((bool)settings["values"]!["billing.draftApprovalRequired"]!);
        var audit = (await admin.GetFromJsonAsync<JsonArray>("/api/configuration/settings/history", ct))!;
        Assert.Equal($"workflow-template:test-off@{Released(Centralized)}", (string?)audit.First(a => (string)a!["key"]! == "billing.draftApprovalRequired")!["source"]);
        Assert.Empty((await PreviewAsync(admin, "test-off", ct))["items"]!.AsArray());
    }

    /// <summary>The released version of a template, so the tests don't change when a key ships and the version is raised.</summary>
    private static int Released(string key) => new WorkflowTemplateCatalog(WorkflowTemplateCatalog.EmbeddedFiles()).Find(key)!.Version;

    [Fact]
    public async Task The_interview_plans_previews_and_applies_its_answers_and_a_plain_template_never_undoes_them()
    {
        // Examples 16-18 (docs/specs/workflow-templates.md §3.10).
        var ct = TestContext.Current.CancellationToken;
        await using var factory = new ApiFactory(database);
        var admin = await StartAsync(factory, "wt_interview", ct);
        var interview = await WorkGroupTeam.JsonAsync(await admin.GetAsync("/api/workflow-templates/interview", ct), ct);
        var version = (int)interview["version"]!;
        Assert.Equal(5, interview["questions"]!.AsArray().Count);
        object Answers(string q4) => new Dictionary<string, string>
        {
            ["generates"] = "lawyers",
            ["reviews"] = "matter-lawyers",
            ["reviewRequired"] = "optional",
            ["issues"] = q4,
            ["finance"] = "no",
        };

        // An unknown answer is 422 invalid-answer; an old interview version is 409 stale.
        var invalid = await admin.PostAsJsonAsync("/api/workflow-templates/interview/plan", new { version, answers = new { generates = "nobody" } }, ct);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, invalid.StatusCode);
        Assert.Contains("invalid-answer", await invalid.Content.ReadAsStringAsync(ct), StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PostAsJsonAsync("/api/workflow-templates/interview/plan", new { version = version + 1, answers = Answers("partners") }, ct)).StatusCode);

        // Example 16: Escritório enxuto with the adjustments that ship today (the lawyer reviews only their Matters and doesn't issue).
        var plan = await WorkGroupTeam.JsonAsync(await admin.PostAsJsonAsync("/api/workflow-templates/interview/plan", new { version, answers = Answers("partners") }, ct), ct);
        Assert.Equal((Small, 5), ((string)plan["templateKey"]!, (int)plan["permissions"]!));
        var preview = await WorkGroupTeam.JsonAsync(await admin.PostAsJsonAsync($"/api/workflow-templates/{Small}/preview", new { version, answers = Answers("partners") }, ct), ct);
        var ids = preview["items"]!.AsArray().Select(i => (string)i!["id"]!).ToList();
        Assert.Contains("grant:lawyer:prebill-batches.run", ids);
        Assert.DoesNotContain("grant:lawyer:prebills.review-edit", ids);
        Assert.DoesNotContain("grant:lawyer:draft-invoices.issue", ids);
        Assert.DoesNotContain("grant:lawyer:invoices.issue", ids);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await admin.PostAsJsonAsync($"/api/workflow-templates/{Centralized}/preview", new { version, answers = Answers("partners") }, ct)).StatusCode);

        // The client never sends adjustments: an extra field is ignored and the server plans from the answers.
        var body = new Dictionary<string, object?>
        {
            ["version"] = (int)preview["templateVersion"]!,
            ["selectedItemIds"] = Selected(preview),
            ["accessGeneration"] = (long)preview["versions"]!["accessGeneration"]!,
            ["profileVersions"] = preview["versions"]!["profileVersions"],
            ["configurationVersion"] = (int)preview["versions"]!["configurationVersion"]!,
            ["interviewVersion"] = version,
            ["answers"] = Answers("partners"),
            ["adjustments"] = new[] { new { profile = "lawyer", add = new[] { "profiles.manage" } } },
        };
        await WorkGroupTeam.JsonAsync(await admin.PostAsJsonAsync($"/api/workflow-templates/{Small}/apply", body, ct), ct);
        var lawyer = (await admin.GetFromJsonAsync<JsonArray>("/api/access/profiles", ct))!.First(p => (string?)p!["builtInKey"] == BuiltInProfiles.Lawyer)!;
        var granted = lawyer["permissions"]!.AsArray().Select(p => (string)p!).ToList();
        Assert.Contains(Permissions.PrebillBatchesRun, granted);
        Assert.DoesNotContain(Permissions.ProfilesManage, granted);
        Assert.DoesNotContain(Permissions.DraftInvoicesIssue, granted);
        var history = await WorkGroupTeam.JsonAsync(await admin.GetAsync("/api/workflow-templates/applications", ct), ct);
        Assert.Equal(("lawyers", "partners", version), ((string)history["items"]![0]!["interviewAnswers"]!["generates"]!, (string)history["items"]![0]!["interviewAnswers"]!["issues"]!, (int)history["items"]![0]!["interviewVersion"]!));

        // Example 17: the plain template never undoes an answer by default.
        var plain = await PreviewAsync(admin, Small, ct);
        var reviewEdit = plain["items"]!.AsArray().Single(i => (string)i!["id"]! == "grant:lawyer:prebills.review-edit")!;
        Assert.Equal(("Interview", false), ((string)reviewEdit["custom"]!["reason"]!, (bool)reviewEdit["selected"]!));

        // Example 18: answering again with Q4 "lawyers" supersedes the old answer: the issue items are ticked; Q2's item doesn't appear.
        var again = await WorkGroupTeam.JsonAsync(await admin.PostAsJsonAsync($"/api/workflow-templates/{Small}/preview", new { version, answers = Answers("lawyers") }, ct), ct);
        var items = again["items"]!.AsArray();
        Assert.True((bool)items.Single(i => (string)i!["id"]! == "grant:lawyer:draft-invoices.issue")!["selected"]!);
        Assert.Null(items.Single(i => (string)i!["id"]! == "grant:lawyer:draft-invoices.issue")!["custom"]);
        Assert.DoesNotContain(items, i => (string)i!["id"]! == "grant:lawyer:prebills.review-edit");
    }

    private static async Task<HttpClient> StartAsync(WebApplicationFactory<Program> factory, string tenant, CancellationToken ct)
    {
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<TenantProvisioner>().ProvisionAsync(tenant, $"Synthetic Firm {tenant}", ct);
        }

        var admin = factory.CreateClient().As("ana.admin", tenant, "tenant-admin", "user");
        await admin.GetAsync("/api/me/access", ct);
        await factory.CreateClient().As("bruno.lawyer", tenant, "user").GetAsync("/api/me/access", ct);
        return admin;
    }

    private static async Task<JsonObject> PreviewAsync(HttpClient client, string key, CancellationToken ct) =>
        await WorkGroupTeam.JsonAsync(await client.GetAsync($"/api/workflow-templates/{key}/preview", ct), ct);

    private static string[] Selected(JsonObject preview) =>
        preview["items"]!.AsArray().Where(i => (bool)i!["selected"]!).Select(i => (string)i!["id"]!).ToArray();

    private static object Body(JsonObject preview, string[] selected) => new
    {
        version = (int)preview["templateVersion"]!,
        selectedItemIds = selected,
        accessGeneration = (long)preview["versions"]!["accessGeneration"]!,
        profileVersions = preview["versions"]!["profileVersions"],
        configurationVersion = (int)preview["versions"]!["configurationVersion"]!,
    };

    private static async Task<JsonObject> ApplyAsync(HttpClient client, string key, JsonObject preview, string[] selected, CancellationToken ct, string? idempotencyKey = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, $"/api/workflow-templates/{key}/apply") { Content = JsonContent.Create(Body(preview, selected)) };
        if (idempotencyKey is not null)
        {
            request.Headers.Add("Idempotency-Key", idempotencyKey);
        }

        return await WorkGroupTeam.JsonAsync(await client.SendAsync(request, ct), ct);
    }

    /// <summary>What a refused apply must leave untouched: the grants, the Profiles history, the access generation, the applications and the configuration.</summary>
    private sealed record TenantState(string Grants, int AccessChanges, long AccessGeneration, int Applications, int ConfigurationVersion);

    private static async Task<TenantState> StateAsync(HttpClient admin, CancellationToken ct)
    {
        var grants = string.Join('|', (await GrantsAsync(admin, ct)).OrderBy(g => g.Key, StringComparer.Ordinal).Select(g => $"{g.Key}:{g.Value}"));
        var changes = (int)(await admin.GetFromJsonAsync<JsonObject>("/api/access/changes", ct))!["total"]!;
        var preview = await PreviewAsync(admin, Centralized, ct);
        var applications = (int)(await WorkGroupTeam.JsonAsync(await admin.GetAsync("/api/workflow-templates/applications", ct), ct))["total"]!;
        return new(grants, changes, (long)preview["versions"]!["accessGeneration"]!, applications, (int)preview["versions"]!["configurationVersion"]!);
    }

    /// <summary>Every built-in Profile's grants, by key.</summary>
    private static async Task<Dictionary<string, string>> GrantsAsync(HttpClient admin, CancellationToken ct) =>
        (await admin.GetFromJsonAsync<JsonArray>("/api/access/profiles", ct))!.Where(p => p!["builtInKey"] is not null)
            .ToDictionary(p => (string)p!["builtInKey"]!, p => string.Join(' ', p!["permissions"]!.AsArray().Select(x => (string)x!).Order(StringComparer.Ordinal)));

    private static async Task<string> CustomProfileAsync(HttpClient admin, string name, string[] permissions, CancellationToken ct) =>
        (string)(await WorkGroupTeam.JsonAsync(await admin.PostAsJsonAsync("/api/access/profiles", new { name, isDefault = false, permissions }, ct), ct, HttpStatusCode.Created))["id"]!;
}
