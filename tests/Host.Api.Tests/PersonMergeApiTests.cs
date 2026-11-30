using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using LegalDesk.Modules.Legal.Domain;
using LegalDesk.Modules.Legal.Infrastructure;
using LegalDesk.Platform.DataIssues.Contracts;
using LegalDesk.Platform.Tenancy;
using LegalDesk.Platform.Tenancy.Application;
using LegalDesk.Platform.Tenancy.Contracts;
using LegalDesk.TestSupport;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace LegalDesk.Host.Api.Tests;

/// <summary>The Person merge tool (ADR-0028). Synthetic data only.</summary>
public sealed class PersonMergeApiTests(DatabaseFixture database)
{
    private const string Cnpj = "11222333000181";

    [Fact]
    public async Task Merging_moves_Clients_Payors_and_addresses_to_the_kept_Person_and_leaves_a_tombstone()
    {
        var factory = new ApiFactory(database);
        var ct = TestContext.Current.CancellationToken;
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<TenantProvisioner>().ProvisionAsync("merge", "Synthetic Firm merge", ct);
        }
        var admin = factory.CreateClient().As("ana.admin", "merge", "tenant-admin", "user");
        var lawyer = factory.CreateClient().As("bruno.lawyer", "merge", "user");

        // Client A: the kept Person, with a main and a billing address.
        var clientA = await JsonAsync(await admin.PostAsJsonAsync("/api/clients", new
        {
            person = new
            {
                kind = "Company",
                name = "Indústria Exemplo Ltda",
                taxId = Cnpj,
                addresses = new object[] { new { street = "Rua Principal", municipalityCode = "3550308", main = true }, new { street = "Rua da Cobrança", municipalityCode = "3550308", main = false } },
            },
        }, ct), ct);
        var keptId = Guid.Parse((string)clientA["person"]!["id"]!);
        var billing = (string)clientA["person"]!["addresses"]!.AsArray().Single(a => (string)a!["street"]! == "Rua da Cobrança")!["id"]!;

        // Person B: a migrated duplicate with the same CNPJ and its own address, with its own Client.
        Guid mergedId, mergedAddress, mergedEmail;
        await using (var scope = factory.Services.CreateTenantScope("merge"))
        {
            var db = scope.ServiceProvider.GetRequiredService<LegalDbContext>();
            var b = Person.Create(new PersonData(PersonKind.Company, "INDUSTRIA EXEMPLO (COBRANCA)", TaxId: Cnpj, Email: "cobranca@exemplo.invalid",
                Addresses: [new AddressData("Avenida Secundária", Main: true)]), "migration", DateTimeOffset.UtcNow);
            db.Persons.Add(b);
            await db.SaveChangesAsync(ct);
            (mergedId, mergedAddress, mergedEmail) = (b.Id, b.Addresses.Single().Id, b.Emails.Single().Id);
            var issues = scope.ServiceProvider.GetRequiredService<IDataIssues>();
            await issues.SyncMigrationIssuesAsync("person", [keptId, mergedId],
                [new("person", keptId, "possible-duplicate", "p-1", Cnpj), new("person", mergedId, "possible-duplicate", "p-2", Cnpj)], ct);
        }
        var clientB = await JsonAsync(await admin.PostAsJsonAsync("/api/clients", new { personId = mergedId }, ct), ct);

        // One Matter paid by both: 60% A at its billing address, 40% B.
        var matter = await JsonAsync(await admin.PostAsJsonAsync("/api/matters", new { clientId = (string)clientA["id"]!, title = "Consultoria" }, ct), ct);
        var arrangement = await admin.OwnArrangementAsync((string)matter["id"]!, ct);
        await admin.PutPayorsAsync(arrangement,
            [new { personId = keptId, addressId = billing, share = 60m }, new { personId = mergedId, addressId = mergedAddress, share = 40m }], ct).OkAsync(ct);

