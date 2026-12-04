using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using LegalDesk.Platform.Tenancy.Application;
using LegalDesk.TestSupport;
using Microsoft.Extensions.DependencyInjection;

namespace LegalDesk.Host.Api.Tests;

/// <summary>
/// A Person created on the spot to receive invoices needs no CPF (ADR-0035 §7; person-contacts-and-names.md); a Payor without
/// one is saved with a warning, since the Payor is the NFS-e taker. Synthetic data only.
/// </summary>
public sealed class InvoiceContactPersonApiTests(DatabaseFixture database)
{
    [Fact]
    public async Task A_Faturista_creates_an_Invoice_Contact_with_a_name_and_an_email_and_no_CPF()
    {
        var (factory, admin, ct) = await ApiAsync("icp_create");
        await using var _ = factory;
        var clerkProfile = (string)(await admin.GetFromJsonAsync<JsonArray>("/api/access/profiles", ct))!.Single(p => (string?)p!["builtInKey"] == "billing-clerk")!["id"]!;
        await admin.PutAsJsonAsync("/api/access/users/fatima.billing/profiles", new { profileIds = new[] { clerkProfile } }, ct).OkAsync(ct);
        var clerk = factory.CreateClient().As("fatima.billing", "icp_create", "user");

        var maria = await clerk.PostAsJsonAsync("/api/persons/invoice-contacts", new { name = "Maria Exemplo", email = "maria@contabil.example" }, ct)
            .OkAsync(ct, HttpStatusCode.Created);
        Assert.Equal(("Individual", (string?)null, "maria@contabil.example", true), ((string)maria["kind"]!, (string?)maria["taxId"], (string)maria["emails"]![0]!["address"]!, (bool)maria["created"]!));
        Assert.Null(maria["addresses"]); // only what the Payor screen needs (LGPD)

        // The same name and e-mail again is the same Person, not a duplicate (LegalDesk 12 refuses a second one).
        var again = await clerk.PostAsJsonAsync("/api/persons/invoice-contacts", new { name = "maria exemplo", email = "MARIA@contabil.example" }, ct)
            .OkAsync(ct);
        Assert.Equal(((string)maria["id"]!, false), ((string)again["id"]!, (bool)again["created"]!));

        // The same name with no e-mail is created, with a warning that a same-name Person without CPF exists.
        var noEmail = await clerk.PostAsJsonAsync("/api/persons/invoice-contacts", new { name = "Maria Exemplo" }, ct).OkAsync(ct, HttpStatusCode.Created);
        Assert.Equal("same-name-exists", (string)noEmail["warnings"]![0]!["code"]!);

        // A foreign contact has no CPF by definition.
        var foreign = await clerk.PostAsJsonAsync("/api/persons/invoice-contacts", new { name = "Jane Example", email = "jane@example.com", kind = "Foreign", taxId = "123" }, ct)
            .OkAsync(ct, HttpStatusCode.Created);
        Assert.Equal(("Foreign", (string?)null), ((string)foreign["kind"]!, (string?)foreign["taxId"]));

        // A CPF typed is still checked; a name is required.
        var badCpf = await clerk.PostAsJsonAsync("/api/persons/invoice-contacts", new { name = "João Exemplo", taxId = "123" }, ct);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, badCpf.StatusCode);
        Assert.Contains("invalid-cpf", await badCpf.Content.ReadAsStringAsync(ct), StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await clerk.PostAsJsonAsync("/api/persons/invoice-contacts", new { name = " " }, ct)).StatusCode);

        // Someone without billing-arrangements.edit can't.
        var lawyer = factory.CreateClient().As("bruno.lawyer", "icp_create", "user");
        Assert.Equal(HttpStatusCode.Forbidden, (await lawyer.PostAsJsonAsync("/api/persons/invoice-contacts", new { name = "X" }, ct)).StatusCode);

        // Her identity stays editable without a CPF (Tenant Admin screen); a Person created with a CPF can't drop it.
        var version = (int)(await admin.GetFromJsonAsync<JsonObject>($"/api/persons/{maria["id"]}", ct))!["version"]!;
        var edited = await admin.PutAsJsonAsync($"/api/persons/{maria["id"]}/identity", new { version, name = "Maria Exemplo Souza", email = "maria@contabil.example" }, ct)
            .OkAsync(ct);
        Assert.Equal("Maria Exemplo Souza", (string)edited["name"]!);
        var professional = await admin.PostAsJsonAsync("/api/persons", new { kind = "Individual", name = "Ana Fictícia", taxId = "11144477735" }, ct).OkAsync(ct, HttpStatusCode.Created);
        var cleared = await admin.PutAsJsonAsync($"/api/persons/{professional["id"]}/identity", new { version = (int)professional["version"]!, name = "Ana Fictícia" }, ct);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, cleared.StatusCode);

        // A contact without CPF can't become a Client until it has one.
        var asClient = await admin.PostAsJsonAsync("/api/clients", new { personId = (string)maria["id"]! }, ct);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, asClient.StatusCode);
        Assert.Contains("tax-id-required", await asClient.Content.ReadAsStringAsync(ct), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_confidential_Client_with_the_same_name_and_email_is_never_returned()
    {
        var (factory, admin, ct) = await ApiAsync("icp_leak");
        await using var _ = factory;
        var client = await admin.PostAsJsonAsync("/api/clients", new
        {
            person = new { kind = "Individual", name = "Maria Exemplo", taxId = "52998224725", emails = new[] { new { address = "maria@contabil.example", main = true } } },
        }, ct).OkAsync(ct, HttpStatusCode.Created);
        var clerkProfile = (string)(await admin.GetFromJsonAsync<JsonArray>("/api/access/profiles", ct))!.Single(p => (string?)p!["builtInKey"] == "billing-clerk")!["id"]!;
        await admin.PutAsJsonAsync("/api/access/users/fatima.billing/profiles", new { profileIds = new[] { clerkProfile } }, ct).OkAsync(ct);
        var clerk = factory.CreateClient().As("fatima.billing", "icp_leak", "user");

        var contact = await clerk.PostAsJsonAsync("/api/persons/invoice-contacts", new { name = "Maria Exemplo", email = "maria@contabil.example" }, ct)
            .OkAsync(ct, HttpStatusCode.Created);
        Assert.NotEqual((string)client["person"]!["id"]!, (string)contact["id"]!);
        Assert.DoesNotContain("52998224725", contact.ToJsonString(), StringComparison.Ordinal);

        // A CPF typed is shown in full to the Faturista (who may export CPFs) and masked to who may not.
        var withCpf = await clerk.PostAsJsonAsync("/api/persons/invoice-contacts", new { name = "João Exemplo", taxId = "11144477735" }, ct).OkAsync(ct, HttpStatusCode.Created);
        Assert.Equal("11144477735", (string)withCpf["taxId"]!);
        var custom = await admin.PostAsJsonAsync("/api/access/profiles", new { name = "Regras sem CPF", permissions = new[] { "billing-arrangements.edit" } }, ct).OkAsync(ct, HttpStatusCode.Created);
        await admin.PutAsJsonAsync("/api/access/users/carla.regras/profiles", new { profileIds = new[] { (string)custom["id"]! } }, ct).OkAsync(ct);
        var carla = factory.CreateClient().As("carla.regras", "icp_leak", "user");
        var masked = await carla.PostAsJsonAsync("/api/persons/invoice-contacts", new { name = "José Exemplo", taxId = "39053344705" }, ct).OkAsync(ct, HttpStatusCode.Created);
        Assert.Equal("***.533.447-**", (string)masked["taxId"]!);
    }

    [Fact]
    public async Task A_Payor_without_a_CPF_is_saved_with_a_warning_and_a_Client_still_needs_one()
    {
        var (factory, api, ct) = await ApiAsync("icp_payor");
        await using var _ = factory;
        var client = await api.PostAsJsonAsync("/api/clients", new
        {
            person = new { kind = "Company", name = "Empresa Fictícia Ltda", taxId = "11.222.333/0001-81", addresses = new[] { new { street = "Rua Exemplo", municipalityCode = "3550308", main = true } } },
        }, ct).OkAsync(ct, HttpStatusCode.Created);
        var matter = await api.PostAsJsonAsync("/api/matters", new { officeId = await StaffReferences.OfficeAsync(api), clientId = (string)client["id"]!, title = "Consultoria Fictícia" }, ct).OkAsync(ct, HttpStatusCode.Created);
        var arrangement = await api.OwnArrangementAsync((string)matter["id"]!, ct);
        var maria = await api.PostAsJsonAsync("/api/persons/invoice-contacts", new { name = "Maria Exemplo", email = "maria@contabil.example" }, ct)
            .OkAsync(ct, HttpStatusCode.Created);

        var saved = await api.PutPayorsAsync(arrangement,
            [new { personId = (string)client["person"]!["id"]!, share = 60m }, new { personId = (string)maria["id"]!, share = 40m }], ct).OkAsync(ct);
        // Maria has no address either: that readiness warning comes too (payor-without-address).
        var warning = Assert.Single(saved["warnings"]!.AsArray(), w => (string)w!["code"]! != "payor-without-address")!;
        Assert.Equal(("payors[1].personId", "payor-without-tax-id"), ((string)warning["path"]!, (string)warning["code"]!));

        // As an Invoice Contact only, no warning.
        var contactOnly = await api.PutPayorsAsync(saved, [new
        {
            personId = (string)client["person"]!["id"]!,
            share = 100m,
            contacts = new object[] { new { personId = (string)maria["id"]!, primary = true } },
        }], ct).OkAsync(ct);
        Assert.Empty(contactOnly["warnings"]!.AsArray());
    }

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
