using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using LegalDesk.Modules.Legal.Infrastructure;
using LegalDesk.Platform.Tenancy;
using LegalDesk.Platform.Tenancy.Application;
using LegalDesk.Platform.Tenancy.Contracts;
using LegalDesk.TestSupport;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace LegalDesk.Host.Api.Tests;

/// <summary>Referential integrity of Clients and Matters (foreign keys, not only application checks). Synthetic data only.</summary>
public sealed class IntegrityApiTests(DatabaseFixture database)
{
    [Fact]
    public async Task A_Payor_bills_only_to_its_own_address_and_that_address_cannot_be_removed_while_used()
    {
        var factory = new ApiFactory(database);
        var ct = TestContext.Current.CancellationToken;
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<TenantProvisioner>().ProvisionAsync("integrity", "Synthetic Firm integrity", ct);
        }
        var api = factory.CreateClient().As("ana.admin", "integrity", "tenant-admin", "user");

        // A Client whose Person has a main address and a billing address.
        var created = await api.PostAsJsonAsync("/api/clients", new
        {
            person = new
            {
                kind = "Company",
                name = "Empresa Integridade Ltda",
                taxId = "11222333000181",
                addresses = new object[] { new { street = "Rua Principal", municipalityCode = "3550308", main = true }, new { street = "Rua da Cobrança", municipalityCode = "3550308", main = false } },
            },
        }, ct);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var client = (await created.Content.ReadFromJsonAsync<JsonObject>(ct))!;
        var personId = (string)client["person"]!["id"]!;
        var billing = client["person"]!["addresses"]!.AsArray().Single(a => (string)a!["street"]! == "Rua da Cobrança")!;

        var matter = await api.PostAsJsonAsync("/api/matters", new { clientId = (string)client["id"]!, title = "Consultoria" }, ct).OkAsync(ct, HttpStatusCode.Created);
        var arrangement = await api.OwnArrangementAsync((string)matter["id"]!, ct);
        arrangement = await api.PutPayorsAsync(arrangement, [new { personId, addressId = (string)billing["id"]!, share = 100m }], ct).OkAsync(ct);

        // Removing the billing address from the Client is refused with a clear reason, not a database error.
        var main = client["person"]!["addresses"]!.AsArray().Single(a => (bool)a!["main"]!)!;
        var removed = await api.PutAsJsonAsync($"/api/clients/{client["id"]}", new
        {
            version = (int)client["version"]!,
            personVersion = (int)client["person"]!["version"]!,
            person = new { kind = "Company", name = "Empresa Integridade Ltda", taxId = "11222333000181", addresses = new[] { new { id = (string)main["id"]!, street = "Rua Principal", municipalityCode = "3550308", main = true } } },
            stage = "Active",
            openedOn = (string)client["openedOn"]!,
            acceptsNewMatters = true,
            confidential = false,
        }, ct);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, removed.StatusCode);
        Assert.Contains("address-in-use", await removed.Content.ReadAsStringAsync(ct));

        // A Payor can't bill to another Person's address (checked on save, ADR-0045 §4).
        var other = await api.PostAsJsonAsync("/api/clients", new
        {
            person = new { kind = "Company", name = "Outra Empresa Ltda", taxId = "12ABC34501DE35", addresses = new[] { new { street = "Rua Outra", municipalityCode = "3550308", main = true } } },
        }, ct).OkAsync(ct, HttpStatusCode.Created);
        var refusedPayor = await api.PutPayorsAsync(arrangement, [new { personId = (string)other["person"]!["id"]!, addressId = (string)billing["id"]!, share = 100m }], ct);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, refusedPayor.StatusCode);
        Assert.Contains("payors[0].addressId", await refusedPayor.Content.ReadAsStringAsync(ct));

        // The database itself refuses removing an address a Payor bills to (a foreign key across modules, ADR-0031).
        await using (var scope = factory.Services.CreateTenantScope("integrity"))
        {
            var db = scope.ServiceProvider.GetRequiredService<LegalDbContext>();
            var sql = db.IsOracle()
                ? $"DELETE FROM PERSON_ADDRESS WHERE ID = {Literal(db, Guid.Parse((string)billing["id"]!))}"
                : $"DELETE FROM person_address WHERE id = {Literal(db, Guid.Parse((string)billing["id"]!))}";
            var refused = await Record.ExceptionAsync(() => db.Database.ExecuteSqlRawAsync(sql, ct));
            Assert.NotNull(refused);
            Assert.Contains(db.IsOracle() ? "FK_BILLING_ARRANGEMENT_PAYOR_ADDRESS" : "fk_billing_arrangement_payor_address", refused.ToString(), StringComparison.OrdinalIgnoreCase);
        }
    }

    private static string Literal(LegalDbContext db, Guid id) =>
        db.IsOracle() ? $"HEXTORAW('{Convert.ToHexString(id.ToByteArray())}')" : $"'{id}'";
}
