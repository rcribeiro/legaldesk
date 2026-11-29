using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using LegalDesk.Platform.Tenancy.Application;
using LegalDesk.TestSupport;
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

        // Paging is stable: two pages of 5 sorted by a column every row shares never overlap.
        var first = Codes(await JsonAsync(await api.GetAsync("/api/clients?sort=status&pageSize=5&page=1", ct), ct));
        var second = Codes(await JsonAsync(await api.GetAsync("/api/clients?sort=status&pageSize=5&page=2", ct), ct));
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
        var csv = await api.GetStringAsync("/api/clients/export?sort=-code&f=openedOn:lte:2024-01-02", ct);
        var lines = csv.TrimStart('﻿').Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
        Assert.StartsWith("code;name;", lines[0], StringComparison.Ordinal);
        Assert.Equal(["\"2\"", "\"1\""], lines.Skip(1).Select(l => l.Split(';')[0]));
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
    public async Task Matters_time_entries_professionals_and_categories_sort_and_filter()
    {
        var api = await AdminAsync("list_others");
        var ct = TestContext.Current.CancellationToken;
        var category = (string)(await JsonAsync(await api.PostAsJsonAsync("/api/professional-categories", new { code = "ADV", name = "Advogado" }, ct), ct, HttpStatusCode.Created))["id"]!;
        await JsonAsync(await api.PostAsJsonAsync("/api/professional-categories", new { code = "EST", name = "Estagiário" }, ct), ct, HttpStatusCode.Created);

        async Task<string> ProfessionalAsync(string name, string cpf, string initials)
        {
            var person = (string)(await JsonAsync(await api.PostAsJsonAsync("/api/persons", new { kind = "Individual", name, taxId = cpf }, ct), ct, HttpStatusCode.Created))["id"]!;
            return (string)(await JsonAsync(await api.PostAsJsonAsync("/api/professionals",
                new { personId = person, initials, startedOn = "2024-01-02", period = new { categoryId = category, partner = initials == "BF", dailyHours = 8m } }, ct), ct, HttpStatusCode.Created))["id"]!;
        }

        var bruno = await ProfessionalAsync("Bruno Fictício", "39053344705", "BF");
        await ProfessionalAsync("Álvaro Fictício", "11144477735", "AF");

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
            await JsonAsync(await api.PostAsJsonAsync("/api/time-entries", new
            {
                professionalId = bruno,
                matterId = matters[0],
                activityTypeId = type,
                workedOn = day,
                minutes,
                narrative = $"Trabalho {minutes}",
                billable = minutes != 60,
            }, ct), ct, HttpStatusCode.Created);
        }

        var entries = await JsonAsync(await api.GetAsync("/api/time-entries?sort=-minutes&f=minutes:gte:60", ct), ct);
        Assert.Equal([120, 60], entries["items"]!.AsArray().Select(i => (int)i!["minutes"]!));
        Assert.Equal(180, (long)entries["totals"]!["minutes"]!); // the totals follow the filters
        var billable = await JsonAsync(await api.GetAsync("/api/time-entries?sort=workedOn&f=billable:eq:true&f=narrative:contains:trabalho", ct), ct);
        Assert.Equal(["2024-03-01", "2024-03-02"], billable["items"]!.AsArray().Select(i => (string)i!["workedOn"]!));
        Assert.Equal(0, (int)(await JsonAsync(await api.GetAsync("/api/time-entries?f=narrative:empty", ct), ct))["total"]!);
        Assert.Equal(1, (int)(await JsonAsync(await api.GetAsync("/api/time-entries?f=narrative:notContains:120&f=narrative:contains:trabalho%203", ct), ct))["total"]!);
        var csv = await api.GetStringAsync("/api/time-entries/export?sort=minutes", ct);
        Assert.Equal(4, csv.Split("\r\n", StringSplitOptions.RemoveEmptyEntries).Length);

        // In memory, Portuguese order ignoring accents: Álvaro before Bruno.
        var professionals = await JsonAsync(await api.GetAsync("/api/professionals?sort=name", ct), ct);
        Assert.Equal(["AF", "BF"], professionals["items"]!.AsArray().Select(i => (string)i!["initials"]!));
        var partners = await JsonAsync(await api.GetAsync("/api/professionals?f=partner:eq:true&f=name:contains:ficticio", ct), ct);
        Assert.Equal(["BF"], partners["items"]!.AsArray().Select(i => (string)i!["initials"]!));

        var categories = (await api.GetFromJsonAsync<JsonArray>("/api/professional-categories?sort=-professionals&f=active:eq:true", ct))!;
        Assert.Equal(["ADV", "EST"], categories.Select(c => (string)c!["code"]!));
        var types = (await api.GetFromJsonAsync<JsonArray>("/api/activity-types?f=name:startsWith:pesq", ct))!;
        Assert.Single(types);
    }

    private static IEnumerable<string> Codes(JsonObject page) => page["items"]!.AsArray().Select(i => (string)i!["code"]!).ToList();

    private async Task<HttpClient> AdminAsync(string tenant)
    {
        var factory = new ApiFactory(database);
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<TenantProvisioner>().ProvisionAsync(tenant, "Synthetic Firm " + tenant, TestContext.Current.CancellationToken);
        }

        return factory.CreateClient().As("ana.admin", tenant, "tenant-admin", "user");
    }

    private static async Task<JsonObject> JsonAsync(HttpResponseMessage response, CancellationToken ct, HttpStatusCode expected = HttpStatusCode.OK)
    {
        var body = await response.Content.ReadAsStringAsync(ct);
        Assert.True(response.StatusCode == expected, $"{response.StatusCode}: {body}");
        return JsonNode.Parse(body)!.AsObject();
    }
}
