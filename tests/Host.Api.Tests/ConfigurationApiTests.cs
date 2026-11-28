using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using LegalDesk.Platform.Configuration.Contracts;
using LegalDesk.Platform.Tenancy.Application;
using LegalDesk.TestSupport;
using Microsoft.Extensions.DependencyInjection;

namespace LegalDesk.Host.Api.Tests;

/// <summary>Draft, publish, history and rollback of a Tenant's configuration through the API (ADR-0019).</summary>
public sealed class ConfigurationApiTests(DatabaseFixture database)
{
    private static readonly LocalizedText Region = new("Região", "Region", "Región");

    private static ConfigurationDocument Document(string visibleWhen = "matter.status == 'Open'", string label = "Dados") => new(
        [new CustomField("matter", "courtRegion", Region, CustomFieldType.Choice, Options: [new("sp", new("São Paulo", "São Paulo", "São Paulo"))])],
        [
            new Layout("matter", "default", new("Padrão", "Default", "Predeterminado"),
            [
                new LayoutSection("main", new(label, "Details", "Datos"),
                [
                    new LayoutField("title"),
                    new LayoutField("custom.courtRegion", VisibleWhen: visibleWhen, RequiredWhen: "matter.client.stage == 'Active'"),
                ]),
            ]),
        ]);

    [Fact]
    public async Task A_Tenant_Admin_edits_publishes_and_everyone_reads_the_published_version()
    {
        var (admin, user) = await ClientsAsync("cfg_flow");
        var ct = TestContext.Current.CancellationToken;

        var empty = await user.GetFromJsonAsync<JsonObject>("/api/configuration", ct);
        Assert.Equal(0, (int)empty!["version"]!);

        var draft = await admin.GetFromJsonAsync<JsonObject>("/api/configuration/draft", ct);
        Assert.Equal(1, (int)draft!["revision"]!);

        var saved = await admin.PutAsJsonAsync("/api/configuration/draft", new { revision = 1, document = Document() }, ct);
        Assert.Equal(HttpStatusCode.OK, saved.StatusCode);
        var savedBody = await saved.Content.ReadFromJsonAsync<JsonObject>(ct);
        Assert.Equal(2, (int)savedBody!["revision"]!);
        Assert.Empty(savedBody["problems"]!.AsArray());

        var published = await admin.PostAsJsonAsync("/api/configuration/draft/publish", new { revision = 2, comment = "First Layout" }, ct);
        Assert.Equal(HttpStatusCode.OK, published.StatusCode);
        Assert.Equal(1, (int)(await published.Content.ReadFromJsonAsync<JsonObject>(ct))!["version"]!);

        var current = await user.GetFromJsonAsync<PublishedConfiguration>("/api/configuration", ct);
        Assert.Equal(1, current!.Version);
        Assert.Equal("courtRegion", Assert.Single(current.Document.CustomFields).Key);
        Assert.Equal("Região", current.Document.CustomFields[0].Label.PtBr);
    }

