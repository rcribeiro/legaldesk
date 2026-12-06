using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using LegalDesk.Modules.Legal.Domain;
using LegalDesk.Modules.Legal.Infrastructure;
using LegalDesk.Platform.DataIssues.Contracts;
using LegalDesk.Platform.Localities.Infrastructure;
using LegalDesk.Platform.Tenancy;
using LegalDesk.Platform.Tenancy.Application;
using LegalDesk.TestSupport;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using Microsoft.Extensions.DependencyInjection;

namespace LegalDesk.Host.Api.Tests;

/// <summary>
/// IBGE Municipalities (ADR-0032): the reference data every Tenant gets, its search, and Brazilian addresses that point at
/// it, checked by the application and by the database (ADR-0031). Municipality names and codes are public data.
/// </summary>
public sealed class LocalityApiTests(DatabaseFixture database)
{
    [Fact]
    public async Task Every_Tenant_gets_the_states_countries_and_Municipalities_of_the_IBGE_release()
    {
        var (api, _) = await ClientAsync("loc_data");
        var ct = TestContext.Current.CancellationToken;

        var states = (await api.GetFromJsonAsync<JsonArray>("/api/localities/states", ct))!;
        Assert.Equal(27, states.Count);
        Assert.Contains(states, s => (string)s!["uf"]! == "SP" && (string)s["ibgeCode"]! == "35" && (string)s["name"]! == "São Paulo");

        var countries = (await api.GetFromJsonAsync<JsonArray>("/api/localities/countries", ct))!;
        Assert.Equal(249, countries.Count);
        Assert.Contains(countries, c => (string)c!["isoCode"]! == "BR" && (string)c["name"]! == "Brasil");

        var saoPaulo = (await api.GetFromJsonAsync<JsonObject>("/api/localities/municipalities/3550308", ct))!;
        Assert.Equal(("São Paulo", "SP", true), ((string)saoPaulo["name"]!, (string)saoPaulo["uf"]!, (bool)saoPaulo["active"]!));
        Assert.Equal(HttpStatusCode.NotFound, (await api.GetAsync("/api/localities/municipalities/9999999", ct)).StatusCode);
    }

