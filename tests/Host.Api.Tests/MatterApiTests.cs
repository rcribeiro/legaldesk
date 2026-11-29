using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using LegalDesk.Platform.Tenancy.Application;
using LegalDesk.TestSupport;
using Microsoft.Extensions.DependencyInjection;

namespace LegalDesk.Host.Api.Tests;

/// <summary>Matter Acceptance Examples 4–9 from docs/specs/clients-and-matters.md. Synthetic data only.</summary>
public sealed class MatterApiTests(DatabaseFixture database)
{
    private static readonly Dictionary<string, string> Text = new() { ["pt-BR"] = "Texto", ["en"] = "Text", ["es"] = "Texto" };

    [Fact]
    public async Task A_Matter_gets_the_next_number_per_Client_and_the_Client_as_its_only_Payor()
    {
        var (api, ct) = await ApiAsync("mat_create");
        var client = await CreateClientAsync(api, "11.222.333/0001-81", ct);

        var first = await CreateMatterAsync(api, client, "Ação Trabalhista", ct);
        var second = await CreateMatterAsync(api, client, "Consultoria Tributária", ct);
        Assert.Equal(["1", "2"], new[] { (string)first["number"]!, (string)second["number"]! });

        var payor = Assert.Single(first["payors"]!.AsArray())!;
        Assert.Equal((string)client["person"]!["id"]!, (string)payor["personId"]!);
        Assert.Equal((string)client["person"]!["addresses"]![0]!["id"]!, (string)payor["addressId"]!);
        Assert.Equal(100m, (decimal)payor["share"]!);
    }

    [Fact]
    public async Task A_closed_Client_or_one_refusing_new_Matters_gets_no_new_Matter()
    {
        var (api, ct) = await ApiAsync("mat_client_closed");
        var client = await CreateClientAsync(api, "11.222.333/0001-81", ct);
        (await api.PostAsJsonAsync($"/api/clients/{client["id"]}/close", new { reason = "Encerrado" }, ct)).EnsureSuccessStatusCode();

        var refused = await api.PostAsJsonAsync("/api/matters", new { clientId = (string)client["id"]!, title = "Novo" }, ct);
        Assert.Equal("clientId:client-closed", await ProblemAsync(refused, ct));
    }

    [Fact]
    public async Task Titles_are_unique_per_Client_ignoring_case_and_spaces()
    {
        var (api, ct) = await ApiAsync("mat_title");
        var client = await CreateClientAsync(api, "11.222.333/0001-81", ct);
        var other = await CreateClientAsync(api, "12.ABC.345/01DE-35", ct);
        await CreateMatterAsync(api, client, "Ação Trabalhista", ct);

        var duplicate = await api.PostAsJsonAsync("/api/matters", new { clientId = (string)client["id"]!, title = "  ação   TRABALHISTA " }, ct);
        Assert.Equal("title:duplicate-title", await ProblemAsync(duplicate, ct));
        await CreateMatterAsync(api, other, "Ação Trabalhista", ct);
    }

    [Fact]
    public async Task Payor_shares_must_add_up_to_100_with_each_Person_once()
    {
        var (api, ct) = await ApiAsync("mat_payors");
        var client = await CreateClientAsync(api, "11.222.333/0001-81", ct);
        var second = await CreateClientAsync(api, "12.ABC.345/01DE-35", ct);
        string a = (string)client["person"]!["id"]!, b = (string)second["person"]!["id"]!;
        object Payors(params (string Person, decimal Share)[] p) =>
            new { clientId = (string)client["id"]!, title = "Divisão " + Guid.NewGuid().ToString("N")[..6], payors = p.Select(x => new { personId = x.Person, share = x.Share }) };

        Assert.Equal(HttpStatusCode.Created, (await api.PostAsJsonAsync("/api/matters", Payors((a, 60m), (b, 40m)), ct)).StatusCode);
        Assert.Equal("payors:shares-not-100", await ProblemAsync(await api.PostAsJsonAsync("/api/matters", Payors((a, 60m), (b, 30m)), ct), ct));
        Assert.Equal("payors[1].personId:duplicate-payor", await ProblemAsync(await api.PostAsJsonAsync("/api/matters", Payors((a, 50m), (a, 50m)), ct), ct));
        Assert.Equal("payors[0].share:invalid-share", await ProblemAsync(await api.PostAsJsonAsync("/api/matters", Payors((a, 33.333m), (b, 66.67m)), ct), ct));
    }

    [Fact]
    public async Task Closing_reopening_and_blocking_need_reasons_and_go_into_the_history()
    {
        var (api, ct) = await ApiAsync("mat_status");
        var client = await CreateClientAsync(api, "11.222.333/0001-81", ct);
        var matter = await CreateMatterAsync(api, client, "Ação Trabalhista", ct);
        var id = (string)matter["id"]!;

        Assert.Equal("reason:reason-required", await ProblemAsync(await api.PostAsJsonAsync($"/api/matters/{id}/close", new { }, ct), ct));
        Assert.Equal("reason:reason-required", await ProblemAsync(await api.PostAsJsonAsync($"/api/matters/{id}/block-time-entries", new { }, ct), ct));

        var blocked = await (await api.PostAsJsonAsync($"/api/matters/{id}/block-time-entries", new { reason = "Aguardando contrato" }, ct)).Content.ReadFromJsonAsync<JsonObject>(ct);
        Assert.True((bool)blocked!["timeEntriesBlocked"]!);
        Assert.Equal("Open", (string)blocked["status"]!);

        // The Client cannot be closed while it has an open Matter.
        Assert.Equal("status:open-matters", await ProblemAsync(await api.PostAsJsonAsync($"/api/clients/{client["id"]}/close", new { reason = "Fim" }, ct), ct));

        var closed = await (await api.PostAsJsonAsync($"/api/matters/{id}/close", new { reason = "Acordo homologado" }, ct)).Content.ReadFromJsonAsync<JsonObject>(ct);
        Assert.Equal("Closed", (string)closed!["status"]!);
        Assert.NotNull(closed["closedOn"]);
        var reopened = await (await api.PostAsJsonAsync($"/api/matters/{id}/reopen", new { reason = "Recurso" }, ct)).Content.ReadFromJsonAsync<JsonObject>(ct);
        Assert.Null(reopened!["closedOn"]);

        var history = (await api.GetFromJsonAsync<JsonArray>($"/api/matters/{id}/history", ct))!;
        Assert.Equal(["Reopened", "Closed", "TimeEntriesBlocked"], history.Select(h => (string)h!["kind"]!));
        Assert.Equal(HttpStatusCode.NotFound, (await api.PostAsJsonAsync($"/api/matters/{id}/delete-everything", new { }, ct)).StatusCode);
    }

