using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using LegalDesk.Modules.Legal.Domain;
using LegalDesk.Modules.Legal.Infrastructure;
using LegalDesk.Platform.Tenancy;
using LegalDesk.Platform.Tenancy.Application;
using LegalDesk.Platform.Tenancy.Contracts;
using LegalDesk.TestSupport;
using Microsoft.EntityFrameworkCore;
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

    [Fact]
    public async Task Archiving_keeps_the_entry_as_saved_and_restoring_it_validates_it_again()
    {
        var api = await ClientAsync("cp_archive_edit");
        var ct = TestContext.Current.CancellationToken;
        var client = await JsonAsync(await api.PostAsJsonAsync("/api/clients", new
        {
            person = Person(emails: [new { address = "geral@empresa.example", main = true }, new { address = "financeiro@empresa.example" }]),
        }, ct), ct);
        var main = (string)client["person"]!["emails"]![0]!["id"]!;
        var finance = (string)client["person"]!["emails"]![1]!["id"]!;

        // Archived with values edited to garbage, a null address and an overlong label: the values are ignored, never stored.
        var archived = await api.PutAsJsonAsync($"/api/clients/{client["id"]}", Edit(client, Person(emails:
        [
            new { id = main, address = "geral@empresa.example", label = (string?)null, main = true, archived = false },
            new { id = finance, address = (string?)null, label = (string?)new string('x', 500), main = true, archived = true },
        ])), ct);
        Assert.Equal(HttpStatusCode.OK, archived.StatusCode);
        var body = await JsonAsync(archived, ct);
        var kept = body["person"]!["emails"]!.AsArray().Single(e => (string)e!["id"]! == finance)!;
        Assert.Equal(("financeiro@empresa.example", true, false), ((string)kept["address"]!, (bool)kept["archived"]!, (bool)kept["main"]!));
        Assert.Null(kept["label"]);
        Assert.NotNull(kept["archivedAt"]);

        // Restoring it with an invalid value is checked like a new entry.
        var restore = await api.PutAsJsonAsync($"/api/clients/{client["id"]}", Edit(body, Person(emails:
        [
            new { id = main, address = "geral@empresa.example", main = true },
            new { id = finance, address = "not-an-email", main = false },
        ])), ct);
        Assert.Equal(["person.emails[1].address:invalid-email"], Problems(await JsonAsync(restore, ct)));

        // A new entry can't arrive archived: nothing would have checked it.
        var unsaved = await api.PutAsJsonAsync($"/api/clients/{client["id"]}", Edit(body, Person(emails:
        [
            new { id = main, address = "geral@empresa.example", main = true },
            new { id = (string?)null, address = "x", main = false, archived = true },
        ])), ct);
        Assert.Equal(["person.emails[1]:contact-point-not-saved"], Problems(await JsonAsync(unsaved, ct)));
    }

    [Fact]
    public async Task A_Social_Profile_is_a_handle_or_a_web_address_never_another_scheme()
    {
        var api = await ClientAsync("cp_social_scheme");
        var ct = TestContext.Current.CancellationToken;
        foreach (var handle in new[] { "javascript:alert(1)", "data:text/html,<b>x</b>", "JAVASCRIPT:alert(1)", "@ana exemplo" })
        {
            var refused = await api.PostAsJsonAsync("/api/clients", new
            {
                person = Person(socialProfiles: [new { handle, network = "Website", main = true }]),
            }, ct);
            Assert.Equal(["person.socialProfiles[0].handle:invalid-social-profile"], Problems(await JsonAsync(refused, ct)));
        }
    }

    [Fact]
    public async Task The_phone_filter_compares_digits_of_the_main_phone()
    {
        var api = await ClientAsync("cp_phone_filter");
        var ct = TestContext.Current.CancellationToken;
        await api.PostAsJsonAsync("/api/clients", new
        {
            person = Person(phones: [new { number = "(11) 98765-4321", kind = "Mobile", main = true }]),
        }, ct);

        Assert.Single((await api.GetFromJsonAsync<JsonObject>("/api/clients?f=" + Uri.EscapeDataString("phone:startsWith:(11) 9876"), ct))!["items"]!.AsArray());
        Assert.Single((await api.GetFromJsonAsync<JsonObject>("/api/clients?f=" + Uri.EscapeDataString("phone:contains:98765 4321"), ct))!["items"]!.AsArray());
        Assert.Empty((await api.GetFromJsonAsync<JsonObject>("/api/clients?f=phone:contains:5555", ct))!["items"]!.AsArray());
    }

    [Fact]
    public async Task Merging_archives_moved_Contact_Points_the_kept_Person_already_has_and_the_next_save_succeeds()
    {
        var factory = new ApiFactory(database);
        var ct = TestContext.Current.CancellationToken;
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<TenantProvisioner>().ProvisionAsync("cp_merge", "Synthetic Firm cp_merge", ct);
        }
        var api = factory.CreateClient().As("ana.admin", "cp_merge", "tenant-admin", "user");
        var client = await JsonAsync(await api.PostAsJsonAsync("/api/clients", new
        {
            person = Person(emails: [new { address = "geral@empresa.example", main = true }], phones: [new { number = "(11) 3333-4444", main = true }]),
        }, ct), ct);
        var keptId = Guid.Parse((string)client["person"]!["id"]!);
        var keptEmail = (string)client["person"]!["emails"]![0]!["id"]!;

        Guid mergedId;
        await using (var scope = factory.Services.CreateTenantScope("cp_merge"))
        {
            var db = scope.ServiceProvider.GetRequiredService<LegalDbContext>();
            var duplicate = LegalDesk.Modules.Legal.Domain.Person.Create(new PersonData(PersonKind.Company, "EMPRESA EXEMPLO", TaxId: Cnpj,
                Emails: [new("GERAL@empresa.example", Main: true), new("outro@empresa.example")], Phones: [new("11 33334444", Main: true)]), "migration", DateTimeOffset.UtcNow);
            db.Persons.Add(duplicate);
            await db.SaveChangesAsync(ct);
            mergedId = duplicate.Id;
        }

        var merged = await JsonAsync(await api.PostAsJsonAsync("/api/persons/merge", new
        {
            keepId = keptId,
            mergeIds = new[] { mergedId },
            person = new { kind = "Company", name = "Empresa Exemplo Ltda", taxId = Cnpj, email = "geral@empresa.example" },
        }, ct), ct);
        var active = merged["emails"]!.AsArray().Where(e => !(bool)e!["archived"]!).ToList();
        Assert.Equal(["geral@empresa.example:True", "outro@empresa.example:False"], active.Select(e => $"{e!["address"]}:{(bool)e["main"]!}"));
        Assert.Equal(keptEmail, (string)active[0]!["id"]!); // the kept Person's own stays
        Assert.Single(merged["phones"]!.AsArray(), p => !(bool)p!["archived"]!);

        // The Client screen sends the lists back as they came: the save is valid (no duplicate among active entries).
        var reloaded = await api.GetFromJsonAsync<JsonObject>($"/api/clients/{client["id"]}", ct);
        var person = reloaded!["person"]!;
        var saved = await api.PutAsJsonAsync($"/api/clients/{client["id"]}", Edit(reloaded, new
        {
            kind = "Company",
            name = "Empresa Exemplo Ltda",
            taxId = Cnpj,
            addresses = person["addresses"],
            emails = person["emails"],
            phones = person["phones"],
            socialProfiles = person["socialProfiles"],
        }), ct);
        Assert.Equal(HttpStatusCode.OK, saved.StatusCode);
    }

    [Fact]
    public async Task The_database_refuses_a_second_main_entry_at_commit_on_both_providers()
    {
        var factory = new ApiFactory(database);
        var ct = TestContext.Current.CancellationToken;
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<TenantProvisioner>().ProvisionAsync("cp_one_main", "Synthetic Firm cp_one_main", ct);
        }

        await using var tenant = factory.Services.CreateTenantScope("cp_one_main");
        var db = tenant.ServiceProvider.GetRequiredService<LegalDbContext>();
        var person = LegalDesk.Modules.Legal.Domain.Person.Create(new PersonData(PersonKind.Foreign, "Example Corp",
            Emails: [new("a@example.com", Main: true), new("b@example.com")]), "test", DateTimeOffset.UtcNow);
        db.Persons.Add(person);
        await db.SaveChangesAsync(ct);

        // Moving "main" from one row to the other in one save passes (the check waits for the commit)...
        var second = person.Emails.Single(e => !e.Main).Id;
        person.Update(new PersonData(PersonKind.Foreign, "Example Corp",
            Emails: [new("a@example.com", Id: person.Emails.Single(e => e.Main).Id), new("b@example.com", Main: true, Id: second)]), "test", DateTimeOffset.UtcNow);
        await db.SaveChangesAsync(ct);

        // ...but a writer that leaves two main entries is refused, and the error is recognised.
        var sql = db.IsOracle() ? "UPDATE PERSON_EMAIL SET MAIN = 1" : "UPDATE person_email SET main = TRUE";
        var error = await Record.ExceptionAsync(async () =>
        {
            await using var transaction = await db.Database.BeginTransactionAsync(ct);
            await db.Database.ExecuteSqlRawAsync(sql, ct);
            await transaction.CommitAsync(ct);
        });
        Assert.NotNull(error);
        Assert.True(OneMainContactPoint.Refused(error!), error!.ToString());
    }

    [Fact]
    public async Task After_a_merge_a_moved_Social_Profile_becomes_main_when_the_kept_Person_has_none_and_the_next_save_succeeds()
    {
        var factory = new ApiFactory(database);
        var ct = TestContext.Current.CancellationToken;
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<TenantProvisioner>().ProvisionAsync("cp_merge_social", "Synthetic Firm cp_merge_social", ct);
        }
        var api = factory.CreateClient().As("ana.admin", "cp_merge_social", "tenant-admin", "user");
        var client = await JsonAsync(await api.PostAsJsonAsync("/api/clients", new { person = Person() }, ct), ct);
        var keptId = Guid.Parse((string)client["person"]!["id"]!);

        Guid mergedId;
        await using (var scope = factory.Services.CreateTenantScope("cp_merge_social"))
        {
            var db = scope.ServiceProvider.GetRequiredService<LegalDbContext>();
            var duplicate = LegalDesk.Modules.Legal.Domain.Person.Create(new PersonData(PersonKind.Company, "EMPRESA EXEMPLO", TaxId: Cnpj,
                SocialProfiles: [new("https://www.linkedin.com/company/exemplo", Main: true)]), "migration", DateTimeOffset.UtcNow);
            db.Persons.Add(duplicate);
            await db.SaveChangesAsync(ct);
            mergedId = duplicate.Id;
        }

        var merged = await JsonAsync(await api.PostAsJsonAsync("/api/persons/merge", new
        {
            keepId = keptId,
            mergeIds = new[] { mergedId },
            person = new { kind = "Company", name = "Empresa Exemplo Ltda", taxId = Cnpj, email = "nobody@nowhere.example" },
        }, ct), ct);
        var profile = Assert.Single(merged["socialProfiles"]!.AsArray())!;
        Assert.True((bool)profile["main"]!);
        Assert.Empty(merged["emails"]!.AsArray()); // a chosen e-mail neither Person has is ignored

        var reloaded = (await api.GetFromJsonAsync<JsonObject>($"/api/clients/{client["id"]}", ct))!;
        var person = reloaded["person"]!;
        var saved = await api.PutAsJsonAsync($"/api/clients/{client["id"]}", Edit(reloaded, new
        {
            kind = "Company",
            name = "Empresa Exemplo Ltda",
            taxId = Cnpj,
            addresses = person["addresses"],
            emails = person["emails"],
            phones = person["phones"],
            socialProfiles = person["socialProfiles"],
        }), ct);
        Assert.Equal(HttpStatusCode.OK, saved.StatusCode);
    }

    [Fact]
    public async Task A_phone_filter_without_digits_is_refused_with_its_own_problem()
    {
        var api = await ClientAsync("cp_phone_nodigits");
        var ct = TestContext.Current.CancellationToken;
        var response = await api.GetAsync("/api/clients?f=phone:contains:abc", ct);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(["f:phone-filter-no-digits"], Problems(await JsonAsync(response, ct)));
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
