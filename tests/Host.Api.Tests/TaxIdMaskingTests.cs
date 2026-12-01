using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using LegalDesk.Platform.Identity.Contracts;
using LegalDesk.Platform.Tenancy.Application;
using LegalDesk.TestSupport;
using Microsoft.Extensions.DependencyInjection;

namespace LegalDesk.Host.Api.Tests;

/// <summary>
/// Full CPFs are a Permission on screen too (<c>persons.view-tax-ids</c>; ADR-0036 §11, LGPD; docs/specs/access-by-permission.md
/// §3.3, §3.7, example 16): the server masks them in Client and Person responses, refuses searching, filtering and sorting by them,
/// and a masked CPF sent back on save keeps the stored one. A CNPJ is public company data. Synthetic data only.
/// </summary>
public sealed class TaxIdMaskingTests(DatabaseFixture database)
{
    private const string Cpf = "39053344705";
    private const string Masked = "***.533.447-**";

    [Fact]
    public async Task A_lawyer_sees_masked_CPFs_and_the_finance_administrator_full_ones()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = new ApiFactory(database);
        const string tenant = "tax_mask";
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<TenantProvisioner>().ProvisionAsync(tenant, $"Synthetic Firm {tenant}", ct);
        }

        var admin = factory.CreateClient().As("ana.admin", tenant, "tenant-admin", "user");
        object Address() => new[] { new { street = "Rua Exemplo", municipalityCode = "3550308", main = true } };
        var person = await WorkGroupTeam.JsonAsync(await admin.PostAsJsonAsync("/api/clients",
            new { person = new { kind = "Individual", name = "João Fictício", taxId = Cpf, addresses = Address() } }, ct), ct, HttpStatusCode.Created);
        var company = await WorkGroupTeam.JsonAsync(await admin.PostAsJsonAsync("/api/clients",
            new { person = new { kind = "Company", name = "Empresa Fictícia Ltda", taxId = "11222333000181", addresses = Address() } }, ct), ct, HttpStatusCode.Created);

        var lawyer = factory.CreateClient().As("bruno.lawyer", tenant, "user"); // Advogado: no persons.view-tax-ids
        await WorkGroupTeam.GiveAsync(admin, BuiltInProfiles.FinanceAdmin, ["fabio.finance"], ct);
        var finance = factory.CreateClient().As("fabio.finance", tenant, "user");

        // Detail and list: masked for the lawyer, full for the finance administrator; a CNPJ is never masked.
        Assert.Equal(Masked, (string)(await WorkGroupTeam.JsonAsync(await lawyer.GetAsync($"/api/clients/{(string)person["id"]!}", ct), ct))["person"]!["taxId"]!);
        Assert.Equal(Cpf, (string)(await WorkGroupTeam.JsonAsync(await finance.GetAsync($"/api/clients/{(string)person["id"]!}", ct), ct))["person"]!["taxId"]!);
        Assert.Equal("11222333000181", (string)(await WorkGroupTeam.JsonAsync(await lawyer.GetAsync($"/api/clients/{(string)company["id"]!}", ct), ct))["person"]!["taxId"]!);
        var listed = await WorkGroupTeam.JsonAsync(await lawyer.GetAsync("/api/clients?search=Fictício", ct), ct);
        Assert.Equal(Masked, (string)listed["items"]!.AsArray().Single(i => (string)i!["id"]! == (string)person["id"]!)!["taxId"]!);

        // Searching, filtering or sorting by CPF would reveal it: no match for the search, 400 for the filter and the sort.
        Assert.Empty((await WorkGroupTeam.JsonAsync(await lawyer.GetAsync($"/api/clients?search={Cpf[..6]}", ct), ct))["items"]!.AsArray());
        Assert.Single((await WorkGroupTeam.JsonAsync(await finance.GetAsync($"/api/clients?search={Cpf[..6]}", ct), ct))["items"]!.AsArray());
        Assert.Single((await WorkGroupTeam.JsonAsync(await lawyer.GetAsync("/api/clients?search=112223", ct), ct))["items"]!.AsArray()); // a CNPJ: public
        foreach (var query in new[] { $"f=taxId:eq:{Cpf}", "sort=taxId" })
        {
            var refused = await lawyer.GetAsync($"/api/clients?{query}", ct);
            Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
            Assert.Contains("\"field-not-permitted\"", await refused.Content.ReadAsStringAsync(ct), StringComparison.Ordinal);
        }

        // Who has this tax ID: only for those who register Persons (example 16, §3.7).
        Assert.Equal(HttpStatusCode.Forbidden, (await lawyer.GetAsync($"/api/persons?taxId={Cpf}", ct)).StatusCode);
        Assert.Equal(Cpf, (string)(await admin.GetFromJsonAsync<JsonArray>($"/api/persons?taxId={Cpf}", ct))![0]!["taxId"]!);

        // A Profile that edits Clients without persons.view-tax-ids reads the masked CPF and saving it back keeps the stored one.
        var editor = await WorkGroupTeam.JsonAsync(await admin.PostAsJsonAsync("/api/access/profiles",
            new { name = "Cadastro sem CPF", permissions = new[] { Permissions.ClientsEdit } }, ct), ct, HttpStatusCode.Created);
        await WorkGroupTeam.JsonAsync(await admin.PutAsJsonAsync("/api/access/users/rita.cadastro/profiles", new { profileIds = new[] { (string)editor["id"]! } }, ct), ct);
        var rita = factory.CreateClient().As("rita.cadastro", tenant, "user");
        var read = await WorkGroupTeam.JsonAsync(await rita.GetAsync($"/api/clients/{(string)person["id"]!}", ct), ct);
        Assert.Equal(Masked, (string)read["person"]!["taxId"]!);
        var saved = await WorkGroupTeam.JsonAsync(await rita.PutAsJsonAsync($"/api/clients/{(string)person["id"]!}", new
        {
            version = (int)read["version"]!,
            personVersion = (int)read["person"]!["version"]!,
            person = new { kind = "Individual", name = "João Fictício Renomeado", taxId = Masked },
            stage = (string)read["stage"]!,
            openedOn = (string)read["openedOn"]!,
            acceptsNewMatters = true,
            confidential = false,
        }, ct), ct);
        Assert.Equal(Masked, (string)saved["person"]!["taxId"]!);
        Assert.Equal(Cpf, (string)(await WorkGroupTeam.JsonAsync(await admin.GetAsync($"/api/clients/{(string)person["id"]!}", ct), ct))["person"]!["taxId"]!);

        // The Matter picker finds Matters by a CNPJ for anyone, by a CPF only for those who see CPFs (a Matter of the person's,
        // created after the save above: its own arrangement's Payor would hold the address).
        await WorkGroupTeam.JsonAsync(await admin.PostAsJsonAsync("/api/matters",
            new { clientId = (string)person["id"]!, title = "Inventário Fictício", openedOn = "2024-01-02" }, ct), ct, HttpStatusCode.Created);
        Assert.Empty((await WorkGroupTeam.JsonAsync(await lawyer.GetAsync($"/api/matters/lookup?q={Cpf}", ct), ct))["items"]!.AsArray());
        Assert.NotEmpty((await WorkGroupTeam.JsonAsync(await admin.GetAsync($"/api/matters/lookup?q={Cpf}", ct), ct))["items"]!.AsArray());

        // The built-in grants (migration GrantViewTaxIds): billing and finance Profiles see CPFs; the finance one also exports them.
        var profiles = (await admin.GetFromJsonAsync<JsonArray>("/api/access/profiles", ct))!;
        string[] PermissionsOf(string key) => profiles.Single(p => (string?)p!["builtInKey"] == key)!["permissions"]!.AsArray().Select(p => (string)p!).ToArray();
        foreach (var key in new[] { BuiltInProfiles.BillingClerk, BuiltInProfiles.BillingAdmin, BuiltInProfiles.FinanceAdmin })
        {
            Assert.Contains(Permissions.PersonsViewTaxIds, PermissionsOf(key));
        }

        Assert.Contains(Permissions.ClientsExportTaxIds, PermissionsOf(BuiltInProfiles.FinanceAdmin));
        foreach (var key in new[] { BuiltInProfiles.Lawyer, BuiltInProfiles.Partner, BuiltInProfiles.ReadOnly, BuiltInProfiles.Secretary })
        {
            Assert.DoesNotContain(Permissions.PersonsViewTaxIds, PermissionsOf(key));
        }
    }
}
