using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using LegalDesk.Modules.Legal.Application;
using LegalDesk.Modules.Legal.Infrastructure;
using LegalDesk.Platform.Tenancy;
using LegalDesk.Platform.Tenancy.Application;
using LegalDesk.TestSupport;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace LegalDesk.Host.Api.Tests;

/// <summary>
/// Column sorting, combined filters and CSV export on the lists (docs/ux/list-parity.md). Runs on PostgreSQL and Oracle, so it also
/// proves the queries are portable (ADR-0026). Synthetic data only.
/// </summary>
public sealed class ListQueryApiTests(DatabaseFixture database)
{
    [Fact]
    public async Task Clients_sort_by_any_column_codes_by_value_and_combine_filters()
    {
        var api = await AdminAsync("list_clients");
        var ct = TestContext.Current.CancellationToken;
        // Twelve foreign Clients (no tax ID needed): codes 1..12, opened on different days.
        for (var i = 1; i <= 12; i++)
        {
            await JsonAsync(await api.PostAsJsonAsync("/api/clients", new
            {
                person = new { kind = "Foreign", name = $"Cliente {(char)('M' - i)} Fictício", addresses = new[] { new { street = "Main St", city = "Austin", country = "US", main = true } } },
                openedOn = $"2024-01-{i:00}",
            }, ct), ct, HttpStatusCode.Created);
        }

        // Codes sort by value: 2 before 10, and descending 12 first.
        var byCode = await JsonAsync(await api.GetAsync("/api/clients?sort=code&pageSize=100", ct), ct);
        Assert.Equal(Enumerable.Range(1, 12).Select(i => i.ToString()), Codes(byCode));
        var byCodeDescending = await JsonAsync(await api.GetAsync("/api/clients?sort=-code&pageSize=3", ct), ct);
        Assert.Equal(["12", "11", "10"], Codes(byCodeDescending));

        // Default: by name. Client 12 has the name that comes first ('A').
        var byName = await JsonAsync(await api.GetAsync("/api/clients?pageSize=1", ct), ct);
        Assert.Equal("12", Codes(byName).Single());

        // Paging is stable: two keyset pages of 5 sorted by a column every row shares never overlap.
        var firstPage = await JsonAsync(await api.GetAsync("/api/clients?sort=status&pageSize=5", ct), ct);
        var first = Codes(firstPage);
        var second = Codes(await JsonAsync(await api.GetAsync($"/api/clients?sort=status&pageSize=5&after={Uri.EscapeDataString((string)firstPage["next"]!)}", ct), ct));
        Assert.Empty(first.Intersect(second));

        // Conditions combine (AND): opened from the 3rd to the 8th, name containing "fictí" (accent and case as typed), code not 5.
        var filtered = await JsonAsync(await api.GetAsync(
            "/api/clients?sort=-openedOn&f=openedOn:between:2024-01-03,2024-01-08&f=name:contains:CLIENTE&f=code:notContains:5", ct), ct);
        Assert.Equal(["8", "7", "6", "4", "3"], Codes(filtered));
        Assert.Equal(5, (int)filtered["total"]!);
        Assert.Equal(5, (int)filtered["counts"]!["all"]!);

        // Enum and text operators; % and _ are matched literally.
        Assert.Equal(12, (int)(await JsonAsync(await api.GetAsync("/api/clients?f=kind:in:Foreign&f=stage:notIn:Lead,Prospect", ct), ct))["total"]!);
        Assert.Equal(0, (int)(await JsonAsync(await api.GetAsync("/api/clients?f=name:contains:%25", ct), ct))["total"]!);
        Assert.Equal(12, (int)(await JsonAsync(await api.GetAsync("/api/clients?f=taxId:empty", ct), ct))["total"]!);
        Assert.Equal(1, (int)(await JsonAsync(await api.GetAsync("/api/clients?f=code:eq:10", ct), ct))["total"]!);

        // The export holds what the list shows, in its order.
        var csv = await api.ExportStringAsync("clients", "sort=-code&f=openedOn:lte:2024-01-02", ct);
        var lines = csv.TrimStart('﻿').Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
        Assert.StartsWith(ExportClient.Headers("code", "name") + ";", lines[0], StringComparison.Ordinal);
        Assert.Equal(["\"2\"", "\"1\""], lines.Skip(1).Select(l => l.Split(';')[0]));
    }

