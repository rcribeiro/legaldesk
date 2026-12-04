using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using LegalDesk.Modules.Billing.Domain;
using LegalDesk.Modules.Billing.Infrastructure;
using LegalDesk.Platform.Tenancy;
using LegalDesk.Platform.Tenancy.Application;
using LegalDesk.TestSupport;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace LegalDesk.Host.Api.Tests;

/// <summary>
/// A Payor's own discount (docs/specs/billing-arrangements.md §1.2, §3 step 5; prebill-emission.md example 5): stored as an
/// override, shown with its effective value, and replacing the arrangement's percentage discounts on that Payor's share in
/// PrebillMath. Synthetic data only.
/// </summary>
public sealed class PayorDiscountApiTests(DatabaseFixture database)
{
    [Fact]
    public async Task Example_5_the_holding_s_own_20_percent_replaces_the_standard_10_percent_on_its_share()
    {
        var (factory, api, ct) = await ApiAsync("pd_example5");
        await using var _ = factory;
        var client = await ClientAsync(api, "Empresa Fictícia Ltda", "11.222.333/0001-81", ct);
        var holding = await ClientAsync(api, "Fictícia Holding S.A.", "12.ABC.345/01DE-35", ct);
        var matter = await api.PostAsJsonAsync("/api/matters", new { officeId = await StaffReferences.OfficeAsync(api), clientId = (string)client["id"]!, title = "Consultoria Fictícia" }, ct).OkAsync(ct, HttpStatusCode.Created);
        var arrangement = await api.OwnArrangementAsync((string)matter["id"]!, ct);
        string a = (string)client["person"]!["id"]!, b = (string)holding["person"]!["id"]!;

        Assert.Equal("payors[1].overrides.discount:invalid-value", await ProblemAsync(Put(api, arrangement, b, 0m, ct), ct));
        Assert.Equal("payors[1].overrides.discount:invalid-value", await ProblemAsync(Put(api, arrangement, b, 100.001m, ct), ct));

        var saved = await Put(api, arrangement, b, 20m, ct).OkAsync(ct);
        var own = saved["payors"]![1]!["effective"]!["discount"]!;
        var inherited = saved["payors"]![0]!["effective"]!["discount"]!;
        Assert.Equal((20m, "Payor"), ((decimal)own["percent"]!, (string)own["origin"]!));
        Assert.Equal((10m, "Arrangement"), ((decimal)inherited["percent"]!, (string)inherited["origin"]!));
        Assert.Contains("discount 20.00%", (string)(await api.GetFromJsonAsync<JsonArray>($"/api/billing-arrangements/{arrangement["id"]}/history", ct))![0]!["detail"]!);

        await using var scope = factory.Services.CreateTenantScope("pd_example5");
        var db = scope.ServiceProvider.GetRequiredService<BillingDbContext>();
        var entity = await db.Arrangements.SingleAsync(x => x.Id == Guid.Parse((string)arrangement["id"]!), ct);
        var month = DateOnly.FromDateTime(DateTime.UtcNow);
        var payors = ArrangementMath.Payors(entity);
        Assert.Equal([(60m, (decimal?)null), (40m, 20m)], payors.Select(p => (p.Share, p.DiscountPercent)).ToArray());
        var result = PrebillMath.Compute(new PrebillMathInput(
            [new MathMatter(Guid.Parse((string)matter["id"]!), "0001", [], [1000m])], ArrangementMath.FeesDiscounts(entity, month), payors));
        Assert.Equal([(600m, 60m), (400m, 80m)], result.Payors.Select(p => (p.Gross, p.Discounts)).ToArray());
        Assert.Equal(140m, result.Totals.Discounts);
    }

