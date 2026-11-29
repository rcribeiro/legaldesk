using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using LegalDesk.Platform.Tenancy.Application;
using LegalDesk.TestSupport;
using Microsoft.Extensions.DependencyInjection;

namespace LegalDesk.Host.Api.Tests;

/// <summary>Client Acceptance Examples from docs/specs/clients-and-matters.md. Synthetic data only.</summary>
public sealed class ClientApiTests(DatabaseFixture database)
{
    private static object Company(string cnpj = "11.222.333/0001-81", string name = "Empresa Exemplo Ltda") => new { person = CompanyPerson(cnpj, name) };

    private static object CompanyPerson(string cnpj = "11.222.333/0001-81", string name = "Empresa Exemplo Ltda") => new
    {
        kind = "Company",
        name,
        tradeName = "Exemplo",
        taxId = cnpj,
        addresses = new[] { new { street = "Rua Exemplo", number = "100", municipalityCode = "3550308", postalCode = "01000-000", main = true } },
    };

    [Fact]
    public async Task A_new_company_becomes_a_Person_and_an_open_active_Client_with_the_next_code()
    {
        var api = await ClientAsync("cli_create");
        var ct = TestContext.Current.CancellationToken;

        var first = await api.PostAsJsonAsync("/api/clients", Company(), ct);
        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        var body = (await first.Content.ReadFromJsonAsync<JsonObject>(ct))!;
        Assert.Equal("1", (string)body["code"]!);
        Assert.Equal("Active", (string)body["stage"]!);
        Assert.Equal("Open", (string)body["status"]!);
        Assert.Equal("11222333000181", (string)body["person"]!["taxId"]!);
        Assert.Equal("01000000", (string)body["person"]!["addresses"]![0]!["postalCode"]!);

        var second = await api.PostAsJsonAsync("/api/clients", Company("12.ABC.345/01DE-35", "Outra Empresa S.A."), ct);
        Assert.Equal("2", (string)(await second.Content.ReadFromJsonAsync<JsonObject>(ct))!["code"]!);

        var list = await api.GetFromJsonAsync<JsonObject>("/api/clients?search=outra", ct);
        Assert.Equal("Outra Empresa S.A.", (string)list!["items"]![0]!["name"]!);
    }

