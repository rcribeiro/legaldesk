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
/// An arrangement's discounts, Matter discounts and presentation (docs/specs/billing-arrangements.md §3, §5; examples 11-13,
/// plan step 5), and the terms PrebillMath reads from them. Synthetic data only.
/// </summary>
public sealed class ArrangementDiscountsApiTests(DatabaseFixture database)
{
    [Fact]
    public async Task Example_11_the_standard_discount_and_a_Matter_discount_reach_the_money_function_as_SISJURI_computes_them()
    {
        var (factory, api, ct) = await ApiAsync("disc_sisjuri");
        await using var _ = factory;
        var client = await ClientAsync(api, ct);
        var a = (string)(await MatterAsync(api, client, "A", ct))["id"]!;
        var b = (string)(await MatterAsync(api, client, "B", ct))["id"]!;
        var arrangement = await api.OwnArrangementAsync(a, ct);
        await api.PostAsJsonAsync($"/api/matters/{b}/billing-coverage/move", new
        {
            itemKind = "Fees",
            arrangementId = (string)arrangement["id"]!,
            fromMonth = "2026-12-01",
            reason = "Faturados juntos",
        }, ct).OkAsync(ct);
        arrangement = (await api.GetFromJsonAsync<JsonObject>($"/api/billing-arrangements/{arrangement["id"]}", ct))!;

        // Matter A's fees row carries 10%; a Matter discount on an expenses row is refused.
        var rows = arrangement["coverage"]!.AsArray().Select(c => new
        {
            matterId = (string)c!["matterId"]!,
            itemKind = (string)c["itemKind"]!,
            fromMonth = (string)c["fromMonth"]!,
            toMonth = (string?)c["toMonth"],
            matterDiscountPercent = (string)c["matterId"]! == a && (string)c["itemKind"]! is "Fees" or "Expenses" ? 10m : (decimal?)null,
        }).ToList();
        var refused = await api.PutAsJsonAsync($"/api/billing-arrangements/{arrangement["id"]}/coverage", new { version = (int)arrangement["version"]!, coverage = rows }, ct);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, refused.StatusCode);
        Assert.Contains("fees-only", await refused.Content.ReadAsStringAsync(ct), StringComparison.Ordinal);
        var feesOnly = rows.Select(r => r.itemKind == "Fees" ? r : r with { matterDiscountPercent = null }).ToList();
        arrangement = await api.PutAsJsonAsync($"/api/billing-arrangements/{arrangement["id"]}/coverage", new { version = (int)arrangement["version"]!, coverage = feesOnly }, ct).OkAsync(ct);
        Assert.Equal(10m, (decimal)arrangement["coverage"]!.AsArray().Single(c => (string)c!["matterId"]! == a && (string)c["itemKind"]! == "Fees")!["matterDiscountPercent"]!);

        // Standard discount 5% first, then an expenses discount (example 12), which never touches fees.
        var saved = await PutAsync(api, arrangement, new object[]
        {
            new { label = "Desconto contratual", kind = "Percentage", value = 5m },
            new { label = "Desconto fidelidade", kind = "FixedAmount", value = 300m, appliesTo = new[] { "Expenses" }, fromMonth = "2026-11-01", toMonth = "2027-10-01" },
        }, null, ct).OkAsync(ct);
        var discounts = saved["discounts"]!.AsArray();
        Assert.Equal([true, false], discounts.Select(d => (bool)d!["standard"]!).ToArray());
        Assert.Contains("Desconto contratual 5.00%", (string)(await api.GetFromJsonAsync<JsonArray>($"/api/billing-arrangements/{arrangement["id"]}/history", ct))![0]!["detail"]!);

        await using var scope = factory.Services.CreateTenantScope("disc_sisjuri");
        var db = scope.ServiceProvider.GetRequiredService<BillingDbContext>();
        var entity = await db.Arrangements.Include(x => x.Coverage).SingleAsync(x => x.Id == Guid.Parse((string)arrangement["id"]!), ct);
        var terms = ArrangementMath.FeesDiscounts(entity, new DateOnly(2026, 11, 1));
        Assert.Equal(("Percentage", 5m, true), (Assert.Single(terms).Kind.ToString(), terms[0].Value, terms[0].Standard));
        var result = PrebillMath.Compute(new PrebillMathInput(
            [new MathMatter(Guid.Parse(a), "A", [], [10_000m], entity.Coverage.Single(c => c.MatterId == Guid.Parse(a) && c.ItemKind == LegalDesk.Modules.Billing.Contracts.ItemKind.Fees).MatterDiscountPercent),
             new MathMatter(Guid.Parse(b), "B", [], [5_000m])],
            terms, [new MathPayor(Guid.NewGuid(), 100m)]));
        Assert.Equal([1000m, 250m], result.Discounts.Select(d => d.Amount).ToArray());