    [Fact]
    [QueryBudget("GET /api/clients (first page)")]
    [QueryBudget("GET /api/clients (next page)")]
    [QueryBudget("GET /api/matters (first page)")]
    [QueryBudget("GET /api/matters (next page)")]
    public async Task The_Clients_and_Matters_lists_read_a_page_in_a_fixed_number_of_queries()
    {
        // ADR-0048: the first page counts (total and status tabs), the next ones only read their rows after the cursor.
        var api = await AdminAsync("list_budget");
        var ct = TestContext.Current.CancellationToken;
        for (var i = 1; i <= 4; i++)
        {
            var client = (string)(await JsonAsync(await api.PostAsJsonAsync("/api/clients", new
            {
                person = new { kind = "Foreign", name = $"Cliente {i} Fictício", addresses = new[] { new { street = "Main St", city = "Austin", country = "US", main = true } } },
                openedOn = "2024-01-02",
            }, ct), ct, HttpStatusCode.Created))["id"]!;
            await JsonAsync(await api.PostAsJsonAsync("/api/matters", new { clientId = client, title = $"Assunto {i}", openedOn = "2024-01-02" }, ct), ct, HttpStatusCode.Created);
        }

        foreach (var list in new[] { "clients", "matters" })
        {
            var first = await JsonAsync(await api.MeasuredGetAsync($"GET /api/{list} (first page)", $"/api/{list}?pageSize=2", ct), ct);
            Assert.Equal(4, (int)first["total"]!);
            var next = await JsonAsync(await api.MeasuredGetAsync(
                $"GET /api/{list} (next page)", $"/api/{list}?pageSize=2&after={Uri.EscapeDataString((string)first["next"]!)}", ct), ct);
            Assert.Equal(2, next["items"]!.AsArray().Count);
            Assert.Null(next["total"]);
        }
    }

    [Fact]
    public async Task A_keyset_page_seeks_on_the_leading_key_with_one_inclusive_range()
    {
        // ADR-0048: the next page's bound on the first sort key is one parameter and >= or <=, never "k < @a OR k = @b", which
        // PostgreSQL can only filter by (a deep page read most of the table); the ties after it are the OR tail.
        const string tenant = "list_seek_sql";
        var ct = TestContext.Current.CancellationToken;
        var factory = new ApiFactory(database);
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<TenantProvisioner>().ProvisionAsync(tenant, "Synthetic Firm " + tenant, ct);
        }

        var api = factory.CreateClient().As("ana.admin", tenant, "tenant-admin", "user");
        for (var i = 1; i <= 3; i++)
        {
            await JsonAsync(await api.PostAsJsonAsync("/api/clients", new
            {
                person = new { kind = "Foreign", name = $"Cliente {i} Fictício", addresses = new[] { new { street = "Main St", city = "Austin", country = "US", main = true } } },
                openedOn = $"2024-03-0{i}",
            }, ct), ct, HttpStatusCode.Created);
        }

