using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using LegalDesk.Platform.Tenancy.Application;
using LegalDesk.TestSupport;
using Microsoft.Extensions.DependencyInjection;

namespace LegalDesk.Host.Api.Tests;

/// <summary>Fee Types (docs/specs/billing-arrangements.md §4, ADR-0045 §8). Synthetic data only.</summary>
public sealed class FeeTypeApiTests(DatabaseFixture database)
{
    [Fact]
    public async Task Every_Tenant_starts_with_one_Fee_Type_per_billing_method()
    {
        var (factory, admin, ct) = await ApiAsync("fee_seed");
        await using var _ = factory;

        var types = (await admin.GetFromJsonAsync<JsonArray>("/api/fee-types", ct))!;
        Assert.Equal(
            ["FIXO:FixedInstalments", "HORA:Hourly", "HORA-LF:HourlyInvoiceCap", "HORA-LG:HourlyOverallCap", "MINIMO:MinimumValue", "MISTO:Mixed", "NCOBRAR:NoCharge"],
            types.OrderBy(t => (string)t!["code"]!, StringComparer.Ordinal).Select(t => $"{t!["code"]}:{t["method"]}").ToArray());
        var hourly = types.Single(t => (string)t!["code"]! == "HORA")!;
        Assert.Equal(("Hora", "Hourly", "Por hora"), ((string)hourly["name"]!, (string)hourly["nameEn"]!, (string)hourly["nameEs"]!));

        // Sorted by name ignoring accents, and filtered by method.
        var mixed = (await admin.GetFromJsonAsync<JsonArray>("/api/fee-types?f=method:in:Mixed,MinimumValue&sort=name", ct))!;
        Assert.Equal(["Fixo e hora – misto", "Valor mínimo"], mixed.Select(t => (string)t!["name"]!).ToArray());
    }

    [Fact]
    public async Task A_Fee_Type_has_a_unique_code_a_name_and_one_billing_method()
    {
        var (factory, admin, ct) = await ApiAsync("fee_rules");
        await using var _ = factory;

        var created = await admin.PostAsJsonAsync("/api/fee-types", new { code = "MENSAL", name = "  Mensalidade   fixa ", method = "FixedInstalments" }, ct);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var type = (await created.Content.ReadFromJsonAsync<JsonObject>(ct))!;
        Assert.Equal(("Mensalidade fixa", true), ((string)type["name"]!, (bool)type["active"]!));

        Assert.Equal("code:duplicate-code", await ProblemAsync(await admin.PostAsJsonAsync("/api/fee-types", new { code = "mensal", name = "Outro", method = "Hourly" }, ct), ct));
        Assert.Equal("name:required", await ProblemAsync(await admin.PostAsJsonAsync("/api/fee-types", new { code = "X1", name = " ", method = "Hourly" }, ct), ct));
        Assert.Equal("method:invalid-method", await ProblemAsync(await admin.PostAsJsonAsync("/api/fee-types", new { code = "X2", name = "Sem método" }, ct), ct));
        Assert.Equal("method:invalid-method", await ProblemAsync(await admin.PostAsJsonAsync("/api/fee-types", new { code = "X3", name = "Método errado", method = "Hourlyish" }, ct), ct));
        Assert.Equal("method:invalid-method", await ProblemAsync(await admin.PostAsJsonAsync("/api/fee-types", new { code = "X4", name = "Método número", method = "3" }, ct), ct));

        // Renamed and deactivated, with the version read; a stale version is refused.
        var id = (string)type["id"]!;
        var changed = await admin.PutAsJsonAsync($"/api/fee-types/{id}", new { version = (int)type["version"]!, code = "MENSAL", name = "Mensalidade", nameEn = "Monthly retainer", method = "FixedInstalments", active = false }, ct);
        Assert.Equal(HttpStatusCode.OK, changed.StatusCode);
        var stale = await admin.PutAsJsonAsync($"/api/fee-types/{id}", new { version = (int)type["version"]!, code = "MENSAL", name = "Outro", method = "FixedInstalments" }, ct);
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
        var reread = (await admin.GetFromJsonAsync<JsonObject>($"/api/fee-types/{id}", ct))!;
        Assert.Equal("method:method-locked", await ProblemAsync(await admin.PutAsJsonAsync($"/api/fee-types/{id}", new { version = (int)reread["version"]!, code = "MENSAL", name = "Mensalidade", method = "Hourly", active = false }, ct), ct));
        var inactive = (await admin.GetFromJsonAsync<JsonArray>("/api/fee-types?active=false", ct))!;
        Assert.Equal("Monthly retainer", (string)Assert.Single(inactive)!["nameEn"]!);
    }

