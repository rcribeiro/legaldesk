using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using LegalDesk.Platform.Tenancy.Application;
using LegalDesk.TestSupport;
using Microsoft.Extensions.DependencyInjection;

namespace LegalDesk.Host.Api.Tests;

/// <summary>Contact Points on the Person (ADR-0035; docs/specs/person-contacts-and-names.md, slice 1). Synthetic data only.</summary>
public sealed class ContactPointApiTests(DatabaseFixture database)
{
    private const string Cnpj = "11222333000181";

    private static object Person(object[]? emails = null, object[]? phones = null, object[]? socialProfiles = null) => new
    {
        kind = "Company",
        name = "Empresa Exemplo Ltda",
        taxId = Cnpj,
        addresses = new[] { new { street = "Rua Exemplo", municipalityCode = "3550308", main = true } },
        emails,
        phones,
        socialProfiles,
    };

    [Fact]
    public async Task A_Person_keeps_several_e_mails_and_correcting_one_keeps_its_id_and_the_main_one()
    {
        var api = await ClientAsync("cp_emails");
        var ct = TestContext.Current.CancellationToken;

        var client = await JsonAsync(await api.PostAsJsonAsync("/api/clients", new
        {
            person = Person(emails: [new { address = "ana@empresa.example", main = true }, new { address = "ana.pessoal@email.example", label = "Pessoal" }]),
        }, ct), ct);
        var emails = client["person"]!["emails"]!.AsArray();
        Assert.Equal(["ana@empresa.example:true", "ana.pessoal@email.example:false"], emails.Select(e => $"{e!["address"]}:{e["main"]}"));
        Assert.Equal("ana@empresa.example", (string)client["person"]!["email"]!); // the main one, for compatibility
        var personal = (string)emails[1]!["id"]!;

        // Acceptance Example 1 (Person half): correcting the personal address changes it in place; the main one is unchanged.
        var edited = await JsonAsync(await api.PutAsJsonAsync($"/api/clients/{client["id"]}", Edit(client, Person(emails:
        [
            new { id = (string)emails[0]!["id"]!, address = "ana@empresa.example", main = true },
            new { id = personal, address = "ana.nova@email.example", main = false },
        ])), ct), ct);
        var after = edited["person"]!["emails"]!.AsArray();
        Assert.Equal((personal, "ana.nova@email.example"), ((string)after[1]!["id"]!, (string)after[1]!["address"]!));
        Assert.Equal("ana@empresa.example", (string)edited["person"]!["email"]!);

        // The Clients list finds the Client by its main e-mail.
        var list = await api.GetFromJsonAsync<JsonObject>("/api/clients?f=email:contains:empresa.example", ct);
        Assert.Single(list!["items"]!.AsArray());
    }

    [Fact]
    public async Task Removing_a_Contact_Point_archives_it_and_sending_it_back_restores_it()
    {
        var api = await ClientAsync("cp_archive");
        var ct = TestContext.Current.CancellationToken;
        var client = await JsonAsync(await api.PostAsJsonAsync("/api/clients", new
        {
            person = Person(emails: [new { address = "geral@empresa.example", main = true }, new { address = "financeiro@empresa.example", label = "Financeiro" }]),
        }, ct), ct);
        var main = (string)client["person"]!["emails"]![0]!["id"]!;
        var finance = (string)client["person"]!["emails"]![1]!["id"]!;

        // Left out: archived, never deleted (ADR-0035 §3). It stays in the response, flagged, with its id.
        var archived = await JsonAsync(await api.PutAsJsonAsync($"/api/clients/{client["id"]}",
            Edit(client, Person(emails: [new { id = main, address = "geral@empresa.example", main = true }])), ct), ct);
        var gone = archived["person"]!["emails"]!.AsArray().Single(e => (string)e!["id"]! == finance)!;
        Assert.True((bool)gone["archived"]!);
        Assert.False((bool)gone["main"]!);

        // Restored by sending it again, not archived.
        var restored = await JsonAsync(await api.PutAsJsonAsync($"/api/clients/{client["id"]}", Edit(archived, Person(emails:
        [
            new { id = main, address = "geral@empresa.example", main = true, archived = false },
            new { id = finance, address = "financeiro@empresa.example", main = false, archived = false },
        ])), ct), ct);
        Assert.All(restored["person"]!["emails"]!.AsArray(), e => Assert.False((bool)e!["archived"]!));
        Assert.Equal(2, restored["person"]!["emails"]!.AsArray().Count);
    }

    [Fact]
    public async Task The_same_e_mail_or_phone_twice_in_a_Person_is_refused()
    {
        var api = await ClientAsync("cp_duplicates");
        var ct = TestContext.Current.CancellationToken;

        // Acceptance Example 3: the same address ignoring case; the same phone typed differently (same digits).
        var email = await api.PostAsJsonAsync("/api/clients", new
        {
            person = Person(emails: [new { address = "ana@empresa.example", main = true }, new { address = "ANA@empresa.example" }]),
        }, ct);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, email.StatusCode);
        Assert.Equal(["person.emails[1].address:duplicate-email"], Problems(await JsonAsync(email, ct)));

