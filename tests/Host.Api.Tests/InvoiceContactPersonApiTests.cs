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
        Assert.Equal(("Individual", (string?)null, "maria@contabil.example"), ((string)maria["kind"]!, (string?)maria["taxId"], (string)maria["email"]!));

        // The same name and e-mail again is the same Person, not a duplicate (LegalDesk 12 refuses a second one).
        var again = await clerk.PostAsJsonAsync("/api/persons/invoice-contacts", new { name = "maria exemplo", email = "MARIA@contabil.example" }, ct)
            .OkAsync(ct, HttpStatusCode.Created);
        Assert.Equal((string)maria["id"]!, (string)again["id"]!);

        // A CPF typed is still checked; a name is required.
        var badCpf = await clerk.PostAsJsonAsync("/api/persons/invoice-contacts", new { name = "João Exemplo", taxId = "123" }, ct);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, badCpf.StatusCode);
        Assert.Contains("invalid-cpf", await badCpf.Content.ReadAsStringAsync(ct), StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await clerk.PostAsJsonAsync("/api/persons/invoice-contacts", new { name = " " }, ct)).StatusCode);

        // Someone without billing-arrangements.edit can't.
        var lawyer = factory.CreateClient().As("bruno.lawyer", "icp_create", "user");
        Assert.Equal(HttpStatusCode.Forbidden, (await lawyer.PostAsJsonAsync("/api/persons/invoice-contacts", new { name = "X" }, ct)).StatusCode);

        // Her identity stays editable without a CPF (Tenant Admin screen).
        var edited = await admin.PutAsJsonAsync($"/api/persons/{maria["id"]}/identity", new { version = (int)maria["version"]!, name = "Maria Exemplo Souza", email = "maria@contabil.example" }, ct)
            .OkAsync(ct);
        Assert.Equal("Maria Exemplo Souza", (string)edited["name"]!);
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
        var matter = await api.PostAsJsonAsync("/api/matters", new { clientId = (string)client["id"]!, title = "Consultoria Fictícia" }, ct).OkAsync(ct, HttpStatusCode.Created);
        var arrangement = await api.OwnArrangementAsync((string)matter["id"]!, ct);
        var maria = await api.PostAsJsonAsync("/api/persons/invoice-contacts", new { name = "Maria Exemplo", email = "maria@contabil.example" }, ct)
            .OkAsync(ct, HttpStatusCode.Created);

        var saved = await api.PutPayorsAsync(arrangement,
            [new { personId = (string)client["person"]!["id"]!, share = 60m }, new { personId = (string)maria["id"]!, share = 40m }], ct).OkAsync(ct);
        var warning = Assert.Single(saved["warnings"]!.AsArray())!;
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