    [Fact]
    public async Task Only_a_Tenant_Admin_can_see_or_change_the_draft()
    {
        var (_, user) = await ClientsAsync("cfg_roles");
        var ct = TestContext.Current.CancellationToken;

        Assert.Equal(HttpStatusCode.Forbidden, (await user.GetAsync("/api/configuration/draft", ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await user.PostAsJsonAsync("/api/configuration/draft/publish", new { revision = 1 }, ct)).StatusCode);
    }

    [Fact]
    public async Task A_stale_save_is_rejected_instead_of_overwriting_someone_else()
    {
        var (admin, _) = await ClientsAsync("cfg_stale");
        var ct = TestContext.Current.CancellationToken;
        await admin.GetAsync("/api/configuration/draft", ct);

        Assert.Equal(HttpStatusCode.OK, (await admin.PutAsJsonAsync("/api/configuration/draft", new { revision = 1, document = Document() }, ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PutAsJsonAsync("/api/configuration/draft", new { revision = 1, document = Document(label: "Outro") }, ct)).StatusCode);
    }

    [Fact]
    public async Task A_draft_with_problems_is_saved_but_cannot_be_published()
    {
        var (admin, _) = await ClientsAsync("cfg_invalid");
        var ct = TestContext.Current.CancellationToken;
        await admin.GetAsync("/api/configuration/draft", ct);

        var saved = await admin.PutAsJsonAsync("/api/configuration/draft", new { revision = 1, document = Document(visibleWhen: "matter.stauts == 'Open'") }, ct);
        var problems = (await saved.Content.ReadFromJsonAsync<JsonObject>(ct))!["problems"]!.AsArray();
        var problem = Assert.Single(problems)!;
        Assert.Equal("layouts[0].sections[0].fields[1].visibleWhen", (string)problem["path"]!);
        Assert.Equal("unknown-field", (string)problem["code"]!);

        var publish = await admin.PostAsJsonAsync("/api/configuration/draft/publish", new { revision = 2 }, ct);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, publish.StatusCode);
    }

    [Fact]
    public async Task Rollback_publishes_a_copy_of_an_earlier_version_and_keeps_history()
    {
        var (admin, user) = await ClientsAsync("cfg_rollback");
        var ct = TestContext.Current.CancellationToken;

        await PublishAsync(admin, Document(label: "Versão 1"), ct);
        await PublishAsync(admin, Document(label: "Versão 2"), ct);

        var rollback = await admin.PostAsJsonAsync("/api/configuration/versions/1/rollback", new { comment = "Back to 1" }, ct);
        Assert.Equal(HttpStatusCode.OK, rollback.StatusCode);
        Assert.Equal(3, (int)(await rollback.Content.ReadFromJsonAsync<JsonObject>(ct))!["version"]!);

        var current = await user.GetFromJsonAsync<PublishedConfiguration>("/api/configuration", ct);
        Assert.Equal(3, current!.Version);
        Assert.Equal("Versão 1", current.Document.Layouts[0].Sections[0].Label.PtBr);

        var history = await admin.GetFromJsonAsync<JsonArray>("/api/configuration/versions", ct);
        Assert.Equal(["3:Published", "2:Superseded", "1:Superseded"], history!.Select(v => $"{v!["number"]}:{v["status"]}"));
        Assert.Equal(HttpStatusCode.NotFound, (await admin.PostAsJsonAsync("/api/configuration/versions/99/rollback", new { }, ct)).StatusCode);
    }

    [Fact]
    public async Task A_draft_started_before_another_publish_cannot_overwrite_it()
    {
        var (admin, _) = await ClientsAsync("cfg_basedon");
        var ct = TestContext.Current.CancellationToken;
        await PublishAsync(admin, Document(label: "Versão 1"), ct);

        // A new draft starts from version 1, then someone rolls back (publishing version 2) before it is published.
        await admin.GetAsync("/api/configuration/draft", ct);
        await admin.PutAsJsonAsync("/api/configuration/draft", new { revision = 1, document = Document(label: "Rascunho") }, ct);
        await admin.PostAsJsonAsync("/api/configuration/versions/1/rollback", new { }, ct);

        var publish = await admin.PostAsJsonAsync("/api/configuration/draft/publish", new { revision = 2 }, ct);
        Assert.Equal(HttpStatusCode.Conflict, publish.StatusCode);
    }

    private static async Task PublishAsync(HttpClient admin, ConfigurationDocument document, CancellationToken ct)
    {
        var draft = await admin.GetFromJsonAsync<JsonObject>("/api/configuration/draft", ct);
        var revision = (int)draft!["revision"]!;
        var saved = await admin.PutAsJsonAsync("/api/configuration/draft", new { revision, document }, ct);
        saved.EnsureSuccessStatusCode();
        var published = await admin.PostAsJsonAsync("/api/configuration/draft/publish", new { revision = revision + 1 }, ct);
        published.EnsureSuccessStatusCode();
    }

    /// <summary>A fresh Tenant per test (its own schema), with a Tenant Admin client and a plain User client.</summary>
    private async Task<(HttpClient Admin, HttpClient User)> ClientsAsync(string tenant)
    {
        var factory = new ApiFactory(database);
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<TenantProvisioner>()
                .ProvisionAsync(tenant, "Synthetic Firm " + tenant, TestContext.Current.CancellationToken);
        }
        return (factory.CreateClient().As("ana.admin", tenant, "tenant-admin", "user"), factory.CreateClient().As("bruno.lawyer", tenant, "user"));
    }
}
