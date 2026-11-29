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

        var matter = await api.PostAsJsonAsync("/api/matters", new
        {
            clientId = (string)client["id"]!,
            title = "Consultoria",
            payors = new[] { new { personId, addressId = (string)billing["id"]!, share = 100m } },
        }, ct);
        Assert.Equal(HttpStatusCode.Created, matter.StatusCode);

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

        // The database itself refuses a Payor address that belongs to another Person (checked at commit): point the Payor at a
        // real second Person while keeping the first Person's address.
        var other = await api.PostAsJsonAsync("/api/clients", new
        {
            person = new { kind = "Company", name = "Outra Empresa Ltda", taxId = "12ABC34501DE35", addresses = new[] { new { street = "Rua Outra", municipalityCode = "3550308", main = true } } },
        }, ct);
        var otherPerson = Guid.Parse((string)(await other.Content.ReadFromJsonAsync<JsonObject>(ct))!["person"]!["id"]!);
        await using (var scope = factory.Services.CreateTenantScope("integrity"))
        {
            var db = scope.ServiceProvider.GetRequiredService<LegalDbContext>();
            var sql = db.IsOracle()
                ? $"UPDATE MATTER_PAYOR SET PERSON_ID = {Literal(db, otherPerson)}"
                : $"UPDATE matter_payor SET person_id = {Literal(db, otherPerson)}";
            var refused = await Record.ExceptionAsync(async () =>
            {
                await using var transaction = await db.Database.BeginTransactionAsync(ct);
                await db.Database.ExecuteSqlRawAsync(sql, ct);
                await transaction.CommitAsync(ct);
            });
            Assert.NotNull(refused);
            Assert.Contains(db.IsOracle() ? "FK_MATTER_PAYOR_PERSON_ADDRESS" : "fk_matter_payor_person_address", refused.ToString(), StringComparison.OrdinalIgnoreCase);
        }
    }

    private static string Literal(LegalDbContext db, Guid id) =>
        db.IsOracle() ? $"HEXTORAW('{Convert.ToHexString(id.ToByteArray())}')" : $"'{id}'";
}
