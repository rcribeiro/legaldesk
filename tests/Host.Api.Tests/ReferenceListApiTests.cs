using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using LegalDesk.Modules.Legal.Contracts;
using LegalDesk.Platform.Tenancy;
using LegalDesk.Platform.Tenancy.Application;
using LegalDesk.TestSupport;
using Microsoft.Extensions.DependencyInjection;

namespace LegalDesk.Host.Api.Tests;

/// <summary>Reference Lists (glossary; docs/specs/pilot-fields.md §1). Synthetic data only.</summary>
public sealed class ReferenceListApiTests(DatabaseFixture database)
{
    [Fact]
    public async Task Tenant_Admins_keep_the_lists_everyone_reads_them_and_entries_are_never_deleted()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = new ApiFactory(database);
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<TenantProvisioner>().ProvisionAsync("ref_lists", "Synthetic Firm ref_lists", ct);
        }

        var admin = factory.CreateClient().As("ana.admin", "ref_lists", "tenant-admin", "user");
        var lawyer = factory.CreateClient().As("bruno.lawyer", "ref_lists", "user");

        Assert.Equal(HttpStatusCode.Forbidden, (await lawyer.PostAsJsonAsync("/api/reference-lists/offices", new { name = "São Paulo" }, ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync("/api/reference-lists/unknown", ct)).StatusCode);

        var sp = await JsonAsync(await admin.PostAsJsonAsync("/api/reference-lists/offices", new { code = "SP", name = "São Paulo", nameEn = "Sao Paulo HQ" }, ct), ct, HttpStatusCode.Created);
        await JsonAsync(await admin.PostAsJsonAsync("/api/reference-lists/offices", new { code = "RJ", name = "Rio de Janeiro" }, ct), ct, HttpStatusCode.Created);
        await JsonAsync(await admin.PostAsJsonAsync("/api/reference-lists/offices", new { name = "Brasília" }, ct), ct, HttpStatusCode.Created);

        // Code and name are unique in the list, ignoring case (and accents, for the name).
        await AssertProblemAsync(admin.PostAsJsonAsync("/api/reference-lists/offices", new { code = "sp", name = "Outra" }, ct), "duplicate-code", ct);
        await AssertProblemAsync(admin.PostAsJsonAsync("/api/reference-lists/offices", new { name = "SAO PAULO" }, ct), "duplicate-name", ct);
        await AssertProblemAsync(admin.PostAsJsonAsync("/api/reference-lists/offices", new { name = " " }, ct), "required", ct);
        // The same name in another list is fine.
        await JsonAsync(await admin.PostAsJsonAsync("/api/reference-lists/client-groups", new { name = "São Paulo" }, ct), ct, HttpStatusCode.Created);

        // Everyone reads; sorted by name ignoring accents; searched by name or code; filtered by the list fields.
        var offices = await JsonAsync(await lawyer.GetAsync("/api/reference-lists/offices", ct), ct);
        Assert.Equal(["Brasília", "Rio de Janeiro", "São Paulo"], offices["items"]!.AsArray().Select(o => (string)o!["name"]!));
        Assert.Equal(3, (int)offices["total"]!);
        var found = await JsonAsync(await lawyer.GetAsync("/api/reference-lists/offices?search=sao", ct), ct);
        Assert.Equal("SP", (string)found["items"]![0]!["code"]!);
        found = await JsonAsync(await lawyer.GetAsync("/api/reference-lists/offices?search=rj", ct), ct);
        Assert.Equal("Rio de Janeiro", (string)found["items"]![0]!["name"]!);
        found = await JsonAsync(await lawyer.GetAsync("/api/reference-lists/offices?f=code:empty&sort=-name", ct), ct);
        Assert.Equal(["Brasília"], found["items"]!.AsArray().Select(o => (string)o!["name"]!));
        Assert.Equal(HttpStatusCode.BadRequest, (await lawyer.GetAsync("/api/reference-lists/offices?sort=unknown", ct)).StatusCode);
        // Typed % and _ match literally; ids return those entries (the labels of chosen filter values).
        Assert.Equal(0, (int)(await JsonAsync(await lawyer.GetAsync("/api/reference-lists/offices?search=%25", ct), ct))["total"]!);
        Assert.Equal(0, (int)(await JsonAsync(await lawyer.GetAsync("/api/reference-lists/offices?search=S_", ct), ct))["total"]!);
        var byIds = await JsonAsync(await lawyer.GetAsync($"/api/reference-lists/offices?ids={(string)sp["id"]!}&ids={Guid.NewGuid()}", ct), ct);
        Assert.Equal(["São Paulo"], byIds["items"]!.AsArray().Select(o => (string)o!["name"]!));
        var csv = await lawyer.ExportStringAsync("reference-lists", "list=offices&sort=code", ct);
        Assert.Contains("code;name;name_en;name_es;active", csv.Replace(",", ";", StringComparison.Ordinal), StringComparison.Ordinal);
        Assert.Contains("Sao Paulo HQ", csv, StringComparison.Ordinal);

        // Deactivate with the version read; a stale version is refused; there is no delete.
        var id = (string)sp["id"]!;
        var inactive = await JsonAsync(await admin.PutAsJsonAsync($"/api/reference-lists/offices/{id}",
            new { version = (int)sp["version"]!, code = "SP", name = "São Paulo", nameEn = "Sao Paulo HQ", active = false }, ct), ct);
        Assert.False((bool)inactive["active"]!);
        Assert.Equal("Sao Paulo HQ", (string)inactive["nameEn"]!);
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PutAsJsonAsync($"/api/reference-lists/offices/{id}",
            new { version = (int)sp["version"]!, name = "São Paulo", active = true }, ct)).StatusCode);
        Assert.Equal(HttpStatusCode.MethodNotAllowed, (await admin.DeleteAsync($"/api/reference-lists/offices/{id}", ct)).StatusCode);
        Assert.Equal(2, (int)(await JsonAsync(await lawyer.GetAsync("/api/reference-lists/offices?active=true", ct), ct))["total"]!);

        // A sub-area belongs to one Practice Area; its name is unique within that area only.
        var labour = await JsonAsync(await admin.PostAsJsonAsync("/api/reference-lists/practice-areas", new { code = "TRAB", name = "Trabalhista" }, ct), ct, HttpStatusCode.Created);
        var tax = await JsonAsync(await admin.PostAsJsonAsync("/api/reference-lists/practice-areas", new { code = "TRIB", name = "Tributário" }, ct), ct, HttpStatusCode.Created);
        await AssertProblemAsync(admin.PostAsJsonAsync("/api/reference-lists/practice-subareas", new { name = "Consultivo" }, ct), "required", ct);
        await AssertProblemAsync(admin.PostAsJsonAsync("/api/reference-lists/practice-subareas", new { name = "Consultivo", practiceAreaId = Guid.NewGuid() }, ct), "not-found", ct);
        var labourAdvice = await JsonAsync(await admin.PostAsJsonAsync("/api/reference-lists/practice-subareas", new { name = "Consultivo", practiceAreaId = (string)labour["id"]! }, ct), ct, HttpStatusCode.Created);
        await JsonAsync(await admin.PostAsJsonAsync("/api/reference-lists/practice-subareas", new { name = "Consultivo", practiceAreaId = (string)tax["id"]! }, ct), ct, HttpStatusCode.Created);
        await AssertProblemAsync(admin.PostAsJsonAsync("/api/reference-lists/practice-subareas", new { name = "consultivo", practiceAreaId = (string)labour["id"]! }, ct), "duplicate-name", ct);
        var ofLabour = await JsonAsync(await lawyer.GetAsync($"/api/reference-lists/practice-subareas?practiceAreaId={(string)labour["id"]!}", ct), ct);
        Assert.Equal([(string)labourAdvice["id"]!], ofLabour["items"]!.AsArray().Select(s => (string)s!["id"]!));
        Assert.Equal((string)labour["id"]!, (string)ofLabour["items"]![0]!["practiceAreaId"]!);
        Assert.Equal("Trabalhista", (string)ofLabour["items"]![0]!["practiceArea"]!["name"]!); // screens show "Área › Subárea"

        // Other modules read the lists through the contract.
        await using var tenant = factory.Services.CreateTenantScope("ref_lists");
        var lists = tenant.ServiceProvider.GetRequiredService<IReferenceLists>();
        var summary = (await lists.GetAsync(ReferenceList.Office, [Guid.Parse(id)], ct))[Guid.Parse(id)];
        Assert.Equal(("SP", "Sao Paulo HQ", "São Paulo", false), (summary.Code, summary.NameIn("en"), summary.NameIn("es"), summary.Active));
        Assert.Empty(await lists.GetAsync(ReferenceList.PracticeGroup, [Guid.Parse(id)], ct));
    }

    [Fact]
    public async Task An_Office_has_a_country_and_in_Brazil_an_IBGE_Municipality_kept_when_it_is_deactivated()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = new ApiFactory(database);
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<TenantProvisioner>().ProvisionAsync("ref_offices", "Synthetic Firm ref_offices", ct);
        }

        var admin = factory.CreateClient().As("ana.admin", "ref_offices", "tenant-admin", "user");

        // Without a location an Office is in Brazil with no Municipality (ADR-0054 §2).
        var plain = await JsonAsync(await admin.PostAsJsonAsync("/api/reference-lists/offices", new { name = "Sem cidade" }, ct), ct, HttpStatusCode.Created);
        Assert.Equal(("BR", null), ((string?)plain["countryCode"], (string?)plain["municipalityCode"]));

        var sp = await JsonAsync(await admin.PostAsJsonAsync("/api/reference-lists/offices",
            new { code = "SP", name = "Paulista", countryCode = "BR", municipalityCode = "3550308" }, ct), ct, HttpStatusCode.Created);
        Assert.Equal(("3550308", "São Paulo", "SP"), ((string?)sp["municipalityCode"], (string?)sp["municipalityName"], (string?)sp["uf"]));

        await AssertProblemAsync(admin.PostAsJsonAsync("/api/reference-lists/offices", new { name = "X", countryCode = "BR", municipalityCode = "9999999" }, ct), "unknown-municipality", ct);
        await AssertProblemAsync(admin.PostAsJsonAsync("/api/reference-lists/offices", new { name = "Y", countryCode = "US", municipalityCode = "3550308" }, ct), "municipality-only-in-brazil", ct);
        await AssertProblemAsync(admin.PostAsJsonAsync("/api/reference-lists/offices", new { name = "Z", countryCode = "QQ" }, ct), "unknown-country", ct);
        var ny = await JsonAsync(await admin.PostAsJsonAsync("/api/reference-lists/offices", new { name = "Nova York", countryCode = "us" }, ct), ct, HttpStatusCode.Created);
        Assert.Equal("US", (string?)ny["countryCode"]);

        // Deactivating without a location keeps it; moving it changes only the place.
        var off = await JsonAsync(await admin.PutAsJsonAsync($"/api/reference-lists/offices/{(string)sp["id"]!}",
            new { version = (int)sp["version"]!, code = "SP", name = "Paulista", active = false }, ct), ct);
        Assert.Equal("3550308", (string?)off["municipalityCode"]);
        var moved = await JsonAsync(await admin.PutAsJsonAsync($"/api/reference-lists/offices/{(string)sp["id"]!}",
            new { version = (int)off["version"]!, code = "SP", name = "Paulista", active = true, countryCode = "BR", municipalityCode = "3304557" }, ct), ct);
        Assert.Equal(("3304557", "RJ"), ((string?)moved["municipalityCode"], (string?)moved["uf"]));

        // The list filters by Municipality and exports the place; other modules read it through IOfficeLocations.
        var inRio = await JsonAsync(await admin.GetAsync("/api/reference-lists/offices?f=municipalityCode:eq:3304557", ct), ct);
        Assert.Equal(["Paulista"], inRio["items"]!.AsArray().Select(o => (string)o!["name"]!));
        var csv = await admin.ExportStringAsync("reference-lists", "list=offices&sort=name", ct);
        Assert.Contains("3304557", csv, StringComparison.Ordinal);
        await using var tenant = factory.Services.CreateTenantScope("ref_offices");
        var places = await tenant.ServiceProvider.GetRequiredService<IOfficeLocations>().ListOfficesAsync(ct);
        Assert.Equal([("Nova York", "US", null), ("Paulista", "BR", "RJ"), ("Sem cidade", "BR", null)],
            places.OrderBy(p => p.Name, StringComparer.Ordinal).Select(p => (p.Name, p.CountryCode, p.Uf)));
    }

    private static async Task AssertProblemAsync(Task<HttpResponseMessage> call, string code, CancellationToken ct)
    {
        var response = await call;
        var body = await response.Content.ReadAsStringAsync(ct);
        Assert.True(response.StatusCode == HttpStatusCode.UnprocessableEntity, $"{response.StatusCode}: {body}");
        Assert.Contains($"\"{code}\"", body, StringComparison.Ordinal);
    }

    private static async Task<JsonObject> JsonAsync(HttpResponseMessage response, CancellationToken ct, HttpStatusCode expected = HttpStatusCode.OK)
    {
        var body = await response.Content.ReadAsStringAsync(ct);
        Assert.True(response.StatusCode == expected, $"{response.StatusCode}: {body}");
        return JsonNode.Parse(body)!.AsObject();
    }
}