        Assert.Equal(HttpStatusCode.Forbidden, (await lawyer.GetAsync($"/api/persons/merge-candidates?personId={keptId}", ct)).StatusCode);
        var candidates = (await admin.GetFromJsonAsync<JsonArray>($"/api/persons/merge-candidates?personId={mergedId}", ct))!;
        Assert.Equal(2, candidates.Count);
        Assert.All(candidates, c => Assert.Equal(1, (int)c!["payorOf"]!));

        // Keep A, with B's name and e-mail.
        var merged = await admin.PostAsJsonAsync("/api/persons/merge", new
        {
            keepId = keptId,
            mergeIds = new[] { mergedId },
            person = new { kind = "Company", name = "INDUSTRIA EXEMPLO (COBRANCA)", taxId = Cnpj, email = "cobranca@exemplo.invalid" },
        }, ct);
        Assert.Equal(HttpStatusCode.OK, merged.StatusCode);
        var kept = await JsonAsync(merged, ct);
        Assert.Equal("INDUSTRIA EXEMPLO (COBRANCA)", (string)kept["name"]!);
        Assert.Equal(3, kept["addresses"]!.AsArray().Count); // every address kept
        Assert.Single(kept["addresses"]!.AsArray(), a => (bool)a!["main"]!);
        // B's e-mail moved with its id (ADR-0035 §6) and is the main one, as chosen on the merge screen.
        var email = Assert.Single(kept["emails"]!.AsArray())!;
        Assert.Equal((mergedEmail.ToString(), "cobranca@exemplo.invalid", true), ((string)email["id"]!, (string)email["address"]!, (bool)email["main"]!));
        Assert.Equal("cobranca@exemplo.invalid", (string)kept["email"]!);

        var b2 = await admin.GetFromJsonAsync<JsonObject>($"/api/clients/{clientB["id"]}", ct);
        Assert.Equal(keptId.ToString(), (string)b2!["person"]!["id"]!); // B's Client is now a role of A
        var m2 = await admin.GetFromJsonAsync<JsonObject>($"/api/billing-arrangements/{arrangement["id"]}", ct);
        var payor = Assert.Single(m2!["payors"]!.AsArray())!; // one Payor of the arrangement, shares added (ADR-0045 §4)
        Assert.Equal((keptId.ToString(), 100m, billing), ((string)payor["personId"]!, (decimal)payor["share"]!, (string)payor["addressId"]!));

        await using (var scope = factory.Services.CreateTenantScope("merge"))
        {
            var db = scope.ServiceProvider.GetRequiredService<LegalDbContext>();
            Assert.Equal(keptId, (await db.Persons.AsNoTracking().SingleAsync(p => p.Id == mergedId, ct)).MergedIntoId);
            var record = await db.PersonMerges.AsNoTracking().SingleAsync(ct);
            Assert.Equal((keptId, mergedId), (record.KeptPersonId, record.MergedPersonId));
            Assert.Contains("Avenida Secundária", record.MergedIdentity); // what came from where
            var issues = scope.ServiceProvider.GetRequiredService<IDataIssues>();
            Assert.All((await issues.ForRecordAsync("person", keptId, ct)).Concat(await issues.ForRecordAsync("person", mergedId, ct)),
                i => Assert.Equal(DataIssueStatus.Resolved, i.Status));
        }

        Assert.Single((await admin.GetFromJsonAsync<JsonArray>($"/api/persons/merge-candidates?taxId={Cnpj}", ct))!);
        var again = await admin.PostAsJsonAsync("/api/persons/merge", new { keepId = keptId, mergeIds = new[] { mergedId }, person = new { kind = "Company", name = "X", taxId = Cnpj } }, ct);
        Assert.Contains("already-merged", await again.Content.ReadAsStringAsync(ct));
        // If Billing's move had not run (a failure after Legal's merge), the next read repairs it: the Payor goes to the kept Person.
        await using (var scope = factory.Services.CreateTenantScope("merge"))
        {
            var billingDb = scope.ServiceProvider.GetRequiredService<LegalDesk.Modules.Billing.Infrastructure.BillingDbContext>();
            var undo = billingDb.IsOracle()
                ? $"UPDATE BILLING_ARRANGEMENT_PAYOR SET PERSON_ID = HEXTORAW('{Convert.ToHexString(mergedId.ToByteArray())}')"
                : $"UPDATE billing_arrangement_payor SET person_id = '{mergedId}'";
            await billingDb.Database.ExecuteSqlRawAsync(undo, ct); // ids as literals only
        }