        foreach (var (sort, comparison) in new[] { ("-openedOn", "<="), ("openedOn", ">=") })
        {
            var cursor = (string)(await JsonAsync(await api.GetAsync($"/api/clients?sort={sort}&pageSize=1", ct), ct))["next"]!;
            await using var scope = factory.Services.CreateTenantScope(tenant);
            var db = scope.ServiceProvider.GetRequiredService<LegalDbContext>();
            Assert.True(ClientService.Fields.TryParse(sort, null, out var criteria, out _));
            var sql = criteria.PageQuery(db.Clients.AsNoTracking(), db.Database, c => c.Id, cursor, 25).ToQueryString();
            Assert.Matches(new Regex($@"opened_on""?\)?\s*{comparison}\s*[@:]", RegexOptions.IgnoreCase), sql);
        }
    }

    [Fact]
    public async Task Keyset_pages_walk_every_order_without_gaps_or_repeats_across_ties_and_nulls()
    {
        var api = await AdminAsync("list_keyset");
        var ct = TestContext.Current.CancellationToken;
        // Eleven Clients: names in three groups of ties (one name with an accent), opening days shared by pairs, so most sort keys
        // tie and only the id tells rows apart.
        var clients = new List<string>();
        for (var i = 1; i <= 11; i++)
        {
            var name = (i % 3) switch { 0 => "Ágil Fictícia", 1 => "Beta Fictícia", _ => "agil fictícia" };
            clients.Add((string)(await JsonAsync(await api.PostAsJsonAsync("/api/clients", new
            {
                person = new { kind = "Foreign", name, addresses = new[] { new { street = "Main St", city = "Austin", country = "US", main = true } } },
                openedOn = $"2024-02-{(i + 1) / 2:00}",
            }, ct), ct, HttpStatusCode.Created))["id"]!);
        }

        // Matters under four of them with the same two titles (a title is unique per Client only); none is closed (closedOn null)
        // and none has an Office or Parent (null references).
        foreach (var client in clients.Take(4))
        {
            foreach (var title in new[] { "Consultoria", "Auditoria" })
            {
                await JsonAsync(await api.PostAsJsonAsync("/api/matters", new { clientId = client, title, openedOn = "2024-02-01" }, ct), ct, HttpStatusCode.Created);
            }
        }

        foreach (var sort in new[] { "", "name", "-name", "status", "-openedOn,name", "code", "-code", "stage,-openedOn", "closedOn,-name", "-openIssues,name", "confidential,clientGroupId" })
        {
            await AssertWalkAsync(api, $"/api/clients?sort={sort}", 11, ct);
        }

        foreach (var sort in new[] { "", "title", "-title", "closedOn", "-closedOn", "officeId,-title", "-parentMatterId", "-number,clientCode", "active,-openedOn" })
        {
            await AssertWalkAsync(api, $"/api/matters?sort={sort}", 8, ct);
        }

        // Reference Lists too: Client Groups with and without a code and an English name (null keys).
        for (var i = 1; i <= 7; i++)
        {
            await JsonAsync(await api.PostAsJsonAsync("/api/reference-lists/client-groups", new
            {
                code = i % 2 == 0 ? $"{i % 3}0{i}" : null,
                name = $"Grupo {i}",
                nameEn = i % 3 == 0 ? "Group" : null,
            }, ct), ct, HttpStatusCode.Created);
        }

        var groups = (int)(await JsonAsync(await api.GetAsync("/api/reference-lists/client-groups", ct), ct))["total"]!;
        foreach (var sort in new[] { "", "-name", "code", "-code", "nameEn,-name", "-nameEn", "active,code" })
        {
            await AssertWalkAsync(api, $"/api/reference-lists/client-groups?sort={sort}", groups, ct);
        }

        // A cursor that isn't one, or one read in another order, is refused: the client starts again from the first page.
        var page = await JsonAsync(await api.GetAsync("/api/clients?sort=code&pageSize=2", ct), ct);
        var cursor = Uri.EscapeDataString((string)page["next"]!);
        foreach (var path in new[] { $"/api/clients?sort=name&after={cursor}", "/api/clients?after=not-a-cursor", $"/api/clients?sort=-code&after={cursor}" })
        {
            var refused = await JsonAsync(await api.GetAsync(path, ct), ct, HttpStatusCode.BadRequest);
            Assert.Contains("invalid-cursor", refused.ToJsonString(), StringComparison.Ordinal);
        }
    }

    /// <summary>Walks <paramref name="path"/> 3 rows a page by its cursors: the same rows, in the same order, as one page of all.</summary>
    private static async Task AssertWalkAsync(HttpClient api, string path, int expected, CancellationToken ct)
    {
        static IEnumerable<string> Ids(JsonObject page) => page["items"]!.AsArray().Select(i => (string)i!["id"]!);
        var whole = await JsonAsync(await api.GetAsync($"{path}&pageSize=100", ct), ct);
        Assert.Equal(expected, (int)whole["total"]!);
        Assert.Null(whole["next"]?.GetValue<string>());
        var walked = new List<string>();
        string? next = null;
        do
        {
            var page = await JsonAsync(await api.GetAsync($"{path}&pageSize=3{(next is null ? "" : $"&after={Uri.EscapeDataString(next)}")}", ct), ct);
            if (next is null)
            {
                Assert.Equal(expected, (int)page["total"]!);
            }
            else
            {
                // Only the first page counts (the client keeps its total), unless a page opened from a link asks with count=true.
                Assert.Null(page["total"]);
                var counted = await JsonAsync(await api.GetAsync($"{path}&pageSize=3&count=true&after={Uri.EscapeDataString(next)}", ct), ct);
                Assert.Equal(expected, (int)counted["total"]!);
            }

            walked.AddRange(Ids(page));
            next = page["next"]?.GetValue<string>();
            Assert.True(walked.Count <= expected, path);
        }
        while (next is not null);

        Assert.Equal(Ids(whole), walked);
    }

    [Fact]
    public async Task Unknown_fields_operators_and_values_are_refused_with_400()
    {
        var api = await AdminAsync("list_refuse");
        var ct = TestContext.Current.CancellationToken;
        foreach (var (query, code) in new[]
        {
            ("sort=person.Name", "unknown-sort-field"),
            ("sort=email", "unknown-sort-field"), // filterable, not sortable
            ("f=customFields:contains:x", "unknown-filter-field"),
            ("f=openedOn:contains:2024", "unknown-filter-operator"),
            ("f=openedOn:gte:01/02/2024", "bad-filter-value"),
            ("f=stage:in:Lead,Nope", "bad-filter-value"),
            ("f=openedOn:between:2024-01-01", "bad-filter-value"),
        })
        {
            var response = await api.GetAsync($"/api/clients?{query}", ct);
            var body = await response.Content.ReadAsStringAsync(ct);
            Assert.True(response.StatusCode == HttpStatusCode.BadRequest, $"{query}: {response.StatusCode} {body}");
            Assert.Contains($"\"{code}\"", body, StringComparison.Ordinal);
        }

        Assert.Equal(HttpStatusCode.BadRequest, (await api.GetAsync("/api/matters?sort=nope", ct)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await api.GetAsync("/api/time-entries?f=minutes:gte:abc", ct)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await api.GetAsync("/api/time-entries?sort=narrative", ct)).StatusCode); // a LOB on Oracle
        Assert.Equal(HttpStatusCode.BadRequest, (await api.GetAsync("/api/time-entries?f=narrative:startsWith:x", ct)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await api.GetAsync("/api/professionals?sort=taxId", ct)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await api.GetAsync("/api/data-issues?sort=recordId", ct)).StatusCode);
    }

    [Fact]
    [QueryBudget("GET /api/time-entries (first page)")]
    [QueryBudget("GET /api/time-entries (next page)")]
    public async Task Matters_time_entries_professionals_and_categories_sort_and_filter()
    {
        var (api, lawyer) = await UsersAsync("list_others");
        var ct = TestContext.Current.CancellationToken;
        var category = (string)(await JsonAsync(await api.PostAsJsonAsync("/api/professional-categories", new { code = "ADV", name = "Advogado" }, ct), ct, HttpStatusCode.Created))["id"]!;
        await JsonAsync(await api.PostAsJsonAsync("/api/professional-categories", new { code = "EST", name = "Estagiário" }, ct), ct, HttpStatusCode.Created);

        async Task<string> ProfessionalAsync(string name, string cpf, string initials)
        {
            var person = (string)(await JsonAsync(await api.PostAsJsonAsync("/api/persons", new { kind = "Individual", name, taxId = cpf }, ct), ct, HttpStatusCode.Created))["id"]!;
            return (string)(await JsonAsync(await api.PostAsJsonAsync("/api/professionals",
                new { personId = person, initials, startedOn = "2024-01-02", login = initials == "BF" ? "bruno.lawyer" : null, period = new { officeId = await StaffReferences.OfficeAsync(api), practiceGroupId = await StaffReferences.PracticeGroupAsync(api), categoryId = category, partner = initials == "BF", dailyHours = 8m } }, ct), ct, HttpStatusCode.Created))["id"]!;
        }

        var bruno = await ProfessionalAsync("Bruno Fictício", "39053344705", "BF");
        var alvaro = await ProfessionalAsync("Álvaro Fictício", "11144477735", "AF");

        var client = (string)(await JsonAsync(await api.PostAsJsonAsync("/api/clients", new
        {
            person = new { kind = "Company", name = "Empresa Fictícia Ltda", taxId = "11222333000181", addresses = new[] { new { street = "Rua Exemplo", municipalityCode = "3550308", main = true } } },
        }, ct), ct, HttpStatusCode.Created))["id"]!;
        var matters = new List<string>();
        foreach (var title in new[] { "Consultoria", "Auditoria", "Contencioso" })
        {
            matters.Add((string)(await JsonAsync(await api.PostAsJsonAsync("/api/matters", new { clientId = client, title, openedOn = "2024-01-02" }, ct), ct, HttpStatusCode.Created))["id"]!);
        }

        var byTitle = await JsonAsync(await api.GetAsync("/api/matters?sort=-title", ct), ct);
        Assert.Equal(["Contencioso", "Consultoria", "Auditoria"], byTitle["items"]!.AsArray().Select(i => (string)i!["title"]!));
        var notAudit = await JsonAsync(await api.GetAsync($"/api/matters?f=title:startsWith:con&f=clientId:in:{client}&sort=title", ct), ct);
        Assert.Equal(["Consultoria", "Contencioso"], notAudit["items"]!.AsArray().Select(i => (string)i!["title"]!));

        var type = (string)(await JsonAsync(await api.PostAsJsonAsync("/api/activity-types", new { name = "Pesquisa" }, ct), ct, HttpStatusCode.Created))["id"]!;
        foreach (var (day, minutes) in new[] { ("2024-03-01", 30), ("2024-03-02", 120), ("2024-03-03", 60) })
        {
            var entry = await JsonAsync(await api.PostAsJsonAsync("/api/time-entries", new
            {
                professionalId = bruno,
                matterId = matters[0],
                activityTypeId = type,
                workedOn = day,
                minutes,
                narrative = $"Trabalho {minutes}",
            }, ct), ct, HttpStatusCode.Created);
            if (minutes == 60)
            {
                await BillingActions.NonBillableAsync(api, (string)entry["id"]!, ct); // a billing action (ADR-0053 §7)
            }
        }

        var entries = await JsonAsync(await api.GetAsync("/api/time-entries?sort=-minutes&f=minutes:gte:60", ct), ct);
        Assert.Equal([120, 60], entries["items"]!.AsArray().Select(i => (int)i!["minutes"]!));
        Assert.Equal(180, (long)entries["totals"]!["minutes"]!); // the totals follow the filters
        var billable = await JsonAsync(await api.GetAsync("/api/time-entries?sort=workedOn&f=billable:eq:true&f=narrative:contains:trabalho", ct), ct);
        Assert.Equal(["2024-03-01", "2024-03-02"], billable["items"]!.AsArray().Select(i => (string)i!["workedOn"]!));
        Assert.Equal(0, (int)(await JsonAsync(await api.GetAsync("/api/time-entries?f=narrative:empty", ct), ct))["total"]!);
        Assert.Equal(1, (int)(await JsonAsync(await api.GetAsync("/api/time-entries?f=narrative:notContains:120&f=narrative:contains:trabalho%203", ct), ct))["total"]!);
        var csv = await api.ExportStringAsync("time-entries", "sort=minutes", ct);
        Assert.Equal(4, csv.Split("\r\n", StringSplitOptions.RemoveEmptyEntries).Length);

        // Accents and case are ignored in the database too (search keys): "reuniao" finds "Reunião".
        await JsonAsync(await api.PostAsJsonAsync("/api/time-entries", new
        {
            professionalId = alvaro,
            matterId = matters[1],
            activityTypeId = type,
            workedOn = "2024-03-04",
            minutes = 45,
            narrative = "Reunião com o cliente",
            billable = true,
        }, ct), ct, HttpStatusCode.Created);
        Assert.Equal(1, (int)(await JsonAsync(await api.GetAsync("/api/time-entries?f=narrative:contains:REUNIAO", ct), ct))["total"]!);

        // A lawyer exports only their own time, and the Professionals list without any CPF.
        var own = await lawyer.ExportStringAsync("time-entries", "", ct);
        var ownRows = own.TrimStart('\uFEFF').Split("\r\n", StringSplitOptions.RemoveEmptyEntries).Skip(1).ToList();
        Assert.Equal(3, ownRows.Count);
        Assert.All(ownRows, r => Assert.Contains("\"BF\"", r, StringComparison.Ordinal));
        var people = await lawyer.ExportStringAsync("professionals", "sort=initials", ct);
        Assert.DoesNotContain(ExportClient.H("tax_id"), people.Split("\r\n")[0], StringComparison.Ordinal);
        Assert.DoesNotContain("39053344705", people, StringComparison.Ordinal);
        Assert.Equal(3, people.Split("\r\n", StringSplitOptions.RemoveEmptyEntries).Length);

        // In memory, Portuguese order ignoring accents: Álvaro before Bruno.
        var professionals = await JsonAsync(await api.GetAsync("/api/professionals?sort=name", ct), ct);
        Assert.Equal(["AF", "BF"], professionals["items"]!.AsArray().Select(i => (string)i!["initials"]!));
        var partners = await JsonAsync(await api.GetAsync("/api/professionals?f=partner:eq:true&f=name:contains:ficticio", ct), ct);
        Assert.Equal(["BF"], partners["items"]!.AsArray().Select(i => (string)i!["initials"]!));

        var categories = (await api.GetFromJsonAsync<JsonArray>("/api/professional-categories?sort=-professionals&f=active:eq:true", ct))!;
        Assert.Equal(["ADV", "EST"], categories.Select(c => (string)c!["code"]!));
        var types = (await api.GetFromJsonAsync<JsonArray>("/api/activity-types?f=name:startsWith:pesq", ct))!;
        Assert.Single(types);
        await JsonAsync(await api.PostAsJsonAsync("/api/activity-types", new { name = "Audiência" }, ct), ct, HttpStatusCode.Created);
        var accented = (await api.GetFromJsonAsync<JsonArray>("/api/activity-types?f=name:eq:audiencia&sort=name", ct))!;
        Assert.Equal(["Audiência"], accented.Select(t => (string)t!["name"]!));
        var byName = (await api.GetFromJsonAsync<JsonArray>("/api/activity-types?sort=name", ct))!;
        Assert.Equal(["Audiência", "Pesquisa"], byName.Select(t => (string)t!["name"]!));

        // Matter titles, accents ignored.
        await JsonAsync(await api.PostAsJsonAsync("/api/matters", new { clientId = client, title = "Petição inicial", openedOn = "2024-01-02" }, ct), ct, HttpStatusCode.Created);
        var petition = await JsonAsync(await api.GetAsync("/api/matters?f=title:contains:peticao", ct), ct);
        Assert.Equal(["Petição inicial"], petition["items"]!.AsArray().Select(i => (string)i!["title"]!));

        // Codes sort by value, ignoring leading zeros: 2, 007, 10.
        foreach (var code in new[] { "10", "007", "2" })
        {
            await JsonAsync(await api.PostAsJsonAsync("/api/professional-categories", new { code, name = $"Categoria {code}" }, ct), ct, HttpStatusCode.Created);
        }

        var byCode = (await api.GetFromJsonAsync<JsonArray>("/api/professional-categories?sort=code&f=name:startsWith:categoria", ct))!;
        Assert.Equal(["2", "007", "10"], byCode.Select(c => (string)c!["code"]!));

        // Time entries page by keyset too: four more on one day with equal minutes, so the day, the minutes and often the moment
        // tie and only the id tells them apart; every order walks the eight entries without gaps or repeats.
        for (var i = 0; i < 4; i++)
        {
            await JsonAsync(await api.PostAsJsonAsync("/api/time-entries", new
            {
                professionalId = bruno,
                matterId = matters[2],
                activityTypeId = type,
                workedOn = "2024-03-02",
                minutes = 30,
                narrative = "Empate",
            }, ct), ct, HttpStatusCode.Created);
        }

        foreach (var sort in new[] { "", "workedOn", "-minutes,workedOn", "billable,-createdAt", "approvalStatus", "-deferredUntil", "billingStatus,minutes" })
        {
            await AssertWalkAsync(api, $"/api/time-entries?sort={sort}", 8, ct);
        }

        // The first page counts and sums; the next ones only read their rows (ADR-0048).
        var firstEntries = await JsonAsync(await api.MeasuredGetAsync("GET /api/time-entries (first page)", "/api/time-entries?pageSize=3", ct), ct);
        Assert.Equal(8, (int)firstEntries["total"]!);
        var nextEntries = await JsonAsync(await api.MeasuredGetAsync(
            "GET /api/time-entries (next page)", $"/api/time-entries?pageSize=3&after={Uri.EscapeDataString((string)firstEntries["next"]!)}", ct), ct);
        Assert.Equal(3, nextEntries["items"]!.AsArray().Count);
        Assert.Null(nextEntries["totals"]);
    }

    [Fact]
    public async Task Client_names_match_and_sort_ignoring_case_and_accents_and_exports_mask_CPFs_without_the_Permission()
    {
        var (api, lawyer) = await UsersAsync("list_accents");
        var ct = TestContext.Current.CancellationToken;
        async Task CreateAsync(string name, string? tradeName, string stage, string kind = "Foreign", string? taxId = null) =>
            await JsonAsync(await api.PostAsJsonAsync("/api/clients", new
            {
                person = new
                {
                    kind,
                    name,
                    tradeName,
                    taxId,
                    addresses = kind == "Foreign"
                        ? new object[] { new { street = "Main St", city = "Austin", country = "US", main = true } }
                        : [new { street = "Rua Exemplo", municipalityCode = "3550308", main = true }],
                },
                stage,
            }, ct), ct, HttpStatusCode.Created);

        await CreateAsync("José Fictício", null, "Active");
        await CreateAsync("álvaro Fictício", "Ávila", "Prospect");
        await CreateAsync("Bruno Exemplo", null, "Lead");
        await CreateAsync("carla Exemplo", "Bela", "Active");
        await CreateAsync("Ana Ébano", null, "Prospect", "Individual", "39053344705");
        await CreateAsync("=HYPERLINK(\"http://x\")", null, "Active");

        static IEnumerable<string> Names(JsonObject page) => page["items"]!.AsArray().Select(i => (string)i!["name"]!).ToList();
        Assert.Equal(["José Fictício"], Names(await JsonAsync(await api.GetAsync("/api/clients?f=name:contains:jose", ct), ct)));
        Assert.Equal(["álvaro Fictício"], Names(await JsonAsync(await api.GetAsync("/api/clients?f=name:eq:%20ALVARO%20FICTICIO%20", ct), ct)));
        Assert.Equal(["Ana Ébano"], Names(await JsonAsync(await api.GetAsync("/api/clients?f=name:startsWith:ana%20eb", ct), ct)));

        // The same order on PostgreSQL and Oracle: case and accents ignored, then the text.
        Assert.Equal(["=HYPERLINK(\"http://x\")", "álvaro Fictício", "Ana Ébano", "Bruno Exemplo", "carla Exemplo", "José Fictício"],
            Names(await JsonAsync(await api.GetAsync("/api/clients?sort=name&pageSize=100", ct), ct)));

        // Empty values come last when ascending and first when descending, as both databases and the in-memory lists do.
        var byTrade = Names(await JsonAsync(await api.GetAsync("/api/clients?sort=tradeName,name&pageSize=100", ct), ct)).ToList();
        Assert.Equal(["álvaro Fictício", "carla Exemplo"], byTrade.Take(2));
        Assert.Equal(["carla Exemplo", "álvaro Fictício"], Names(await JsonAsync(await api.GetAsync("/api/clients?sort=-tradeName&pageSize=100", ct), ct)).TakeLast(2));

        // Stages sort by their lifecycle (Lead, Prospect, Active), not by the stored English names.
        var byStage = (await JsonAsync(await api.GetAsync("/api/clients?sort=stage,name&pageSize=100", ct), ct))["items"]!.AsArray().Select(i => (string)i!["stage"]!).ToList();
        Assert.Equal(["Lead", "Prospect", "Prospect", "Active", "Active", "Active"], byStage);

        // The full CPF is exported only with clients.export-tax-ids (the Administrator has it; the default Advogado doesn't).
        var full = await api.ExportStringAsync("clients", "f=name:startsWith:ana", ct);
        Assert.Contains("\"39053344705\"", full, StringComparison.Ordinal);
        var masked = await lawyer.ExportStringAsync("clients", "f=name:startsWith:ana", ct);
        Assert.Contains("\"***.533.447-**\"", masked, StringComparison.Ordinal);
        Assert.DoesNotContain("39053344705", masked, StringComparison.Ordinal);

        // A name that looks like a formula is neutralised in the file.
        var all = await api.ExportStringAsync("clients", "sort=name", ct);
        Assert.Contains("\"'=HYPERLINK(\"\"http://x\"\")\"", all, StringComparison.Ordinal);
    }

    private static IEnumerable<string> Codes(JsonObject page) => page["items"]!.AsArray().Select(i => (string)i!["code"]!).ToList();

    private async Task<HttpClient> AdminAsync(string tenant) => (await UsersAsync(tenant)).Admin;

    /// <summary>A Tenant Admin, and a lawyer with the default Profile (Advogado).</summary>
    private async Task<(HttpClient Admin, HttpClient Lawyer)> UsersAsync(string tenant)
    {
        var factory = new ApiFactory(database);
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<TenantProvisioner>().ProvisionAsync(tenant, "Synthetic Firm " + tenant, TestContext.Current.CancellationToken);
        }

        return (factory.CreateClient().As("ana.admin", tenant, "tenant-admin", "user"), factory.CreateClient().As("bruno.lawyer", tenant, "user"));
    }

    private static async Task<JsonObject> JsonAsync(HttpResponseMessage response, CancellationToken ct, HttpStatusCode expected = HttpStatusCode.OK)
    {
        var body = await response.Content.ReadAsStringAsync(ct);
        Assert.True(response.StatusCode == expected, $"{response.StatusCode}: {body}");
        return JsonNode.Parse(body)!.AsObject();
    }
}
