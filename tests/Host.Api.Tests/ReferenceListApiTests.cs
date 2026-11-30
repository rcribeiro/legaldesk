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
        var csv = await lawyer.GetStringAsync("/api/reference-lists/offices/export?sort=code", ct);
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