        var repaired = (await admin.GetFromJsonAsync<JsonObject>($"/api/billing-arrangements/{arrangement["id"]}", ct))!;
        Assert.Equal(keptId.ToString(), (string)Assert.Single(repaired["payors"]!.AsArray())!["personId"]!);
        m2 = repaired;

        var payTombstone = await admin.PutPayorsAsync(m2, [new { personId = mergedId, share = 100m }], ct);
        Assert.Contains("merged-person", await payTombstone.Content.ReadAsStringAsync(ct));
    }

    [Fact]
    public async Task A_merged_address_still_without_a_Municipality_takes_its_Data_Issue_to_the_kept_Person()
    {
        var factory = new ApiFactory(database);
        var ct = TestContext.Current.CancellationToken;
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<TenantProvisioner>().ProvisionAsync("merge_mun", "Synthetic Firm merge_mun", ct);
        }
        var admin = factory.CreateClient().As("ana.admin", "merge_mun", "tenant-admin", "user");

        // A: a Client with a Municipality. B: a migrated duplicate whose address matched none (ADR-0032), with that issue.
        var clientA = await JsonAsync(await admin.PostAsJsonAsync("/api/clients", new
        {
            person = new { kind = "Company", name = "Indústria Exemplo Ltda", taxId = Cnpj, addresses = new[] { new { street = "Rua Principal", municipalityCode = "3550308", main = true } } },
        }, ct), ct);
        var keptId = Guid.Parse((string)clientA["person"]!["id"]!);
        Guid mergedId;
        await using (var scope = factory.Services.CreateTenantScope("merge_mun"))
        {
            var db = scope.ServiceProvider.GetRequiredService<LegalDbContext>();
            var b = Person.Create(new PersonData(PersonKind.Company, "INDUSTRIA EXEMPLO", TaxId: Cnpj,
                Addresses: [new AddressData("Rua Antiga", City: "Vila Fictícia", State: "MG", Main: true)]), "migration", DateTimeOffset.UtcNow);
            db.Persons.Add(b);
            await db.SaveChangesAsync(ct);
            mergedId = b.Id;
            await scope.ServiceProvider.GetRequiredService<IDataIssues>().SyncMigrationIssuesAsync("person", [mergedId],
                [new("person", mergedId, "unknown-municipality", "a-2", "Vila Fictícia, MG")], ct);
        }

        var merged = await admin.PostAsJsonAsync("/api/persons/merge", new
        {
            keepId = keptId,
            mergeIds = new[] { mergedId },
            person = new { kind = "Company", name = "Indústria Exemplo Ltda", taxId = Cnpj },
        }, ct);
        Assert.Equal(HttpStatusCode.OK, merged.StatusCode);

        // The address moved without a Municipality, so the kept Person now has the open issue, with the legacy value.
        await using (var scope = factory.Services.CreateTenantScope("merge_mun"))
        {
            var issues = scope.ServiceProvider.GetRequiredService<IDataIssues>();
            var moved = Assert.Single(await issues.ForRecordAsync("person", keptId, ct), i => i.Code == "unknown-municipality");
            Assert.Equal((DataIssueStatus.Open, "a-2", "Vila Fictícia, MG"), (moved.Status, moved.LegacyId, moved.LegacyValue));
            Assert.All(await issues.ForRecordAsync("person", mergedId, ct), i => Assert.NotEqual(DataIssueStatus.Open, i.Status));
            Assert.Equal(1, (await scope.ServiceProvider.GetRequiredService<LegalDbContext>().Persons.AsNoTracking().SingleAsync(p => p.Id == keptId, ct)).OpenDataIssues);
        }
    }

    private static async Task<JsonObject> JsonAsync(HttpResponseMessage response, CancellationToken ct)
    {
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync(ct));
        return (await response.Content.ReadFromJsonAsync<JsonObject>(ct))!;
    }
}