    [Fact]
    public async Task A_field_required_by_a_Layout_Condition_blocks_saving_and_names_the_field()
    {
        var (api, ct) = await ApiAsync("mat_layout");
        var document = new
        {
            customFields = new object[] { new { entity = "matter", key = "courtRegion", label = Text, type = "Text" } },
            layouts = new object[]
            {
                new
                {
                    entity = "matter", key = "default", name = Text,
                    sections = new object[] { new { key = "main", label = Text, fields = new object[] { new { field = "title" }, new { field = "custom.courtRegion", requiredWhen = "matter.status == 'Open'" } } } },
                },
            },
        };
        var draft = await api.GetFromJsonAsync<JsonObject>("/api/configuration/draft", ct);
        (await api.PutAsJsonAsync("/api/configuration/draft", new { revision = (int)draft!["revision"]!, document }, ct)).EnsureSuccessStatusCode();
        (await api.PostAsJsonAsync("/api/configuration/draft/publish", new { revision = (int)draft["revision"]! + 1 }, ct)).EnsureSuccessStatusCode();
        var client = await CreateClientAsync(api, "11.222.333/0001-81", ct);

        var missing = await api.PostAsJsonAsync("/api/matters", new { clientId = (string)client["id"]!, title = "Ação" }, ct);
        Assert.Equal("custom.courtRegion:required", await ProblemAsync(missing, ct));
        var ok = await api.PostAsJsonAsync("/api/matters", new { clientId = (string)client["id"]!, title = "Ação", custom = new { courtRegion = "TRT-2" } }, ct);
        Assert.Equal(HttpStatusCode.Created, ok.StatusCode);
    }

    [Fact]
    public async Task A_parent_Matter_must_belong_to_the_same_Client_and_never_form_a_cycle()
    {
        var (api, ct) = await ApiAsync("mat_parent");
        var client = await CreateClientAsync(api, "11.222.333/0001-81", ct);
        var other = await CreateClientAsync(api, "12.ABC.345/01DE-35", ct);
        var parent = await CreateMatterAsync(api, client, "Principal", ct);
        var foreign = await CreateMatterAsync(api, other, "De outro cliente", ct);

        var child = await (await api.PostAsJsonAsync("/api/matters", new { clientId = (string)client["id"]!, title = "Filho", parentMatterId = (string)parent["id"]! }, ct)).Content.ReadFromJsonAsync<JsonObject>(ct);
        Assert.Equal((string)parent["id"]!, (string)child!["parentMatterId"]!);
        Assert.Equal("parentMatterId:other-client",
            await ProblemAsync(await api.PostAsJsonAsync("/api/matters", new { clientId = (string)client["id"]!, title = "Outro", parentMatterId = (string)foreign["id"]! }, ct), ct));

        var edit = new
        {
            version = (int)parent["version"]!,
            title = "Principal",
            openedOn = (string)parent["openedOn"]!,
            confidential = false,
            parentMatterId = (string)child["id"]!,
            payors = parent["payors"]!.AsArray().Select(p => new { personId = (string)p!["personId"]!, share = (decimal)p["share"]! }),
        };
        Assert.Equal("parentMatterId:cycle", await ProblemAsync(await api.PutAsJsonAsync($"/api/matters/{parent["id"]}", edit, ct), ct));
    }

    private static async Task<JsonObject> CreateClientAsync(HttpClient api, string cnpj, CancellationToken ct)
    {
        var response = await api.PostAsJsonAsync("/api/clients", new
        {
            person = new { kind = "Company", name = "Empresa " + cnpj, taxId = cnpj, addresses = new[] { new { street = "Rua Exemplo", municipalityCode = "3550308", main = true } } },
        }, ct);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<JsonObject>(ct))!;
    }

    private static async Task<JsonObject> CreateMatterAsync(HttpClient api, JsonObject client, string title, CancellationToken ct)
    {
        var response = await api.PostAsJsonAsync("/api/matters", new { clientId = (string)client["id"]!, title }, ct);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<JsonObject>(ct))!;
    }

    private static async Task<string> ProblemAsync(HttpResponseMessage response, CancellationToken ct)
    {
        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        var problem = Assert.Single((await response.Content.ReadFromJsonAsync<JsonObject>(ct))!["problems"]!.AsArray())!;
        return $"{problem["path"]}:{problem["code"]}";
    }

    private async Task<(HttpClient Api, CancellationToken Ct)> ApiAsync(string tenant)
    {
        var factory = new ApiFactory(database);
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<TenantProvisioner>().ProvisionAsync(tenant, "Synthetic Firm " + tenant, TestContext.Current.CancellationToken);
        }
        return (factory.CreateClient().As("ana.admin", tenant, "tenant-admin", "user"), TestContext.Current.CancellationToken);
    }
}