    [Fact]
    public async Task Municipalities_are_found_by_name_ignoring_case_and_accents_within_a_state()
    {
        var (api, _) = await ClientAsync("loc_search");
        var ct = TestContext.Current.CancellationToken;

        var inSp = await SearchAsync(api, "?uf=SP&search=sao%20jose", ct);
        Assert.NotEmpty(inSp);
        Assert.All(inSp, m => Assert.Equal("SP", (string)m!["uf"]!));
        Assert.All(inSp, m => Assert.StartsWith("São José", (string)m!["name"]!, StringComparison.Ordinal)); // prefix matches first
        Assert.Contains(inSp, m => (string)m!["ibgeCode"]! == "3549904"); // São José dos Campos

        // Accents and case in the query don't matter; the whole country is searched without a UF; names starting with the
        // query come before names containing it.
        var anywhere = await SearchAsync(api, "?search=BRASÍLIA", ct);
        Assert.Equal("5300108", (string)anywhere[0]!["ibgeCode"]!);
        var campinas = await SearchAsync(api, "?uf=sp&search=campinas&limit=5", ct);
        Assert.Equal("3509502", (string)campinas[0]!["ibgeCode"]!); // Campinas before e.g. Campinas do Sul (RS) or names containing it

        // LIKE wildcards in the query are text, not patterns.
        var wildcards = await SearchAsync(api, "?uf=SP&search=%25paulo_", ct);
        Assert.NotEmpty(wildcards);
        Assert.All(wildcards, m => Assert.Contains("Paulo", (string)m!["name"]!, StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_Brazilian_address_needs_a_known_Municipality_and_shows_its_name_and_state()
    {
        var (api, _) = await ClientAsync("loc_client");
        var ct = TestContext.Current.CancellationToken;

        var missing = await api.PostAsJsonAsync("/api/clients", Company("11.222.333/0001-81", new { street = "Rua Exemplo", city = "São Paulo", state = "SP", main = true }), ct);
        Assert.Equal("person.addresses[0].municipalityCode:required", Problem(await missing.Content.ReadFromJsonAsync<JsonObject>(ct)));

        var unknown = await api.PostAsJsonAsync("/api/clients", Company("11.222.333/0001-81", new { street = "Rua Exemplo", municipalityCode = "9999999", main = true }), ct);
        Assert.Equal("person.addresses[0].municipalityCode:unknown-municipality", Problem(await unknown.Content.ReadFromJsonAsync<JsonObject>(ct)));

        var created = await api.PostAsJsonAsync("/api/clients", Company("11.222.333/0001-81", new { street = "Rua Exemplo", city = "Typo City", municipalityCode = "3509502", main = true }), ct);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var address = (await created.Content.ReadFromJsonAsync<JsonObject>(ct))!["person"]!["addresses"]![0]!;
        Assert.Equal(("3509502", "Campinas", "SP"), ((string)address["municipalityCode"]!, (string)address["city"]!, (string)address["state"]!));

        // A foreign address keeps free-text city and region, and needs no Municipality.
        var foreign = await api.PostAsJsonAsync("/api/clients", new
        {
            person = new { kind = "Foreign", name = "Example Corp", addresses = new[] { new { street = "1 Example Plaza", city = "Springfield", state = "IL", country = "US", main = true } } },
        }, ct);
        Assert.Equal(HttpStatusCode.Created, foreign.StatusCode);
        var foreignAddress = (await foreign.Content.ReadFromJsonAsync<JsonObject>(ct))!["person"]!["addresses"]![0]!;
        Assert.Equal(("Springfield", "IL"), ((string)foreignAddress["city"]!, (string)foreignAddress["state"]!));
        Assert.Null(foreignAddress["municipalityCode"]);

        var noCountry = await api.PostAsJsonAsync("/api/clients", new
        {
            person = new { kind = "Foreign", name = "Nowhere Corp", addresses = new[] { new { street = "1 Nowhere Rd", country = "XX", main = true } } },
        }, ct);
        Assert.Equal("person.addresses[0].country:invalid-country", Problem(await noCountry.Content.ReadFromJsonAsync<JsonObject>(ct)));
    }

    [Fact]
    public async Task A_migrated_address_without_a_Municipality_stays_editable_until_changed_and_its_Data_Issue_closes_when_one_is_picked()
    {
        var (api, factory) = await ClientAsync("loc_migrated");
        var ct = TestContext.Current.CancellationToken;

        // A migrated Client whose address matched no Municipality, with Data Issue unknown-municipality.
        Guid personId;
        await using (var scope = factory.Services.CreateTenantScope("loc_migrated"))
        {
            var db = scope.ServiceProvider.GetRequiredService<LegalDbContext>();
            var person = Person.Create(new PersonData(PersonKind.Company, "Empresa Migrada Ltda", TaxId: "11222333000181",
                Addresses: [new AddressData("Rua Antiga", City: "Vila Fictícia", State: "MG", Main: true)]), "migration", DateTimeOffset.UtcNow);
            db.Persons.Add(person);
            await db.SaveChangesAsync(ct);
            personId = person.Id;
            await scope.ServiceProvider.GetRequiredService<IDataIssues>().SyncMigrationIssuesAsync("person", [personId],
                [new("person", personId, "unknown-municipality", "a-1", "Vila Fictícia, MG")], ct);
        }

        var client = await JsonAsync(await api.PostAsJsonAsync("/api/clients", new { personId }, ct), ct);
        var id = (string)client["id"]!;
        var address = client["person"]!["addresses"]![0]!;
        Assert.Equal(("Vila Fictícia", "MG"), ((string)address["city"]!, (string)address["state"]!));

        // Saving other fields with the address as it was: accepted, and the issue stays open.
        object Update(JsonObject c, object addressBody) => new
        {
            version = (int)c["version"]!,
            personVersion = (int)c["person"]!["version"]!,
            person = new { kind = "Company", name = "Empresa Migrada Ltda", taxId = "11222333000181", email = "contato@exemplo.invalid", addresses = new[] { addressBody } },
            stage = "Active",
            openedOn = (string)c["openedOn"]!,
            acceptsNewMatters = true,
            confidential = false,
        };
        var addressId = (string)address["id"]!;
        var kept = await api.PutAsJsonAsync($"/api/clients/{id}", Update(client, new { id = addressId, street = "Rua Antiga", city = "Vila Fictícia", state = "MG", main = true }), ct);
        Assert.Equal(HttpStatusCode.OK, kept.StatusCode);
        client = (await kept.Content.ReadFromJsonAsync<JsonObject>(ct))!;
        Assert.Equal("Open", await IssueStatusAsync(api, personId, ct));

        // Changing the address requires the Municipality; picking it settles the issue.
        var changed = await api.PutAsJsonAsync($"/api/clients/{id}", Update(client, new { id = addressId, street = "Rua Nova", city = "Vila Fictícia", state = "MG", main = true }), ct);
        Assert.Equal("person.addresses[0].municipalityCode:required", Problem(await changed.Content.ReadFromJsonAsync<JsonObject>(ct)));
        var fixedUp = await api.PutAsJsonAsync($"/api/clients/{id}", Update(client, new { id = addressId, street = "Rua Nova", municipalityCode = "3106200", main = true }), ct);
        Assert.Equal(HttpStatusCode.OK, fixedUp.StatusCode);
        Assert.Equal("Resolved", await IssueStatusAsync(api, personId, ct));
    }

    [Fact]
    public async Task The_database_refuses_an_address_pointing_at_no_Municipality_and_a_foreign_address_with_one()
    {
        var (_, factory) = await ClientAsync("loc_fk");
        var ct = TestContext.Current.CancellationToken;

        // Straight through the DbContext, past the application's checks: the foreign key (ADR-0031) refuses the code.
        await using (var scope = factory.Services.CreateTenantScope("loc_fk"))
        {
            var db = scope.ServiceProvider.GetRequiredService<LegalDbContext>();
            db.Persons.Add(Person.Create(new PersonData(PersonKind.Foreign, "Sem Município",
                Addresses: [new AddressData("Rua X", MunicipalityCode: "9999999", Main: true)]), "test", DateTimeOffset.UtcNow));
            await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync(ct));
        }

        // And with raw SQL, the check constraint keeps Municipality codes on Brazilian addresses only.
        await using (var scope = factory.Services.CreateTenantScope("loc_fk"))
        {
            var db = scope.ServiceProvider.GetRequiredService<LegalDbContext>();
            var person = Person.Create(new PersonData(PersonKind.Foreign, "Exterior", Addresses: [new AddressData("Main St", Country: "US", Main: true)]), "test", DateTimeOffset.UtcNow);
            db.Persons.Add(person);
            await db.SaveChangesAsync(ct);
            var sql = db.Database.ProviderName!.Contains("Oracle", StringComparison.Ordinal)
                ? "UPDATE PERSON_ADDRESS SET MUNICIPALITY_CODE = '3550308' WHERE PERSON_ID = {0}"
                : "UPDATE person_address SET municipality_code = '3550308' WHERE person_id = {0}";
            await Assert.ThrowsAnyAsync<Exception>(() => db.Database.ExecuteSqlRawAsync(sql, [person.Id], ct));
        }
    }

    [Fact]
    public async Task Loading_a_release_again_changes_nothing_and_marks_Municipalities_missing_from_it_inactive_never_deleting_them()
    {
        var (_, factory) = await ClientAsync("loc_release", realMigrations: true);
        var ct = TestContext.Current.CancellationToken;
        await using var scope = factory.Services.CreateTenantScope("loc_release");
        var db = scope.ServiceProvider.GetRequiredService<LocalitiesDbContext>();
        var oracle = db.Database.ProviderName!.Contains("Oracle", StringComparison.Ordinal);

        // A Municipality an earlier release had and this one doesn't (synthetic code), as after an IBGE split or merge.
        await db.Database.ExecuteSqlRawAsync(oracle
            ? "INSERT INTO MUNICIPALITY (IBGE_CODE, NAME, SEARCH_NAME, UF, ACTIVE) VALUES ('3599999', N'Vila Extinta', 'VILA EXTINTA', 'SP', 1)"
            : "INSERT INTO municipality (ibge_code, name, search_name, uf, active) VALUES ('3599999', 'Vila Extinta', 'VILA EXTINTA', 'SP', TRUE)", ct);

        // The same statements a migration runs, twice.
        var migration = new MigrationBuilder(db.Database.ProviderName);
        LocalitiesRelease.Load(migration, "2026-11-28");
        foreach (var _ in Enumerable.Range(0, 2))
        {
            foreach (var sql in migration.Operations.OfType<SqlOperation>())
            {
                await db.Database.ExecuteSqlRawAsync(sql.Sql, ct);
            }
        }

        Assert.Equal((5572, 5571), (await db.Municipalities.CountAsync(ct), await db.Municipalities.CountAsync(m => m.Active, ct)));
        Assert.False((await db.Municipalities.AsNoTracking().SingleAsync(m => m.IbgeCode == "3599999", ct)).Active);
        var saoPaulo = await db.Municipalities.AsNoTracking().SingleAsync(m => m.IbgeCode == "3550308", ct);
        Assert.Equal(("São Paulo", "SAO PAULO", "SP", true), (saoPaulo.Name, saoPaulo.SearchName, saoPaulo.Uf, saoPaulo.Active));
        Assert.Equal((27, 249), (await db.States.CountAsync(ct), await db.Countries.CountAsync(ct)));
    }

    private static object Company(string cnpj, object address) => new
    {
        person = new { kind = "Company", name = "Empresa Localidade Ltda", taxId = cnpj, addresses = new[] { address } },
    };

    private static async Task<JsonArray> SearchAsync(HttpClient api, string query, CancellationToken ct) =>
        (await api.GetFromJsonAsync<JsonArray>("/api/localities/municipalities" + query, ct))!;

    private static async Task<string> IssueStatusAsync(HttpClient api, Guid personId, CancellationToken ct) =>
        (string)(await api.GetFromJsonAsync<JsonArray>($"/api/data-issues/record/person/{personId}", ct))!
            .Single(i => (string)i!["code"]! == "unknown-municipality")!["status"]!;

    private static async Task<JsonObject> JsonAsync(HttpResponseMessage response, CancellationToken ct)
    {
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync(ct));
        return (await response.Content.ReadFromJsonAsync<JsonObject>(ct))!;
    }

    private static string Problem(JsonObject? body)
    {
        var problem = Assert.Single(body!["problems"]!.AsArray())!;
        return $"{problem["path"]}:{problem["code"]}";
    }

    private async Task<(HttpClient Api, ApiFactory Factory)> ClientAsync(string tenant, bool realMigrations = false)
    {
        var factory = new ApiFactory(database) { RealMigrations = realMigrations };
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<TenantProvisioner>().ProvisionAsync(tenant, "Synthetic Firm " + tenant, TestContext.Current.CancellationToken);
        }
        return (factory.CreateClient().As("ana.admin", tenant, "tenant-admin", "user"), factory);
    }
}
