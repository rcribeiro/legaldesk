using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using LegalDesk.Platform.Tenancy;
using LegalDesk.Platform.Tenancy.Application;
using LegalDesk.TestSupport;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace LegalDesk.Host.Api.Tests;

/// <summary>Rate Tables, Matter Rate Terms and Clients' default tables (docs/specs/rates-and-valuation.md). Synthetic data only.</summary>
public sealed class RateTableApiTests(DatabaseFixture database)
{
    [Fact]
    public async Task A_Rate_Table_has_a_unique_code_a_fixed_currency_and_rates_by_Category_per_month()
    {
        var (factory, admin, ct) = await ApiAsync("rate_tables");
        await using var _ = factory;
        var adv = await CategoryAsync(admin, "ADV", ct);
        var sr = await CategoryAsync(admin, "SR", ct);

        var table = await admin.PostAsJsonAsync("/api/rate-tables", new { code = "PAD", name = "  Padrão  ", currency = "brl", effectiveFrom = "2026-01-01" }, ct)
            .OkAsync(ct, HttpStatusCode.Created);
        Assert.Equal(("Padrão", "BRL", "2026-01-01"), ((string)table["name"]!, (string)table["currency"]!, (string)table["latestVersion"]!));
        var id = (string)table["id"]!;

        Assert.Equal("code:duplicate-code", await ProblemAsync(admin.PostAsJsonAsync("/api/rate-tables", new { code = "pad", name = "Outra", currency = "BRL", effectiveFrom = "2026-01-01" }, ct), ct));
        // Billing takes ISO 4217 codes only: an active Tenant currency whose code is its ISO code (Indicators › Moedas).
        foreach (var refused in new[] { "R$", "XYZ", "GBP", "PX" })
        {
            Assert.Equal("currency:currency-unknown", await ProblemAsync(admin.PostAsJsonAsync("/api/rate-tables", new { code = "X", name = "X", currency = refused, effectiveFrom = "2026-01-01" }, ct), ct));
        }

        Assert.Equal("currency:required", await ProblemAsync(admin.PostAsJsonAsync("/api/rate-tables", new { code = "X", name = "X", currency = " ", effectiveFrom = "2026-01-01" }, ct), ct));
        // A seeded inactive one (GBP) is offered once a Tenant Admin activates it; a Tenant currency without an ISO code never is.
        var gbp = (await admin.GetFromJsonAsync<JsonArray>("/api/currencies", ct))!.Single(c => (string)c!["code"]! == "GBP")!;
        Assert.Equal((true, false), ((bool)gbp["isIso"]!, (bool)gbp["active"]!));
        await admin.PutAsJsonAsync("/api/currencies/GBP", new { version = 0, isoCode = "GBP", name = (string)gbp["name"]!, active = true }, ct).OkAsync(ct);
        await admin.PostAsJsonAsync("/api/currencies", new { code = "PX", name = "Moeda fictícia", active = true }, ct).OkAsync(ct, HttpStatusCode.Created);
        Assert.Equal("GBP", (string)(await admin.PostAsJsonAsync("/api/rate-tables", new { code = "LIB", name = "Libras", currency = "gbp", effectiveFrom = "2026-01-01" }, ct)
            .OkAsync(ct, HttpStatusCode.Created))["currency"]!);
        Assert.Equal("currency:currency-unknown", await ProblemAsync(admin.PostAsJsonAsync("/api/rate-tables", new { code = "X", name = "X", currency = "PX", effectiveFrom = "2026-01-01" }, ct), ct));

        // "Confirmar moeda" is for a table the Pre-load flagged only: refused otherwise, then an active ISO currency, once.
        Assert.Equal("currency:currency-already-confirmed", await ProblemAsync(admin.PostAsJsonAsync($"/api/rate-tables/{id}/confirm-currency", new { version = (int)table["version"]!, currency = "BRL" }, ct), ct));
        await using (var scope = factory.Services.CreateTenantScope("rate_tables"))
        {
            var db = scope.ServiceProvider.GetRequiredService<LegalDesk.Modules.Billing.Infrastructure.BillingDbContext>();
            (await db.RateTables.SingleAsync(t => t.Id == Guid.Parse(id), ct)).MarkCurrencyUnconfirmed();
            await db.SaveChangesAsync(ct);
        }

        table = (await admin.GetFromJsonAsync<JsonObject>($"/api/rate-tables/{id}", ct))!;
        Assert.Equal("Unconfirmed", (string)table["currencyCheck"]!);
        Assert.Equal("currency:currency-unknown", await ProblemAsync(admin.PostAsJsonAsync($"/api/rate-tables/{id}/confirm-currency", new { version = (int)table["version"]!, currency = "XYZ" }, ct), ct));
        table = await admin.PostAsJsonAsync($"/api/rate-tables/{id}/confirm-currency", new { version = (int)table["version"]!, currency = "brl" }, ct).OkAsync(ct);
        Assert.Equal(("BRL", "Confirmed"), ((string)table["currency"]!, (string)table["currencyCheck"]!));

        // The first version's rates, then a second version from 2027-01.
        table = await admin.PutAsJsonAsync($"/api/rate-tables/{id}/versions/2026-01", new { version = (int)table["version"]!, rates = new[] { new { categoryId = adv, rate = 400m }, new { categoryId = sr, rate = 600m } } }, ct).OkAsync(ct);
        table = await admin.PutAsJsonAsync($"/api/rate-tables/{id}/versions/2027-01", new { version = (int)table["version"]!, rates = new[] { new { categoryId = adv, rate = 450.5m } } }, ct).OkAsync(ct);
        Assert.Equal("2027-01-01", (string)table["latestVersion"]!);
        var versions = table["versions"]!.AsArray();
        Assert.Equal(["2027-01-01", "2026-01-01"], versions.Select(v => (string)v!["effectiveFrom"]!).ToArray());
        Assert.Equal(450.5m, (decimal)versions[0]!["rates"]!.AsArray().Single()!["rate"]!);

        // A negative rate or more than four decimals is refused; a stale version too.
        Assert.Equal("rates[0].rate:invalid-rate", await ProblemAsync(admin.PutAsJsonAsync($"/api/rate-tables/{id}/versions/2027-01", new { version = (int)table["version"]!, rates = new[] { new { categoryId = adv, rate = -1m } } }, ct), ct));
        Assert.Equal("rates[0].rate:invalid-rate", await ProblemAsync(admin.PutAsJsonAsync($"/api/rate-tables/{id}/versions/2027-01", new { version = (int)table["version"]!, rates = new[] { new { categoryId = adv, rate = 1.23456m } } }, ct), ct));
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PutAsJsonAsync($"/api/rate-tables/{id}/versions/2027-01", new { version = 0, rates = Array.Empty<object>() }, ct)).StatusCode);

        // Removing a version leaves the previous one in force; the last one can't go.
        table = await admin.DeleteAsync($"/api/rate-tables/{id}/versions/2027-01?version={(int)table["version"]!}", ct).OkAsync(ct);
        Assert.Equal("2026-01-01", (string)table["latestVersion"]!);
        Assert.Equal("effectiveFrom:last-version", await ProblemAsync(admin.DeleteAsync($"/api/rate-tables/{id}/versions/2026-01?version={(int)table["version"]!}", ct), ct));

        var history = (await admin.GetFromJsonAsync<JsonArray>($"/api/rate-tables/{id}/history", ct))!;
        Assert.Equal(["VersionRemoved", "VersionSaved", "VersionSaved", "Updated", "Created"], history.Select(h => (string)h!["kind"]!).ToArray());
        Assert.Contains("currency: BRL → BRL (confirmed)", (string)history[3]!["detail"]!, StringComparison.Ordinal);
        Assert.Contains("rate.ADV:  → 400", (string)history[2]!["detail"]!, StringComparison.Ordinal);

        // The list filters by currency and exports one column per Category.
        Assert.Single((await admin.GetFromJsonAsync<JsonArray>("/api/rate-tables?f=currency:eq:BRL", ct))!);
        var csv = await admin.ExportStringAsync("rate-tables", "sort=code", ct);
        Assert.Contains("rate_ADV", csv, StringComparison.Ordinal);
        Assert.Contains("400", csv, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_Matter_takes_its_Clients_default_table_and_keeps_its_terms_by_month()
    {
        var (factory, admin, ct) = await ApiAsync("rate_terms");
        await using var _ = factory;
        var pad = (string)(await admin.PostAsJsonAsync("/api/rate-tables", new { code = "PAD", name = "Padrão", currency = "BRL", effectiveFrom = "2026-01-01" }, ct).OkAsync(ct, HttpStatusCode.Created))["id"]!;
        var esp = (string)(await admin.PostAsJsonAsync("/api/rate-tables", new { code = "ESP", name = "Especial", currency = "BRL", effectiveFrom = "2026-01-01" }, ct).OkAsync(ct, HttpStatusCode.Created))["id"]!;
        var client = await admin.PostAsJsonAsync("/api/clients", new
        {
            person = new { kind = "Company", name = "Empresa Fictícia Ltda", taxId = "11.222.333/0001-81", addresses = new[] { new { street = "Rua Exemplo", municipalityCode = "3550308", main = true } } },
        }, ct).OkAsync(ct, HttpStatusCode.Created);
        var clientId = (string)client["id"]!;

        var clientDefault = (await admin.GetFromJsonAsync<JsonObject>($"/api/clients/{clientId}/rate-default", ct))!;
        Assert.Null(clientDefault["rateTable"]);
        await admin.PutAsJsonAsync($"/api/clients/{clientId}/rate-default", new { version = 0, rateTableId = pad }, ct).OkAsync(ct);

        var matter = await admin.PostAsJsonAsync("/api/matters", new { clientId, title = "Consultoria Fictícia", openedOn = "2026-03-10" }, ct).OkAsync(ct, HttpStatusCode.Created);
        var matterId = (string)matter["id"]!;
        Task<HttpResponseMessage> PutTermsAsync(object body) => admin.PutAsJsonAsync($"/api/matters/{matterId}/rate-terms", body, ct);
        var terms = (await admin.GetFromJsonAsync<JsonObject>($"/api/matters/{matterId}/rate-terms", ct))!;
        var first = terms["terms"]!.AsArray().Single()!;
        Assert.Equal(("2026-03-01", "PAD", "None"), ((string)first["effectiveFrom"]!, (string)first["rateTable"]!["code"]!, (string)first["hourlyTariff"]!));
        Assert.Equal("PAD", (string)terms["clientDefault"]!["code"]!);

        // Sending terms without a stored row the User never loaded is a conflict, never a silent delete.
        Assert.Equal(HttpStatusCode.Conflict, (await PutTermsAsync(new { terms = new[] { new { effectiveFrom = "2026-11-01", rateTableId = esp } } })).StatusCode);

        // From 2026-11 a flat rate on another table; a flat rate needs its amount, and two rows can't share a month.
        object Row(JsonNode? row) => new { id = (string)row!["id"]!, version = (int)row["version"]!, effectiveFrom = (string)row["effectiveFrom"]!, rateTableId = (string)row["rateTable"]!["id"]!, hourlyTariff = (string)row["hourlyTariff"]!, tariffAmount = (decimal?)row["tariffAmount"], inheritParentRules = true };
        Assert.Equal("terms[1].tariffAmount:required", await ProblemAsync(admin.PutAsJsonAsync($"/api/matters/{matterId}/rate-terms",
            new { terms = new[] { Row(first), new { effectiveFrom = "2026-11-01", rateTableId = esp, hourlyTariff = "Flat" } } }, ct), ct));
        Assert.Equal("terms[1].effectiveFrom:duplicate-month", await ProblemAsync(admin.PutAsJsonAsync($"/api/matters/{matterId}/rate-terms",
            new { terms = new object[] { Row(first), new { effectiveFrom = "2026-03-01", rateTableId = esp } } }, ct), ct));
        terms = await admin.PutAsJsonAsync($"/api/matters/{matterId}/rate-terms",
            new { terms = new object[] { Row(first), new { effectiveFrom = "2026-11-01", rateTableId = esp, hourlyTariff = "Flat", tariffAmount = 500m } } }, ct).OkAsync(ct);
        Assert.Equal(["PAD", "ESP"], terms["terms"]!.AsArray().Select(t => (string)t!["rateTable"]!["code"]!).ToArray());
        Assert.Equal(500m, (decimal)terms["terms"]![1]!["tariffAmount"]!);

        // An inactive table can't be chosen for new terms, but the rows that use it stay.
        var espTable = (await admin.GetFromJsonAsync<JsonObject>($"/api/rate-tables/{esp}", ct))!;
        await admin.PutAsJsonAsync($"/api/rate-tables/{esp}", new { version = (int)espTable["version"]!, code = "ESP", name = "Especial", active = false }, ct).OkAsync(ct);
        var rows = terms["terms"]!.AsArray();
        Assert.Equal("terms[2].rateTableId:inactive-table", await ProblemAsync(admin.PutAsJsonAsync($"/api/matters/{matterId}/rate-terms",
            new { terms = new object[] { Row(rows[0]), Row(rows[1]), new { effectiveFrom = "2027-01-01", rateTableId = esp } } }, ct), ct));

        var history = (await admin.GetFromJsonAsync<JsonArray>($"/api/matters/{matterId}/rate-terms/history", ct))!;
        Assert.Equal(["Created", "Created"], history.Select(h => (string)h!["kind"]!).ToArray());
    }

    [Fact]
    public async Task Only_Profiles_with_the_rates_Permissions_read_or_change_rates_and_a_lawyer_never_sees_them()
    {
        var (factory, admin, ct) = await ApiAsync("rate_perm");
        await using var _ = factory;
        var lawyer = factory.CreateClient().As("bruno.lawyer", "rate_perm", "user");
        Assert.Equal(HttpStatusCode.Forbidden, (await lawyer.GetAsync("/api/rate-tables", ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await lawyer.PostAsJsonAsync("/api/rate-tables", new { code = "X", name = "X", currency = "BRL", effectiveFrom = "2026-01-01" }, ct)).StatusCode);

        // Data Issues of rates and valuations carry legacy rates: a lawyer can't read them, a Tenant Admin can.
        var someId = Guid.NewGuid();
        Assert.Equal(HttpStatusCode.Forbidden, (await lawyer.GetAsync($"/api/data-issues/record/time-entry-valuation/{someId}", ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await lawyer.GetAsync($"/api/data-issues/record/rate-rule/{someId}", ct)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await admin.GetAsync($"/api/data-issues/record/time-entry-valuation/{someId}", ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await lawyer.GetAsync("/api/migration/valuation-parity", ct)).StatusCode);

        var profiles = (await admin.GetFromJsonAsync<JsonArray>("/api/access/profiles", ct))!;
        string[] Permissions(string key) => [.. profiles.Single(p => (string?)p!["builtInKey"] == key)!["permissions"]!.AsArray().Select(p => (string)p!)];
        Assert.Subset(Permissions("billing-admin").ToHashSet(), new HashSet<string> { "rates.view", "rates.edit", "billing.view-amounts" });
        Assert.Subset(Permissions("billing-clerk").ToHashSet(), new HashSet<string> { "rates.view", "rates.edit", "billing.view-amounts" });
        Assert.Contains("rates.view", Permissions("partner"));
        Assert.DoesNotContain("rates.edit", Permissions("partner"));
        Assert.Contains("billing.view-amounts", Permissions("finance-admin"));
        Assert.DoesNotContain("rates.view", Permissions("finance-admin"));

        // The Sócio revisor reads but doesn't change.
        var partner = profiles.Single(p => (string?)p!["builtInKey"] == "partner")!;
        (await admin.PutAsJsonAsync("/api/access/users/carla.partner/profiles", new { profileIds = new[] { (string)partner["id"]! } }, ct)).EnsureSuccessStatusCode();
        var carla = factory.CreateClient().As("carla.partner", "rate_perm", "user");
        Assert.Equal(HttpStatusCode.OK, (await carla.GetAsync("/api/rate-tables", ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await carla.PostAsJsonAsync("/api/rate-tables", new { code = "X", name = "X", currency = "BRL", effectiveFrom = "2026-01-01" }, ct)).StatusCode);
    }

    private static async Task<string> CategoryAsync(HttpClient api, string code, CancellationToken ct) =>
        (string)(await api.PostAsJsonAsync("/api/professional-categories", new { code, name = "Categoria " + code }, ct).OkAsync(ct, HttpStatusCode.Created))["id"]!;

    private static async Task<string> ProblemAsync(Task<HttpResponseMessage> call, CancellationToken ct)
    {
        var response = await call;
        var body = await response.Content.ReadAsStringAsync(ct);
        Assert.True(response.StatusCode == HttpStatusCode.UnprocessableEntity, $"{(int)response.StatusCode}: {body}");
        var problem = JsonNode.Parse(body)!["problems"]!.AsArray().First()!;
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
