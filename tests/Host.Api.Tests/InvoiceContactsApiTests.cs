using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using LegalDesk.Modules.Legal.Infrastructure;
using LegalDesk.Platform.Tenancy;
using LegalDesk.Platform.Tenancy.Application;
using LegalDesk.TestSupport;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace LegalDesk.Host.Api.Tests;

/// <summary>
/// Invoice Contacts and per-Payor overrides on a Billing Arrangement's Payors: Acceptance Examples 7 and 8 of
/// docs/specs/billing-arrangements.md (ADR-0035 §7, ADR-0045 §4; plan step 4). Synthetic data only.
/// </summary>
public sealed class InvoiceContactsApiTests(DatabaseFixture database)
{
    [Fact]
    public async Task Example_8_a_new_Payor_is_its_own_primary_contact_and_a_contact_of_another_Person_receives_the_invoice_at_her_email()
    {
        var (factory, api, ct) = await ApiAsync("ic_contact");
        await using var _ = factory;
        var client = await ClientAsync(api, "11.222.333/0001-81", ct);
        var arrangement = await api.OwnArrangementAsync((string)(await MatterAsync(api, client, "Consultoria Fictícia", ct))["id"]!, ct);

        // A new Matter's Payor starts with itself as its primary Invoice Contact, at its main e-mail.
        var payor = arrangement["payors"]![0]!;
        var own = Assert.Single(payor["contacts"]!.AsArray())!;
        Assert.Equal(((string)payor["personId"]!, true, "financeiro@empresa.example"), ((string)own["personId"]!, (bool)own["primary"]!, (string?)own["email"]));
        Assert.Null((string?)own["addressLabel"]); // blank: the Payor's billing address

        // Maria Exemplo (no CPF) becomes the primary contact at her accounting firm's e-mail; the Payor is copied.
        var maria = await api.PostAsJsonAsync("/api/persons", new
        {
            kind = "Foreign",
            name = "Maria Exemplo",
            emails = new[] { new { address = "maria@contabil.example", main = true }, new { address = "maria.pessoal@contabil.example", main = false } },
        }, ct).OkAsync(ct, HttpStatusCode.Created);
        var mariaWork = (string)maria["emails"]!.AsArray().Single(e => (string)e!["address"]! == "maria@contabil.example")!["id"]!;
        var saved = await api.PutPayorsAsync(arrangement, [new
        {
            personId = (string)payor["personId"]!,
            share = 100m,
            contacts = new object[]
            {
                new { personId = (string)maria["id"]!, emailId = mariaWork, primary = true },
                new { personId = (string)payor["personId"]!, primary = false },
            },
        }], ct).OkAsync(ct);
        var contacts = saved["payors"]![0]!["contacts"]!.AsArray();
        Assert.Equal(["Maria Exemplo:True:maria@contabil.example", "Empresa 11.222.333/0001-81:False:financeiro@empresa.example"],
            contacts.Select(c => $"{c!["personName"]}:{(bool)c["primary"]!}:{c["email"]}").ToArray());
        Assert.Equal((string)client["person"]!["addresses"]![0]!["id"]!, (string)saved["payors"]![0]!["addressId"]!); // the invoice still goes to the Payor's address
        var history = (await api.GetFromJsonAsync<JsonArray>($"/api/billing-arrangements/{arrangement["id"]}/history", ct))!;
        Assert.Contains("Maria Exemplo (A/C)", (string)history.First(h => (string)h!["kind"]! == "Updated")!["detail"]!);

        // A Payor sent without contacts keeps them (the screens that only change shares).
        var kept = await api.PutPayorsAsync(saved, [new { personId = (string)payor["personId"]!, share = 100m, poNumber = "PO-1" }], ct).OkAsync(ct);
        Assert.Equal(2, kept["payors"]![0]!["contacts"]!.AsArray().Count);
    }

