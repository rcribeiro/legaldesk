using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using LegalDesk.Modules.Legal.Domain;
using LegalDesk.Modules.Legal.Infrastructure;
using LegalDesk.Platform.Tenancy;
using LegalDesk.Platform.Tenancy.Application;
using LegalDesk.TestSupport;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace LegalDesk.Host.Api.Tests;

/// <summary>Acceptance Examples of docs/specs/matter-search.md, on a small synthetic Tenant. Synthetic data only.</summary>
public sealed class MatterSearchApiTests(DatabaseFixture database)
{
    private static readonly DateTimeOffset Now = DateTimeOffset.UtcNow;
    private static readonly DateOnly Today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(Now, LegalDesk.Platform.Calendar.Contracts.BusinessCalendar.DefaultTimeZone).DateTime);

    [Fact]
    public async Task The_picker_finds_Matters_by_code_client_tax_id_and_words_with_Recent_and_Favourites_first()
    {
        var s = await StartAsync("msearch_accept");
        await using var _ = s.Factory;
        var ct = TestContext.Current.CancellationToken;

        // 1. The empty box: Recent (time recorded yesterday) and Favourites (starred).
        var empty = await LookupAsync(s.Lawyer, "", ct);
        Assert.Equal(["1023/2"], Codes(empty["recent"]!));
        Assert.Equal(["2001/5"], Codes(empty["favorites"]!));
        Assert.True((bool)empty["favoritesAllowed"]!);

        // 2. A Matter Code, with any separator: exactly that Matter, first.
        foreach (var code in new[] { "1023/2", "1023-2", "1023.2" })
        {
            var exact = await LookupAsync(s.Lawyer, code, ct);
            Assert.Equal("1023/2", Codes(exact["items"]!)[0]);
            Assert.True((bool)exact["items"]![0]!["exactCode"]!);
        }

        // 3. A client code and a separator: the Client's chip and its Matters, the recent one first.
        var chip = await LookupAsync(s.Lawyer, "1023/", ct);
        Assert.Equal("1023", (string)chip["client"]!["code"]!);
        Assert.Equal(["1023/2", "1023/1"], Codes(chip["items"]!));
        // Highest number first after the Favourite (an index on both databases), here with numbers 1 to 5.
        Assert.Equal(["2001/5", "2001/4", "2001/3", "2001/2", "2001/1"], Codes((await LookupAsync(s.Lawyer, "2001/", ct))["items"]!));

        // 4. Words of the Client and of the title, accents ignored.
        Assert.Equal(["1023/1"], Codes((await LookupAsync(s.Lawyer, "avila trab", ct))["items"]!));

        // 5. A CNPJ root: every Matter of the Clients with it.
        Assert.Equal(["1023/1", "1023/2"], Codes((await LookupAsync(s.Lawyer, "12.345.678", ct))["items"]!).Order().ToList());

        // 6. A common word: the Favourite first, and "type another word" (more Clients match than one keystroke reads).
        var silva = await LookupAsync(s.Lawyer, "silva", ct);
        Assert.Equal("2001/5", Codes(silva["items"]!)[0]);
        Assert.Equal(20, silva["items"]!.AsArray().Count);
        Assert.True((bool)silva["more"]!);
        Assert.Equal(5, silva["clients"]!.AsArray().Count);

        // 7. Narrowed to a Client.
        Assert.Equal(["1023/2"], Codes((await LookupAsync(s.Lawyer, "locacao", ct, clientId: s.Avila))["items"]!));
        Assert.Empty((await LookupAsync(s.Lawyer, "locacao", ct, clientId: s.Silva))["items"]!.AsArray());

        // 8. Time entries blocked: listed, with the reason.
        (await s.Admin.PostAsJsonAsync($"/api/matters/{s.Matter1}/block-time-entries", new { reason = "Bloqueado" }, ct)).EnsureSuccessStatusCode();
        var blocked = Assert.Single((await LookupAsync(s.Lawyer, "reclamacao", ct))["items"]!.AsArray())!;
        Assert.Equal("time-entries-blocked", (string)blocked["unavailable"]!);

        // 9. Closed: disabled for a day after the close date, selectable before it.
        var closedOn = Today.AddDays(-3);
        (await s.Admin.PostAsJsonAsync($"/api/matters/{s.Matter2}/close", new { reason = "Encerrado", on = closedOn.ToString("yyyy-MM-dd") }, ct)).EnsureSuccessStatusCode();
        Assert.Equal("closed", (string)(await LookupAsync(s.Lawyer, "locacao", ct))["items"]![0]!["unavailable"]!);
        Assert.Null((string?)(await LookupAsync(s.Lawyer, "locacao", ct, workedOn: closedOn.AddDays(-1)))["items"]![0]!["unavailable"]);

        // 10. Recording for someone else shows that Professional's Recent and Favourites, not one's own.
        var forBruno = await JsonAsync(await s.Admin.GetAsync($"/api/time-entries/matter-lookup?professionalId={s.Bruno}", ct), ct);
        Assert.Equal(["1023/2"], Codes(forBruno["recent"]!));
        Assert.Equal(HttpStatusCode.Forbidden, (await s.Lawyer.GetAsync($"/api/time-entries/matter-lookup?professionalId={s.Carla}", ct)).StatusCode);

        // 11. Renaming the Client's Person rewrites only the Client's words: found at once, no Matter row rewritten.
        await using (var scope = s.Factory.Services.CreateTenantScope(s.Tenant))
        {
            var db = scope.ServiceProvider.GetRequiredService<LegalDbContext>();
            var before = await db.MatterSearchTerms.Where(t => t.ClientId == s.Avila).CountAsync(ct);
            var person = await db.Persons.SingleAsync(p => p.Name == "Construtora Ávila S.A.", ct);
            person.Update(new PersonData(PersonKind.Company, "Ávila Engenharia", TaxId: person.TaxId), "test", Now);
            await db.SaveChangesAsync(ct);
            Assert.Equal(before, await db.MatterSearchTerms.Where(t => t.ClientId == s.Avila).CountAsync(ct));
        }

        Assert.Equal(["1023/1", "1023/2"], Codes((await LookupAsync(s.Lawyer, "engenharia", ct))["items"]!).Order().ToList());
        Assert.Empty((await LookupAsync(s.Lawyer, "construtora", ct))["items"]!.AsArray());

        // Outside Time & Expense (the Vacation Matter, Reclassification Windows): the same search, without groups.
        var general = await JsonAsync(await s.Admin.GetAsync("/api/matters/lookup?q=1023%2F", ct), ct);
        Assert.Equal(2, general["items"]!.AsArray().Count);

        // Un-starring removes the Favourite.
        Assert.Equal(HttpStatusCode.NoContent, (await s.Lawyer.DeleteAsync($"/api/professionals/{s.Bruno}/favorite-matters/{s.Silva5}", ct)).StatusCode);
        Assert.Empty((await LookupAsync(s.Lawyer, "", ct))["favorites"]!.AsArray());
        Assert.Equal(HttpStatusCode.Forbidden, (await s.Lawyer.PutAsync($"/api/professionals/{s.Carla}/favorite-matters/{s.Silva5}", null, ct)).StatusCode);
    }

    [Fact]
    [QueryBudget("GET /api/matters?search= (words)")]
    [QueryBudget("GET /api/matters?search= (5 words)")]
    [QueryBudget("GET /api/matters?search= (broad)")]
    public async Task The_Matters_list_search_box_matches_like_the_picker()
    {
        var s = await StartAsync("msearch_list");
        await using var _ = s.Factory;
        var ct = TestContext.Current.CancellationToken;
        async Task<List<string>> ListAsync(string search) =>
            [.. (await JsonAsync(await s.Admin.GetAsync($"/api/matters?pageSize=100&search={Uri.EscapeDataString(search)}", ct), ct))["items"]!.AsArray()
                .Select(i => (string)i!["code"]!).Order()];

        // A Matter Code with any separator, a client code and separator, a CNPJ with or without punctuation, words in any order (I-06).
        Assert.Equal(["1023/2"], await ListAsync("1023/2"));
        Assert.Equal(["1023/2"], await ListAsync("1023-2"));
        Assert.Equal(["1023/1", "1023/2"], await ListAsync("1023/"));
        Assert.Equal(["1023/1", "1023/2"], await ListAsync("12.345.678/0001-90"));
        Assert.Equal(["1023/1", "1023/2"], await ListAsync("12345678000190"));
        Assert.Equal(["1023/1"], await ListAsync("trab avila"));
        Assert.Empty(await ListAsync("inexistente"));
        Assert.Equal(["1023/1"], await ListAsync("trab avila x")); // a single letter is ignored
        Assert.Empty(await ListAsync("balhista")); // a word matches the start of a word, not any part of it

        // Two words, one of them narrow: a fixed number of commands whatever the Tenant's size.
        var measured = await s.Admin.MeasuredAsync("GET /api/matters?search= (words)",
            new HttpRequestMessage(HttpMethod.Get, "/api/matters?pageSize=25&search=trab%20avila"), ct);
        Assert.Single((await JsonAsync(measured, ct))["items"]!.AsArray());

        // Five words, all narrow: still a fixed number of commands.
        var five = await s.Admin.MeasuredAsync("GET /api/matters?search= (5 words)",
            new HttpRequestMessage(HttpMethod.Get, "/api/matters?pageSize=25&search=reclamacao%20trab%20joao%20souza%20avila"), ct);
        Assert.Single((await JsonAsync(five, ct))["items"]!.AsArray());

        // A word as common as "silva" (more Clients than the picker reads) still lists, bounded: the matches among the seed set
        // (the first 200 Silva Clients' Matters, in index order), flagged partial; never all 255, never a walk of the table.
        var broadResponse = await s.Admin.MeasuredAsync("GET /api/matters?search= (broad)",
            new HttpRequestMessage(HttpMethod.Get, "/api/matters?search=silva&pageSize=25&sort=code"), ct);
        var broad = await JsonAsync(broadResponse, ct);
        Assert.Equal(25, broad["items"]!.AsArray().Count);
        Assert.True((bool)broad["partial"]!);
        Assert.InRange((int)broad["total"]!, 25, 254);
        Assert.All(broad["items"]!.AsArray(), i => Assert.Contains("SILVA", ((string)i!["clientName"]!).ToUpperInvariant(), StringComparison.Ordinal));
        Assert.Equal(["2001/1", "2001/2", "2001/3", "2001/4", "2001/5"], await ListAsync("silva 2001")); // a narrow word bounds it: exact
        Assert.False((bool)(await JsonAsync(await s.Admin.GetAsync("/api/matters?search=trab", ct), ct))["partial"]!);

        // The seed is a bounded index range (client_id IN (...) ORDER BY client_id, id, then a row limit), never a numbering of every
        // Matter (ROW_NUMBER() OVER (PARTITION BY ...)), which EF Core may produce for a per-Client Take.
        await using (var scope = s.Factory.Services.CreateTenantScope(s.Tenant))
        {
            var db = scope.ServiceProvider.GetRequiredService<LegalDbContext>();
            var filter = await LegalDesk.Modules.Legal.Application.MatterSearchService.WhereMatchesAsync(db, db.Matters.AsNoTracking(), "silva", false, false, ct);
            Assert.True(filter.Partial);
            var sql = filter.Query.ToQueryString();
            Assert.DoesNotContain("ROW_NUMBER", sql, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("PARTITION BY", sql, StringComparison.OrdinalIgnoreCase);
        }

        // The export of a broad search has every match, counted and written in the worker.
        var queued = await JsonAsync(await s.Admin.PostAsJsonAsync("/api/exports", new { list = "matters", query = "search=silva" }, ct), ct, HttpStatusCode.Accepted);
        var runner = s.Factory.Services.GetRequiredService<LegalDesk.Platform.Jobs.Application.JobRunner>();
        await runner.StartDueAsync([s.Tenant], ct);
        await runner.DrainAsync();
        var link = await JsonAsync(await s.Admin.PostAsync($"/api/exports/{(string)queued["id"]!}/download", null, ct), ct);
        var csv = System.Text.Encoding.UTF8.GetString(await s.Admin.GetByteArrayAsync((string)link["url"]!, ct)).TrimStart('\uFEFF');
        Assert.Equal(255, csv.Split("\r\n", StringSplitOptions.RemoveEmptyEntries).Length - 1); // 2001's five and the 250 Silva Clients' one each

        // The status counts and the total follow the search.
        var page = await JsonAsync(await s.Admin.GetAsync("/api/matters?search=1023%2F&pageSize=1", ct), ct);
        Assert.Equal(2, (int)page["total"]!);
        Assert.Single(page["items"]!.AsArray());
    }

    [Fact]
    public async Task Search_terms_follow_title_and_number_changes_and_new_Matters()
    {
        var s = await StartAsync("msearch_maint");
        await using var _ = s.Factory;
        var ct = TestContext.Current.CancellationToken;
        var created = await JsonAsync(await s.Admin.PostAsJsonAsync("/api/matters",
            new { clientId = s.Avila.ToString(), title = "Due diligence imobiliária", requestingProfessionalId = s.Bruno }, ct), ct, HttpStatusCode.Created);
        // My Matters: Bruno is its Requesting Professional (ADR-0051).
        Assert.Contains((string)created["id"]!, (await LookupAsync(s.Lawyer, "", ct))["mine"]!.AsArray().Select(i => (string)i!["id"]!));
        var id = (string)created["id"]!;
        Assert.Equal(id, (string)(await LookupAsync(s.Lawyer, "imob dilig", ct))["items"]![0]!["id"]!);

        var edit = new { version = (int)created["version"]!, title = "Parecer societário", openedOn = (string)created["openedOn"]! };
        (await s.Admin.PutAsJsonAsync($"/api/matters/{id}", edit, ct)).EnsureSuccessStatusCode();
        Assert.Empty((await LookupAsync(s.Lawyer, "imobiliaria", ct))["items"]!.AsArray());
        Assert.Equal(id, (string)Assert.Single((await LookupAsync(s.Lawyer, "societario", ct))["items"]!.AsArray())!["id"]!);
    }

    [Fact]
    public async Task The_migration_backfill_writes_the_same_terms_as_the_application()
    {
        var s = await StartAsync("msearch_backfill");
        await using var _ = s.Factory;
        var ct = TestContext.Current.CancellationToken;
        await using var scope = s.Factory.Services.CreateTenantScope(s.Tenant);
        var db = scope.ServiceProvider.GetRequiredService<LegalDbContext>();
        async Task<(List<string> Matters, List<string> Clients)> ReadAsync() => (
            (await db.MatterSearchTerms.AsNoTracking().Select(t => new { t.MatterId, t.Term, t.ClientId, t.Source }).ToListAsync(ct))
                .Select(t => $"{t.MatterId}|{t.Term}|{t.ClientId}|{t.Source}").Order(StringComparer.Ordinal).ToList(),
            (await db.ClientSearchTerms.AsNoTracking().Select(t => new { t.ClientId, t.Term }).ToListAsync(ct))
                .Select(t => $"{t.ClientId}|{t.Term}").Order(StringComparer.Ordinal).ToList());

        var written = await ReadAsync();
        Assert.NotEmpty(written.Matters);
        await db.MatterSearchTerms.ExecuteDeleteAsync(ct);
        await db.ClientSearchTerms.ExecuteDeleteAsync(ct);
        var oracle = db.Database.ProviderName!.Contains("Oracle", StringComparison.Ordinal);
        foreach (var sql in SearchTermsBackfill.Sql(oracle).Append(MatterCodesBackfill.TermsSql(oracle)))
        {
            await db.Database.ExecuteSqlRawAsync(sql, ct);
        }

        var backfilled = await ReadAsync();
        Assert.Equal(written.Matters, backfilled.Matters);
        Assert.Equal(written.Clients, backfilled.Clients);
    }

    [Fact]
    public async Task A_tax_id_finds_its_Clients_Matters_whatever_its_digits()
    {
        // (stored tax ID, what the User types): a CNPJ root ending in 9, nines everywhere, a CPF ending in 9, an alphanumeric
        // CNPJ root. One Tenant for every case (each Tenant costs seconds to provision on Oracle).
        (string TaxId, string Typed)[] cases =
        [
            ("12345679000109", "12.345.679"), ("99999999000199", "99999999"), ("99999999000199", "99.999.999/0001-99"),
            ("19999999999", "199.999.999-99"), ("12ABC345000199", "12ABC345"),
        ];
        const string tenant = "mstax";
        var factory = new ApiFactory(database);
        await using var _ = factory;
        var ct = TestContext.Current.CancellationToken;
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<TenantProvisioner>().ProvisionAsync(tenant, "Synthetic Firm", ct);
        }

        var matterOf = new Dictionary<string, Guid>(StringComparer.Ordinal);
        await using (var scope = factory.Services.CreateTenantScope(tenant))
        {
            var db = scope.ServiceProvider.GetRequiredService<LegalDbContext>();
            var code = 7000;
            foreach (var taxId in cases.Select(c => c.TaxId).Append("12345678000190").Distinct())
            {
                var person = Person.Create(new PersonData(PersonKind.Company, $"Empresa Fictícia {code}", TaxId: taxId), "test", Now);
                db.Persons.Add(person);
                var client = Client.Create((code++).ToString(System.Globalization.CultureInfo.InvariantCulture), person,
                    new ClientData(ClientStage.Active, Today, true, false, null, null), "test", Now);
                db.Clients.Add(client);
                var matter = Matter.Create(client, "1", MatterCodeFormat.Standard, new MatterData($"Consultoria fiscal {code}", null, null, Today, false, null), "test", Now);
                db.Matters.Add(matter);
                matterOf[taxId] = matter.Id;
            }

            await db.SaveChangesAsync(ct);
        }

        var api = factory.CreateClient().As("ana.admin", tenant, "tenant-admin", "user");
        foreach (var (taxId, typed) in cases)
        {
            var found = await JsonAsync(await api.GetAsync($"/api/matters/lookup?q={Uri.EscapeDataString(typed)}", ct), ct);
            Assert.Equal([matterOf[taxId].ToString()], found["items"]!.AsArray().Select(i => (string)i!["id"]!));
        }
    }

    private static List<string> Codes(JsonNode list) => list.AsArray().Select(i => $"{i!["clientCode"]}/{i["number"]}").ToList();

    private static async Task<JsonObject> LookupAsync(HttpClient api, string q, CancellationToken ct, Guid? clientId = null, DateOnly? workedOn = null) =>
        await JsonAsync(await api.GetAsync(
            $"/api/time-entries/matter-lookup?q={Uri.EscapeDataString(q)}{(clientId is { } c ? $"&clientId={c}" : "")}{(workedOn is { } d ? $"&workedOn={d:yyyy-MM-dd}" : "")}", ct), ct);

    private static async Task<JsonObject> JsonAsync(HttpResponseMessage response, CancellationToken ct, HttpStatusCode expected = HttpStatusCode.OK)
    {
        var body = await response.Content.ReadAsStringAsync(ct);
        Assert.True(response.StatusCode == expected, $"{response.StatusCode}: {body}");
        return JsonNode.Parse(body)!.AsObject();
    }

    private sealed record Setup(
        ApiFactory Factory, string Tenant, HttpClient Admin, HttpClient Lawyer, string Bruno, string Carla, Guid Avila, Guid Silva, Guid Matter1, Guid Matter2, Guid Silva5);

    /// <summary>
    /// The spec's synthetic Tenant: Client 1023 "Construtora Ávila S.A." with Matters 1 and 2; Client 2001 "Silva Advogados
    /// Associados" with Matters 1-5; 250 more Clients named Silva (more than one keystroke reads); Bruno recorded time on 1023/2
    /// yesterday and starred 2001/5.
    /// </summary>
    private async Task<Setup> StartAsync(string tenant)
    {
        var ct = TestContext.Current.CancellationToken;
        var factory = new ApiFactory(database);
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<TenantProvisioner>().ProvisionAsync(tenant, $"Synthetic Firm {tenant}", ct);
        }

        Guid avila, silva, m1, m2, silva5;
        await using (var scope = factory.Services.CreateTenantScope(tenant))
        {
            var db = scope.ServiceProvider.GetRequiredService<LegalDbContext>();
            var opened = Today.AddYears(-1);
            Client NewClient(string code, string name, string? taxId)
            {
                var person = Person.Create(new PersonData(PersonKind.Company, name, TaxId: taxId), "test", Now);
                db.Persons.Add(person);
                var client = Client.Create(code, person, new ClientData(ClientStage.Active, opened, true, false, null, null), "test", Now);
                db.Clients.Add(client);
                return client;
            }

            Matter NewMatter(Client client, string number, string title)
            {
                var matter = Matter.Create(client, number, MatterCodeFormat.Standard, new MatterData(title, null, null, opened, false, null), "test", Now);
                db.Matters.Add(matter);
                return matter;
            }

            var a = NewClient("1023", "Construtora Ávila S.A.", "12345678000190");
            m1 = NewMatter(a, "1", "Reclamação trabalhista João Souza").Id;
            m2 = NewMatter(a, "2", "Contrato de locação sede").Id;
            var b = NewClient("2001", "Silva Advogados Associados", null);
            for (var i = 1; i <= 4; i++)
            {
                NewMatter(b, i.ToString(System.Globalization.CultureInfo.InvariantCulture), $"Assunto {i}");
            }

            silva5 = NewMatter(b, "5", "Assessoria contínua").Id;
            for (var i = 0; i < 250; i++)
            {
                NewMatter(NewClient((3000 + i).ToString(System.Globalization.CultureInfo.InvariantCulture), $"Silva Fictício {i}", null), "1", $"Consultoria {i}");
            }

            await db.SaveChangesAsync(ct);
            await db.SetCounterAtLeastAsync($"matter:{a.Id}", 2, ct);
            (avila, silva) = (a.Id, b.Id);
        }

        var admin = factory.CreateClient().As("ana.admin", tenant, "tenant-admin", "user");
        var lawyer = factory.CreateClient().As("bruno.lawyer", tenant, "user");
        var category = (string)(await JsonAsync(await admin.PostAsJsonAsync("/api/professional-categories", new { code = "ADV", name = "Advogado" }, ct), ct, HttpStatusCode.Created))["id"]!;
        async Task<string> ProfessionalAsync(string name, string cpf, string initials, string? login)
        {
            var person = (string)(await JsonAsync(await admin.PostAsJsonAsync("/api/persons", new { kind = "Individual", name, taxId = cpf }, ct), ct, HttpStatusCode.Created))["id"]!;
            return (string)(await JsonAsync(await admin.PostAsJsonAsync("/api/professionals",
                new { personId = person, initials, startedOn = "2024-01-02", login, period = new { officeId = await StaffReferences.OfficeAsync(admin), practiceGroupId = await StaffReferences.PracticeGroupAsync(admin), categoryId = category, partner = false, dailyHours = 8m } }, ct), ct, HttpStatusCode.Created))["id"]!;
        }

        var bruno = await ProfessionalAsync("Bruno Fictício", "39053344705", "BF", "bruno.lawyer");
        var carla = await ProfessionalAsync("Carla Fictícia", "11144477735", "CF", null);
        var type = (string)(await JsonAsync(await admin.PostAsJsonAsync("/api/activity-types", new { name = "Pesquisa" }, ct), ct, HttpStatusCode.Created))["id"]!;
        await JsonAsync(await lawyer.PostAsJsonAsync("/api/time-entries", new
        {
            professionalId = bruno,
            matterId = m2.ToString(),
            activityTypeId = type,
            workedOn = Today.AddDays(-1).ToString("yyyy-MM-dd"),
            minutes = 60,
            narrative = "Revisão",
            billable = true,
        }, ct), ct, HttpStatusCode.Created);
        Assert.Equal(HttpStatusCode.NoContent, (await lawyer.PutAsync($"/api/professionals/{bruno}/favorite-matters/{silva5}", null, ct)).StatusCode);
        return new Setup(factory, tenant, admin, lawyer, bruno, carla, avila, silva, m1, m2, silva5);
    }
}