    [Fact]
    public async Task Two_saves_of_the_same_code_at_once_leave_one_Fee_Type_and_the_list_exports()
    {
        var (factory, admin, ct) = await ApiAsync("fee_race");
        await using var _ = factory;
        var responses = await Task.WhenAll(Enumerable.Range(0, 6).Select(i =>
            factory.CreateClient().As("ana.admin", "fee_race", "tenant-admin", "user")
                .PostAsJsonAsync("/api/fee-types", new { code = i % 2 == 0 ? "corrida" : "CORRIDA", name = $"Corrida {i}", method = "Hourly" }, ct)));
        Assert.Single(responses, r => r.StatusCode == HttpStatusCode.Created);
        foreach (var refused in responses.Where(r => r.StatusCode != HttpStatusCode.Created))
        {
            Assert.Equal("code:duplicate-code", await ProblemAsync(refused, ct));
        }

        var csv = await admin.ExportStringAsync("fee-types", "sort=code", ct);
        Assert.Contains(ExportClient.H("code"), csv, StringComparison.Ordinal);
        Assert.Contains("HORA-LG", csv, StringComparison.Ordinal);
        Assert.Equal(8, csv.Split('\n', StringSplitOptions.RemoveEmptyEntries).Length - 1);
    }

    [Fact]
    public async Task Only_Profiles_with_the_Fee_Types_Permission_change_them_and_the_Billing_administrator_has_it()
    {
        var (factory, admin, ct) = await ApiAsync("fee_perm");
        await using var _ = factory;
        var lawyer = factory.CreateClient().As("bruno.lawyer", "fee_perm", "user");
        // Fee Types are billing data: read with billing-arrangements.view or an edit Permission (docs/specs/access-by-permission.md §3.3).
        Assert.Equal(HttpStatusCode.Forbidden, (await lawyer.GetAsync("/api/fee-types", ct)).StatusCode);
        Assert.Equal(7, (await admin.GetFromJsonAsync<JsonArray>("/api/fee-types", ct))!.Count);
        var refused = await lawyer.PostAsJsonAsync("/api/fee-types", new { code = "X", name = "X", method = "Hourly" }, ct);
        Assert.Equal(HttpStatusCode.Forbidden, refused.StatusCode);

        var profiles = (await admin.GetFromJsonAsync<JsonArray>("/api/access/profiles", ct))!;
        var billingAdmin = profiles.Single(p => (string?)p!["builtInKey"] == "billing-admin")!;
        Assert.Contains("billing-arrangements.fee-types", billingAdmin["permissions"]!.AsArray().Select(p => (string)p!));
        (await admin.PutAsJsonAsync("/api/access/users/beatriz.billing/profiles", new { profileIds = new[] { (string)billingAdmin["id"]! } }, ct)).EnsureSuccessStatusCode();
        var billing = factory.CreateClient().As("beatriz.billing", "fee_perm", "user");
        Assert.Equal(HttpStatusCode.Created, (await billing.PostAsJsonAsync("/api/fee-types", new { code = "X", name = "X", method = "Hourly" }, ct)).StatusCode);
    }

    private static async Task<string> ProblemAsync(HttpResponseMessage response, CancellationToken ct)
    {
        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        var problem = Assert.Single((await response.Content.ReadFromJsonAsync<JsonObject>(ct))!["problems"]!.AsArray())!;
        return $"{problem["path"]}:{problem["code"]}";
    }

    private async Task<(ApiFactory Factory, HttpClient Admin, CancellationToken Ct)> ApiAsync(string tenant)
    {
        var factory = new ApiFactory(database);
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<TenantProvisioner>().ProvisionAsync(tenant, "Synthetic Firm " + tenant, TestContext.Current.CancellationToken);
        }
        return (factory, factory.CreateClient().As("ana.admin", tenant, "tenant-admin", "user"), TestContext.Current.CancellationToken);
    }
}