    [Fact]
    public async Task Invoice_Contacts_need_exactly_one_primary_each_Person_once_and_their_own_contact_points()
    {
        var (factory, api, ct) = await ApiAsync("ic_rules");
        await using var _ = factory;
        var client = await ClientAsync(api, "11.222.333/0001-81", ct);
        var arrangement = await api.OwnArrangementAsync((string)(await MatterAsync(api, client, "Consultoria Fictícia", ct))["id"]!, ct);
        var payorId = (string)arrangement["payors"]![0]!["personId"]!;
        var maria = await api.PostAsJsonAsync("/api/persons", new
        {
            kind = "Foreign",
            name = "Maria Exemplo",
            emails = new[] { new { address = "maria@contabil.example", main = true } },
        }, ct).OkAsync(ct, HttpStatusCode.Created);
        var companyEmail = (string)client["person"]!["emails"]![0]!["id"]!;

        Task<HttpResponseMessage> Put(params object[] contacts) => api.PutPayorsAsync(arrangement, [new { personId = payorId, share = 100m, contacts }], ct);

        Assert.Equal("payors[0].contacts:one-primary", Path(await ProblemAsync(await Put(new { personId = payorId, primary = false }), ct)));
        Assert.Equal("payors[0].contacts:one-primary", Path(await ProblemAsync(await Put(new { personId = payorId, primary = true }, new { personId = (string)maria["id"]!, primary = true }), ct)));
        Assert.Equal("payors[0].contacts:required", Path(await ProblemAsync(await Put(), ct)));
        Assert.Equal("payors[0].contacts[1].personId:contact-duplicate", Path(await ProblemAsync(await Put(new { personId = payorId, primary = true }, new { personId = payorId, primary = false }), ct)));
        // Choosing the company's e-mail as Maria's is refused (person-contacts-and-names.md example 8).
        Assert.Equal("payors[0].contacts[0].emailId:contact-point-not-of-person",
            Path(await ProblemAsync(await Put(new { personId = (string)maria["id"]!, emailId = companyEmail, primary = true }), ct)));
    }

    [Fact]
    public async Task Example_7_a_Payor_override_shows_its_effective_value_marked_from_the_Payor_and_clearing_it_falls_back_to_the_arrangement()
    {
        var (factory, api, ct) = await ApiAsync("ic_override");
        await using var _ = factory;
        var client = await ClientAsync(api, "11.222.333/0001-81", ct);
        var holding = await ClientAsync(api, "12.ABC.345/01DE-35", ct);
        var arrangement = await api.OwnArrangementAsync((string)(await MatterAsync(api, client, "Consultoria Fictícia", ct))["id"]!, ct);
        string a = (string)client["person"]!["id"]!, b = (string)holding["person"]!["id"]!;

        Assert.Equal("payors[1].overrides.currency:currency-unknown", Path(await ProblemAsync(await api.PutPayorsAsync(arrangement,
            [new { personId = a, share = 60m }, new { personId = b, share = 40m, overrides = new { currency = "US" } }], ct), ct)));
        var saved = await api.PutPayorsAsync(arrangement,
            [new { personId = a, share = 60m }, new { personId = b, share = 40m, overrides = new { currency = "usd" } }], ct).OkAsync(ct);
        var effective = saved["payors"]![1]!["effective"]!;
        Assert.Equal(("USD", "Payor"), ((string)effective["currency"]!["value"]!, (string)effective["currency"]!["origin"]!));
        Assert.Equal(("pt-BR", "Arrangement"), ((string)effective["invoiceLanguage"]!["value"]!, (string)effective["invoiceLanguage"]!["origin"]!));
        Assert.Equal(("BRL", "Arrangement"), ((string)saved["payors"]![0]!["effective"]!["currency"]!["value"]!, (string)saved["payors"]![0]!["effective"]!["currency"]!["origin"]!));
        Assert.Contains("currency USD", (string)(await api.GetFromJsonAsync<JsonArray>($"/api/billing-arrangements/{arrangement["id"]}/history", ct))![0]!["detail"]!);

        // Clearing the override makes it "BRL (da regra)".
        var cleared = await api.PutPayorsAsync(saved,
            [new { personId = a, share = 60m }, new { personId = b, share = 40m, overrides = new { currency = (string?)null } }], ct).OkAsync(ct);
        Assert.Equal(("BRL", "Arrangement"), ((string)cleared["payors"]![1]!["effective"]!["currency"]!["value"]!, (string)cleared["payors"]![1]!["effective"]!["currency"]!["origin"]!));
    }