        // The standard discount is the first one in force in the month: an ended discount first in the list is skipped.
        var current = (await api.GetFromJsonAsync<JsonObject>($"/api/billing-arrangements/{arrangement["id"]}", ct))!;
        await PutAsync(api, current, new object[]
        {
            new { label = "Desconto antigo", kind = "Percentage", value = 20m, toMonth = "2026-10-01" },
            new { label = "Desconto contratual", kind = "Percentage", value = 5m },
        }, null, ct).OkAsync(ct);
        db.ChangeTracker.Clear();
        var reloaded = await db.Arrangements.SingleAsync(x => x.Id == entity.Id, ct);
        Assert.Equal(("Desconto antigo", 20m), (reloaded.StandardDiscountIn(new DateOnly(2026, 10, 1))!.Label, reloaded.StandardDiscountIn(new DateOnly(2026, 10, 1))!.Value));
        Assert.Equal(("Desconto contratual", 5m), (reloaded.StandardDiscountIn(new DateOnly(2026, 11, 1))!.Label, reloaded.StandardDiscountIn(new DateOnly(2026, 11, 1))!.Value));
        Assert.Equal([5m], ArrangementMath.FeesDiscounts(reloaded, new DateOnly(2026, 11, 1)).Where(d => d.Standard).Select(d => d.Value).ToArray());
    }

    [Fact]
    public async Task Discounts_are_validated_and_presentation_as_one_Matter_names_a_covered_Matter_or_a_title()
    {
        var (factory, api, ct) = await ApiAsync("disc_rules");
        await using var _ = factory;
        var client = await ClientAsync(api, ct);
        var matter = (string)(await MatterAsync(api, client, "Consultoria Tributária", ct))["id"]!;
        var arrangement = await api.OwnArrangementAsync(matter, ct);

        async Task<string> ProblemAsync(object[]? discounts, object? presentation)
        {
            var response = await PutAsync(api, arrangement, discounts, presentation, ct);
            var body = await response.Content.ReadAsStringAsync(ct);
            Assert.True(response.StatusCode == HttpStatusCode.UnprocessableEntity, body);
            var p = JsonNode.Parse(body)!["problems"]![0]!;
            return $"{p["path"]}:{p["code"]}";
        }

        Assert.Equal("discounts[0].label:required", await ProblemAsync([new { label = " ", kind = "Percentage", value = 10m }], null));
        Assert.Equal("discounts[0].value:invalid-value", await ProblemAsync([new { label = "X", kind = "Percentage", value = 100.01m }], null));
        Assert.Equal("discounts[0].value:invalid-value", await ProblemAsync([new { label = "X", kind = "FixedAmount", value = -1m }], null));
        Assert.Equal("discounts[0].matterIds:matter-not-covered", await ProblemAsync([new { label = "X", kind = "Percentage", value = 1m, matterIds = new[] { Guid.NewGuid() } }], null));
        Assert.Equal("presentedAsTitle:required", await ProblemAsync(null, new { mode = "AsOneMatter" }));

        // Example 13: presented as one under a typed title.
        var saved = await PutAsync(api, arrangement, null, new { mode = "AsOneMatter", presentedAsTitle = "Consultoria Geral", showLineMatter = true }, ct).OkAsync(ct);
        Assert.Equal(("AsOneMatter", "Consultoria Geral", true),
            ((string)saved["presentation"]!["mode"]!, (string)saved["presentation"]!["presentedAsTitle"]!, (bool)saved["presentation"]!["showLineMatter"]!));
        var lead = await PutAsync(api, saved, null, new { mode = "AsOneMatter", presentedAsMatterId = matter }, ct).OkAsync(ct);
        Assert.Equal((matter, (string?)null), ((string)lead["presentation"]!["presentedAsMatterId"]!, (string?)lead["presentation"]!["presentedAsTitle"]));
    }

    private static Task<HttpResponseMessage> PutAsync(HttpClient api, JsonObject arrangement, object[]? discounts, object? presentation, CancellationToken ct) =>
        api.PutAsJsonAsync($"/api/billing-arrangements/{arrangement["id"]}", new
        {
            version = (int)arrangement["version"]!,
            name = (string)arrangement["name"]!,
            feeTypeId = (string?)arrangement["feeType"]?["id"],
            currency = (string)arrangement["currency"]!,
            invoiceLanguage = (string)arrangement["invoiceLanguage"]!,
            payors = arrangement["payors"]!.AsArray().Select(p => new { personId = (string)p!["personId"]!, share = (decimal)p["share"]! }),
            discounts,
            presentation,
        }, ct);

    private static Task<JsonObject> ClientAsync(HttpClient api, CancellationToken ct) =>
        api.PostAsJsonAsync("/api/clients", new
        {
            person = new { kind = "Company", name = "Empresa Fictícia Ltda", taxId = "11.222.333/0001-81", addresses = new[] { new { street = "Rua Exemplo", municipalityCode = "3550308", main = true } } },
        }, ct).OkAsync(ct, HttpStatusCode.Created);

    private static async Task<JsonObject> MatterAsync(HttpClient api, JsonObject client, string title, CancellationToken ct) =>
        await api.PostAsJsonAsync("/api/matters", new { officeId = await StaffReferences.OfficeAsync(api), clientId = (string)client["id"]!, title, openedOn = "2026-11-03" }, ct).OkAsync(ct, HttpStatusCode.Created);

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