    [Fact]
    public async Task An_ended_standard_discount_leaves_no_inherited_discount_and_a_merge_keeps_the_survivor_s_own()
    {
        var (factory, api, ct) = await ApiAsync("pd_expired");
        await using var _ = factory;
        var client = await ClientAsync(api, "Empresa Fictícia Ltda", "11.222.333/0001-81", ct);
        var holdingPerson = (string)(await api.PostAsJsonAsync("/api/persons", new { kind = "Company", name = "Fictícia Holding S.A.", taxId = "12.ABC.345/01DE-35" }, ct)
            .OkAsync(ct, HttpStatusCode.Created))["id"]!;
        var office = await StaffReferences.OfficeAsync(api);
        var otherOffice = (string)(await api.PostAsJsonAsync("/api/reference-lists/offices", new { code = "TST-OF2", name = "Unidade fictícia 2" }, ct)
            .OkAsync(ct, HttpStatusCode.Created))["id"]!;
        var matter = await api.PostAsJsonAsync("/api/matters", new { officeId = office, clientId = (string)client["id"]!, title = "Consultoria Fictícia" }, ct).OkAsync(ct, HttpStatusCode.Created);
        var arrangement = await api.OwnArrangementAsync((string)matter["id"]!, ct);
        var saved = await api.PutAsJsonAsync($"/api/billing-arrangements/{arrangement["id"]}", new
        {
            version = (int)arrangement["version"]!,
            name = (string)arrangement["name"]!,
            feeTypeId = (string?)arrangement["feeType"]?["id"],
            currency = (string)arrangement["currency"]!,
            invoiceLanguage = (string)arrangement["invoiceLanguage"]!,
            payors = new object[]
            {
                new { personId = (string)client["person"]!["id"]!, share = 60m, overrides = new { discount = 5m, billingOfficeId = office } },
                new { personId = holdingPerson, share = 40m, overrides = new { discount = 20m, billingOfficeId = otherOffice } },
            },
            discounts = new object[] { new { label = "Desconto antigo", kind = "Percentage", value = 10m, toMonth = "2020-01-01" } },
        }, ct).OkAsync(ct);
        Assert.Equal((5m, "Payor"), ((decimal)saved["payors"]![0]!["effective"]!["discount"]!["percent"]!, (string)saved["payors"]![0]!["effective"]!["discount"]!["origin"]!));

        // The holding's Person is merged into the Client's: the survivor keeps its own 5% and its own billing office; the 20% and the other
        // office are recorded as discarded.
        await api.PostAsJsonAsync("/api/persons/merge", new
        {
            keepId = (string)client["person"]!["id"]!,
            mergeIds = new[] { holdingPerson },
            person = new { kind = "Company", name = "Empresa Fictícia Ltda", taxId = "11.222.333/0001-81" },
        }, ct).OkAsync(ct);
        var after = (await api.GetFromJsonAsync<JsonObject>($"/api/billing-arrangements/{arrangement["id"]}", ct))!;
        var payor = Assert.Single(after["payors"]!.AsArray())!;
        Assert.Equal((100m, 5m, office), ((decimal)payor["share"]!, (decimal)payor["overrides"]!["discount"]!, (string)payor["overrides"]!["billingOfficeId"]!));
        var history = (await api.GetFromJsonAsync<JsonArray>($"/api/billing-arrangements/{arrangement["id"]}/history", ct))!;
        var merged = (string)history.First(h => (string)h!["kind"]! == "PayorsMerged")!["detail"]!;
        Assert.Contains("discount 20.00% of the merged Payor discarded", merged);
        Assert.Contains($"billing office {otherOffice} of the merged Payor discarded; kept {office}", merged);

        // Without its own discount, a Payor inherits nothing: the only standard discount has ended.
        var current = (await api.GetFromJsonAsync<JsonObject>($"/api/billing-arrangements/{arrangement["id"]}", ct))!;
        var cleared = await api.PutAsJsonAsync($"/api/billing-arrangements/{arrangement["id"]}", new
        {
            version = (int)current["version"]!,
            name = (string)current["name"]!,
            feeTypeId = (string?)current["feeType"]?["id"],
            currency = (string)current["currency"]!,
            invoiceLanguage = (string)current["invoiceLanguage"]!,
            payors = current["payors"]!.AsArray().Select(p => new { personId = (string)p!["personId"]!, share = (decimal)p["share"]!, overrides = new { discount = (decimal?)null } }),
        }, ct).OkAsync(ct);
        var inherited = cleared["payors"]![0]!["effective"]!["discount"]!;
        Assert.Equal(((decimal?)null, "Arrangement"), ((decimal?)inherited["percent"], (string)inherited["origin"]!));
    }

    private static Task<HttpResponseMessage> Put(HttpClient api, JsonObject arrangement, string holding, decimal discount, CancellationToken ct) =>
        api.PutAsJsonAsync($"/api/billing-arrangements/{arrangement["id"]}", new
        {
            version = (int)arrangement["version"]!,
            name = (string)arrangement["name"]!,
            feeTypeId = (string?)arrangement["feeType"]?["id"],
            currency = (string)arrangement["currency"]!,
            invoiceLanguage = (string)arrangement["invoiceLanguage"]!,
            payors = new object[]
            {
                new { personId = (string)arrangement["payors"]![0]!["personId"]!, share = 60m },
                new { personId = holding, share = 40m, overrides = new { discount } },
            },
            discounts = new object[] { new { label = "Desconto contratual", kind = "Percentage", value = 10m } },
        }, ct);

    private static async Task<string> ProblemAsync(Task<HttpResponseMessage> call, CancellationToken ct)
    {
        var response = await call;
        var body = await response.Content.ReadAsStringAsync(ct);
        Assert.True(response.StatusCode == HttpStatusCode.UnprocessableEntity, body);
        var p = JsonNode.Parse(body)!["problems"]![0]!;
        return $"{p["path"]}:{p["code"]}";
    }

    private static Task<JsonObject> ClientAsync(HttpClient api, string name, string cnpj, CancellationToken ct) =>
        api.PostAsJsonAsync("/api/clients", new
        {
            person = new { kind = "Company", name, taxId = cnpj, addresses = new[] { new { street = "Rua Exemplo", municipalityCode = "3550308", main = true } } },
        }, ct).OkAsync(ct, HttpStatusCode.Created);

    private async Task<(ApiFactory Factory, HttpClient Api, CancellationToken Ct)> ApiAsync(string tenant)
    {
        var factory = new ApiFactory(database);
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<TenantProvisioner>().ProvisionAsync(tenant, "Synthetic Firm " + tenant, TestContext.Current.CancellationToken);
        }

        return (factory, factory.CreateClient().As("ana.admin", tenant, "tenant-admin", "user"), TestContext.Current.CancellationToken);
    }
}