        var phone = await api.PostAsJsonAsync("/api/clients", new
        {
            person = Person(phones: [new { number = "(11) 98765-4321", kind = "Mobile", main = true }, new { number = "11 987654321", kind = "Mobile" }]),
        }, ct);
        Assert.Equal(["person.phones[1].number:duplicate-phone"], Problems(await JsonAsync(phone, ct)));

        var rules = await api.PostAsJsonAsync("/api/clients", new
        {
            person = Person(emails: [new { address = "not-an-email", main = true }], phones: [new { number = "1234", main = false }]),
        }, ct);
        Assert.Equal(["person.emails[0].address:invalid-email", "person.phones[0].number:invalid-phone", "person.phones:one-main-phone"],
            Problems(await JsonAsync(rules, ct)));
    }

    [Fact]
    public async Task A_Social_Profile_URL_sets_its_network_and_the_external_ID_is_never_typed()
    {
        var api = await ClientAsync("cp_social");
        var ct = TestContext.Current.CancellationToken;

        // Acceptance Example 4.
        var client = await JsonAsync(await api.PostAsJsonAsync("/api/clients", new
        {
            person = Person(
                phones: [new { number = "(11) 98765-4321", kind = "Mobile", whatsApp = true, main = true }],
                socialProfiles: [new { handle = "https://www.linkedin.com/in/ana-exemplo", network = "Other", main = true }, new { handle = "@ana.exemplo", network = "Instagram", externalId = "typed" }]),
        }, ct), ct);
        var profiles = client["person"]!["socialProfiles"]!.AsArray();
        Assert.Equal(["LinkedIn:https://www.linkedin.com/in/ana-exemplo", "Instagram:@ana.exemplo"], profiles.Select(p => $"{p!["network"]}:{p["handle"]}"));
        Assert.All(profiles, p => Assert.Null(p!["externalId"]));
        var phone = client["person"]!["phones"]![0]!;
        Assert.Equal(("Mobile", true), ((string)phone["kind"]!, (bool)phone["whatsApp"]!));
        Assert.Equal("(11) 98765-4321", (string)client["person"]!["phone"]!);

        var noNetwork = await api.PostAsJsonAsync("/api/clients", new
        {
            person = Person(socialProfiles: [new { handle = "ana.exemplo", main = true }]),
        }, ct);
        Assert.Equal(["person.socialProfiles[0].network:required"], Problems(await JsonAsync(noNetwork, ct)));
    }

    [Fact]
    public async Task A_caller_that_sends_only_the_single_e_mail_and_phone_edits_the_main_ones()
    {
        var api = await ClientAsync("cp_compat");
        var ct = TestContext.Current.CancellationToken;

        // Callers written before Contact Points send email and phone only: they become (and then correct) the main entries.
        var client = await JsonAsync(await api.PostAsJsonAsync("/api/clients", new
        {
            person = new { kind = "Company", name = "Empresa Exemplo Ltda", taxId = Cnpj, email = "contato@empresa.example", phone = "(11) 3333-4444" },
        }, ct), ct);
        var email = Assert.Single(client["person"]!["emails"]!.AsArray())!;
        Assert.True((bool)email["main"]!);
        Assert.Equal("(11) 3333-4444", (string)Assert.Single(client["person"]!["phones"]!.AsArray())!["number"]!);

        var edited = await JsonAsync(await api.PutAsJsonAsync($"/api/clients/{client["id"]}",
            Edit(client, new { kind = "Company", name = "Empresa Exemplo Ltda", taxId = Cnpj, email = "novo@empresa.example", phone = "(11) 3333-4444" }), ct), ct);
        var corrected = Assert.Single(edited["person"]!["emails"]!.AsArray())!;
        Assert.Equal(((string)email["id"]!, "novo@empresa.example"), ((string)corrected["id"]!, (string)corrected["address"]!));
    }

    private static object Edit(JsonObject client, object person) => new
    {
        version = (int)client["version"]!,
        personVersion = (int)client["person"]!["version"]!,
        person,
        stage = "Active",
        openedOn = (string)client["openedOn"]!,
        acceptsNewMatters = true,
        confidential = false,
    };

    private static IReadOnlyList<string> Problems(JsonObject body) =>
        body["problems"]!.AsArray().Select(p => $"{p!["path"]}:{p["code"]}").ToList();

    private static async Task<JsonObject> JsonAsync(HttpResponseMessage response, CancellationToken ct) =>
        (await response.Content.ReadFromJsonAsync<JsonObject>(ct))!;

    private async Task<HttpClient> ClientAsync(string tenant)
    {
        var factory = new ApiFactory(database);
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<TenantProvisioner>().ProvisionAsync(tenant, "Synthetic Firm " + tenant, TestContext.Current.CancellationToken);
        }
        return factory.CreateClient().As("ana.admin", tenant, "tenant-admin", "user");
    }
}