    [Fact]
    public async Task Merging_an_Invoice_Contact_moves_the_role_to_the_kept_Person_with_its_email()
    {
        var (factory, api, ct) = await ApiAsync("ic_merge");
        await using var _ = factory;
        var client = await ClientAsync(api, "11.222.333/0001-81", ct);
        var arrangement = await api.OwnArrangementAsync((string)(await MatterAsync(api, client, "Consultoria Fictícia", ct))["id"]!, ct);
        var payorId = (string)arrangement["payors"]![0]!["personId"]!;
        var maria = await api.PostAsJsonAsync("/api/persons", new
        {
            kind = "Foreign",
            name = "Maria Exemplo",
            emails = new[] { new { address = "maria@contabil.example", main = true } },
        }, ct).OkAsync(ct, HttpStatusCode.Created);
        var fork = await api.PostAsJsonAsync("/api/persons", new
        {
            kind = "Foreign",
            name = "Maria Exemplo Silva",
            emails = new[] { new { address = "maria.silva@contabil.example", main = true } },
        }, ct).OkAsync(ct, HttpStatusCode.Created);
        var forkEmail = (string)fork["emails"]![0]!["id"]!;
        await api.PutPayorsAsync(arrangement, [new
        {
            personId = payorId,
            share = 100m,
            contacts = new object[] { new { personId = (string)fork["id"]!, emailId = forkEmail, primary = true }, new { personId = payorId, primary = false } },
        }], ct).OkAsync(ct);

        await api.PostAsJsonAsync("/api/persons/merge", new
        {
            keepId = (string)maria["id"]!,
            mergeIds = new[] { (string)fork["id"]! },
            person = new { kind = "Foreign", name = "Maria Exemplo" },
        }, ct).OkAsync(ct);

        var after = (await api.GetFromJsonAsync<JsonObject>($"/api/billing-arrangements/{arrangement["id"]}", ct))!;
        var primary = after["payors"]![0]!["contacts"]!.AsArray().Single(c => (bool)c!["primary"]!)!;
        Assert.Equal(((string)maria["id"]!, "maria.silva@contabil.example"), ((string)primary["personId"]!, (string)primary["email"]!));
    }

    [Fact]
    public async Task A_Payor_with_no_billing_address_is_a_readiness_warning_that_does_not_change_the_status()
    {
        var (factory, api, ct) = await ApiAsync("ic_no_address");
        await using var _ = factory;
        var client = await ClientAsync(api, "11.222.333/0001-81", ct);
        var arrangement = await api.OwnArrangementAsync((string)(await MatterAsync(api, client, "Consultoria Fictícia", ct))["id"]!, ct);
        var payorId = (string)arrangement["payors"]![0]!["personId"]!;
        var maria = await api.PostAsJsonAsync("/api/persons", new { kind = "Foreign", name = "Maria Exemplo" }, ct).OkAsync(ct, HttpStatusCode.Created);

        var saved = await api.PutPayorsAsync(arrangement, [new { personId = payorId, share = 60m }, new { personId = (string)maria["id"]!, share = 40m }], ct).OkAsync(ct);
        var shown = (await api.GetFromJsonAsync<JsonObject>($"/api/billing-arrangements/{arrangement["id"]}", ct))!;
        foreach (var view in new[] { saved, shown })
        {
            var warning = Assert.Single(view["warnings"]!.AsArray(), w => (string)w!["code"]! == "payor-without-address")!;
            // Indexed as the view lists the Payors (largest share first): Maria is the second.
            Assert.Equal(("payors[1].addressId", (string)maria["id"]!), ((string)warning["path"]!, (string)view["payors"]![1]!["personId"]!));
            Assert.Equal((string)arrangement["status"]!, (string)view["status"]!);
        }
    }