    [Fact]
    public async Task The_CNPJ_lookup_accepts_a_formatted_CNPJ()
    {
        var api = await ClientAsync("cli_lookup");
        var ct = TestContext.Current.CancellationToken;

        // The browser sends the masked value; its "/" arrives as %2F. It must reach the registry, not fail as invalid.
        var formatted = await api.GetAsync("/api/persons/cnpj/11.222.333%2F0001-81", ct);
        Assert.NotEqual(HttpStatusCode.UnprocessableEntity, formatted.StatusCode);

        var invalid = await api.GetAsync("/api/persons/cnpj/11.222.333%2F0001-82", ct);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, invalid.StatusCode);
    }

    [Fact]
    public async Task A_bad_or_duplicate_CNPJ_is_refused_on_the_CNPJ_field()
    {
        var api = await ClientAsync("cli_cnpj");
        var ct = TestContext.Current.CancellationToken;

        var bad = await api.PostAsJsonAsync("/api/clients", Company("11.222.333/0001-82"), ct);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, bad.StatusCode);
        Assert.Equal("person.taxId:invalid-cnpj", Problem(await bad.Content.ReadFromJsonAsync<JsonObject>(ct)));

        await api.PostAsJsonAsync("/api/clients", Company(), ct);
        var duplicate = await api.PostAsJsonAsync("/api/clients", Company(name: "Outro Nome"), ct);
        Assert.Equal("person.taxId:duplicate-tax-id", Problem(await duplicate.Content.ReadFromJsonAsync<JsonObject>(ct)));

        // The existing Person can still become a second Client (a branch).
        var person = (await api.GetFromJsonAsync<JsonArray>("/api/persons?taxId=11222333000181", ct))!.Single()!;
        var branch = await api.PostAsJsonAsync("/api/clients", new { personId = (string)person["id"]! }, ct);
        Assert.Equal(HttpStatusCode.Created, branch.StatusCode);
    }

    [Fact]
    public async Task Closing_needs_a_reason_and_is_recorded_with_who_and_why()
    {
        var api = await ClientAsync("cli_close");
        var ct = TestContext.Current.CancellationToken;
        var id = (string)(await (await api.PostAsJsonAsync("/api/clients", Company(), ct)).Content.ReadFromJsonAsync<JsonObject>(ct))!["id"]!;

        var noReason = await api.PostAsJsonAsync($"/api/clients/{id}/close", new { reason = " " }, ct);
        Assert.Equal("reason:reason-required", Problem(await noReason.Content.ReadFromJsonAsync<JsonObject>(ct)));

        var closed = await api.PostAsJsonAsync($"/api/clients/{id}/close", new { reason = "Contrato encerrado" }, ct);
        var body = (await closed.Content.ReadFromJsonAsync<JsonObject>(ct))!;
        Assert.Equal("Closed", (string)body["status"]!);
        Assert.NotNull(body["closedOn"]);

        await api.PostAsJsonAsync($"/api/clients/{id}/reopen", new { reason = "Novo contrato" }, ct);
        var history = (await api.GetFromJsonAsync<JsonArray>($"/api/clients/{id}/history", ct))!;
        Assert.Equal(["Reopened:Novo contrato:ana.admin", "Closed:Contrato encerrado:ana.admin"],
            history.Select(h => $"{h!["kind"]}:{h["reason"]}:{h["changedBy"]}"));
    }

    [Fact]
    public async Task A_stale_edit_is_refused()
    {
        var api = await ClientAsync("cli_stale");
        var ct = TestContext.Current.CancellationToken;
        var client = (await (await api.PostAsJsonAsync("/api/clients", Company(), ct)).Content.ReadFromJsonAsync<JsonObject>(ct))!;
        object Edit(string name) => new
        {
            version = (int)client["version"]!,
            personVersion = (int)client["person"]!["version"]!,
            person = new { kind = "Company", name, taxId = "11222333000181" },
            stage = "Active",
            openedOn = (string)client["openedOn"]!,
            acceptsNewMatters = true,
            confidential = false,
        };

        Assert.Equal(HttpStatusCode.OK, (await api.PutAsJsonAsync($"/api/clients/{client["id"]}", Edit("Nome Novo"), ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await api.PutAsJsonAsync($"/api/clients/{client["id"]}", Edit("Outro Nome"), ct)).StatusCode);
    }

    [Fact]
    public async Task Custom_Fields_are_validated_against_the_published_configuration()
    {
        var api = await ClientAsync("cli_custom");
        var ct = TestContext.Current.CancellationToken;
        var draft = await api.GetFromJsonAsync<JsonObject>("/api/configuration/draft", ct);
        var label = new Dictionary<string, string> { ["pt-BR"] = "Segmento", ["en"] = "Segment", ["es"] = "Segmento" };
        var option = new Dictionary<string, string> { ["pt-BR"] = "Varejo", ["en"] = "Retail", ["es"] = "Minorista" };
        var document = new
        {
            customFields = new object[] { new { entity = "client", key = "segment", label, type = "Choice", required = true, options = new[] { new { key = "retail", label = option } } } },
            layouts = Array.Empty<object>(),
        };
        (await api.PutAsJsonAsync("/api/configuration/draft", new { revision = (int)draft!["revision"]!, document }, ct)).EnsureSuccessStatusCode();
        (await api.PostAsJsonAsync("/api/configuration/draft/publish", new { revision = (int)draft["revision"]! + 1 }, ct)).EnsureSuccessStatusCode();

        var missing = await api.PostAsJsonAsync("/api/clients", Company(), ct);
        Assert.Equal("custom.segment:required", Problem(await missing.Content.ReadFromJsonAsync<JsonObject>(ct)));

        var wrong = await api.PostAsJsonAsync("/api/clients", new { person = CompanyPerson(), custom = new { segment = "wholesale" } }, ct);
        Assert.Equal("custom.segment:invalid-value", Problem(await wrong.Content.ReadFromJsonAsync<JsonObject>(ct)));

        var ok = await api.PostAsJsonAsync("/api/clients", new { person = CompanyPerson(), custom = new { segment = "retail" } }, ct);
        Assert.Equal(HttpStatusCode.Created, ok.StatusCode);
    }

    private static string Problem(JsonObject? body)
    {
        var problem = Assert.Single(body!["problems"]!.AsArray())!;
        return $"{problem["path"]}:{problem["code"]}";
    }

    private async Task<HttpClient> ClientAsync(string tenant)
    {
        var factory = new ApiFactory(database);
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<TenantProvisioner>().ProvisionAsync(tenant, "Synthetic Firm " + tenant, TestContext.Current.CancellationToken);
        }
        return factory.CreateClient().As("ana.admin", tenant, "tenant-admin", "user");
    }
}