    [Fact]
    public async Task A_chosen_email_archived_later_never_blocks_an_unrelated_save()
    {
        var (factory, api, ct) = await ApiAsync("ic_archived");
        await using var _ = factory;
        var client = await ClientAsync(api, "11.222.333/0001-81", ct);
        var arrangement = await api.OwnArrangementAsync((string)(await MatterAsync(api, client, "Consultoria Fictícia", ct))["id"]!, ct);
        var payorId = (string)arrangement["payors"]![0]!["personId"]!;
        var maria = await api.PostAsJsonAsync("/api/persons", new
        {
            kind = "Foreign",
            name = "Maria Exemplo",
            emails = new[] { new { address = "maria@contabil.example", main = true }, new { address = "maria.antigo@contabil.example", main = false } },
        }, ct).OkAsync(ct, HttpStatusCode.Created);
        var old = (string)maria["emails"]!.AsArray().Single(e => (string)e!["address"]! == "maria.antigo@contabil.example")!["id"]!;
        var contacts = new object[] { new { personId = (string)maria["id"]!, emailId = old, primary = true } };
        arrangement = await api.PutPayorsAsync(arrangement, [new { personId = payorId, share = 100m, contacts }], ct).OkAsync(ct);

        // The firm removes Maria's old e-mail from her record (archived, ADR-0035 §3).
        await using (var scope = factory.Services.CreateTenantScope("ic_archived"))
        {
            var legal = scope.ServiceProvider.GetRequiredService<LegalDbContext>();
            var person = await legal.Persons.SingleAsync(p => p.Id == Guid.Parse((string)maria["id"]!), ct);
            person.Emails.Single(e => e.Id == Guid.Parse(old)).Archive(DateTimeOffset.UtcNow);
            await legal.SaveChangesAsync(ct);
        }

        // The screen shows the main one and why; a save of something else (a PO number) still goes through, with a warning.
        var shown = (await api.GetFromJsonAsync<JsonObject>($"/api/billing-arrangements/{arrangement["id"]}", ct))!;
        var contact = shown["payors"]![0]!["contacts"]![0]!;
        Assert.Equal(("maria@contabil.example", "email"), ((string)contact["email"]!, (string)contact["fallback"]![0]!));
        var saved = await api.PutPayorsAsync(shown, [new { personId = payorId, share = 100m, poNumber = "PO-9", contacts }], ct).OkAsync(ct);
        Assert.Equal("contact-point-archived", (string)saved["warnings"]![0]!["code"]!);
        var after = saved["payors"]![0]!["contacts"]![0]!;
        Assert.Equal(((string?)null, "maria@contabil.example"), ((string?)after["emailId"], (string)after["email"]!));
    }

    private static string Path(JsonObject problem) => $"{problem["path"]}:{problem["code"]}";

    private static async Task<JsonObject> ProblemAsync(HttpResponseMessage response, CancellationToken ct)
    {
        var body = await response.Content.ReadAsStringAsync(ct);
        Assert.True(response.StatusCode == HttpStatusCode.UnprocessableEntity, $"{(int)response.StatusCode}: {body}");
        return JsonNode.Parse(body)!["problems"]!.AsArray().First()!.AsObject();
    }

    private static Task<JsonObject> ClientAsync(HttpClient api, string cnpj, CancellationToken ct) =>
        api.PostAsJsonAsync("/api/clients", new
        {
            person = new
            {
                kind = "Company",
                name = "Empresa " + cnpj,
                taxId = cnpj,
                emails = new[] { new { address = "financeiro@empresa.example", main = true } },
                addresses = new[] { new { street = "Rua Exemplo", municipalityCode = "3550308", main = true } },
            },
        }, ct).OkAsync(ct, HttpStatusCode.Created);

    private static async Task<JsonObject> MatterAsync(HttpClient api, JsonObject client, string title, CancellationToken ct) =>
        await api.PostAsJsonAsync("/api/matters", new { officeId = await StaffReferences.OfficeAsync(api), clientId = (string)client["id"]!, title }, ct).OkAsync(ct, HttpStatusCode.Created);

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
