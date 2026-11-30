using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using LegalDesk.Modules.Legal.Contracts;
using LegalDesk.Modules.Legal.Domain;
using LegalDesk.Modules.Legal.Infrastructure;
using LegalDesk.Platform.DataIssues.Contracts;
using LegalDesk.Platform.Tenancy;
using LegalDesk.Platform.Tenancy.Application;
using LegalDesk.TestSupport;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace LegalDesk.Host.Api.Tests;

/// <summary>Acceptance Examples of docs/specs/matter-numbering.md (ADR-0049). Synthetic data only.</summary>
public sealed class MatterNumberingApiTests(DatabaseFixture database)
{
    [Fact]
    public async Task Matters_are_numbered_per_Client_typed_numbers_raise_the_counter_and_taken_ones_are_refused()
    {
        var (factory, api, ct) = await StartAsync("num_client");
        await using var _ = factory;

        // Typed codes are off for a new Tenant.
        var refused = await api.PostAsJsonAsync("/api/clients", ClientBody("Empresa Recusada", "1023"), ct);
        Assert.Equal("code:manual-numbers-off", await ProblemAsync(refused, ct));

        await SettingsAsync(api, new() { ["legal.manualNumbers"] = "allowed" }, ct);
        var avila = await CreateClientAsync(api, "Construtora Ávila", "1023", ct);
        var silva = await CreateClientAsync(api, "Silva Advogados", "2001", ct);

        // 1. Each Client starts at 1.
        Assert.Equal("1023/1", (string)(await CreateMatterAsync(api, avila, "Contrato de locação", ct))["code"]!);
        Assert.Equal("1023/2", (string)(await CreateMatterAsync(api, avila, "Reclamação trabalhista", ct))["code"]!);
        Assert.Equal("2001/1", (string)(await CreateMatterAsync(api, silva, "Parecer", ct))["code"]!);

        // 4. A typed number above the counter raises it; a taken one is refused, naming the Matter that has it.
        Assert.Equal("1023/15", (string)(await CreateMatterAsync(api, avila, "Assessoria", ct, number: "15"))["code"]!);
        Assert.Equal("1023/16", (string)(await CreateMatterAsync(api, avila, "Consultoria", ct))["code"]!);
        var taken = await api.PostAsJsonAsync("/api/matters", new { clientId = avila, title = "Outro", number = "2" }, ct);
        Assert.Equal("number:number-taken", await ProblemAsync(taken, ct));

        // 3. Numbering per Client needs the client code in the format; 2. across the firm, Clients that share numbers can't drop it.
        await SettingsProblemAsync(api, new() { ["legal.matterCodeFormat"] = "{number}" }, "format-needs-client", ct);
        await SettingsProblemAsync(api, new() { ["legal.matterNumberScope"] = "tenant", ["legal.matterCodeFormat"] = "{number:6}" }, "matter-code-collision", ct);
        await SettingsProblemAsync(api, new() { ["legal.matterCodeFormat"] = "{client}{number}" }, "format-needs-separator", ct);

        // 5. A format change rewrites every code in the background; the old way of typing still finds the Matter.
        await SettingsAsync(api, new() { ["legal.matterCodeFormat"] = "{client}-{number:3}" }, ct);
        var status = await JsonAsync(await api.GetAsync("/api/matters/numbering/rewrite", ct), ct);
        Assert.Equal((5L, 0L), ((long)status["total"]!, (long)status["rewritten"]!));
        await using (var scope = factory.Services.CreateTenantScope("num_client"))
        {
            var rewrite = scope.ServiceProvider.GetRequiredService<IMatterCodeRewrite>();
            Assert.Equal(5, await rewrite.RunBatchAsync(ct));
            Assert.Equal(0, await rewrite.RunBatchAsync(ct));
        }

        status = await JsonAsync(await api.GetAsync("/api/matters/numbering/rewrite", ct), ct);
        Assert.Equal((long)status["total"]!, (long)status["rewritten"]!); // nothing left to rewrite
        var byOldTyping = await JsonAsync(await api.GetAsync("/api/matters/lookup?q=1023%2F2", ct), ct);
        Assert.Equal("1023-002", (string)byOldTyping["items"]![0]!["code"]!);
        var byNewCode = await JsonAsync(await api.GetAsync("/api/matters/lookup?q=1023.015", ct), ct);
        Assert.Equal("1023-015", (string)byNewCode["items"]![0]!["code"]!);
        Assert.Equal("1023-017", (string)(await CreateMatterAsync(api, avila, "Novo depois do formato", ct))["code"]!);
    }

    [Fact]
    public async Task Numbering_across_the_firm_continues_after_the_highest_number_and_never_repeats_under_concurrency()
    {
        var (factory, api, ct) = await StartAsync("num_tenant");
        await using var _ = factory;
        await SettingsAsync(api, new() { ["legal.matterNumberScope"] = "tenant", ["legal.matterCodeFormat"] = "{number:6}", ["legal.manualNumbers"] = "allowed" }, ct);
        var first = await CreateClientAsync(api, "Empresa Um", null, ct);
        var second = await CreateClientAsync(api, "Empresa Dois", null, ct);

        // 2. The last Matter of the firm is 104,233: the next is 104234, whatever its Client.
        Assert.Equal("104233", (string)(await CreateMatterAsync(api, first, "Migrado", ct, number: "104233"))["code"]!);
        Assert.Equal("104234", (string)(await CreateMatterAsync(api, second, "Seguinte", ct))["code"]!);
        var taken = await api.PostAsJsonAsync("/api/matters", new { clientId = second, title = "Repetido", number = "104233" }, ct);
        Assert.Equal("number:number-taken", await ProblemAsync(taken, ct));

        // Twenty Users saving at once: twenty different numbers, in sequence, none refused.
        var created = await Task.WhenAll(Enumerable.Range(0, 20).Select(i =>
            CreateMatterAsync(factory.CreateClient().As("ana.admin", "num_tenant", "tenant-admin", "user"), i % 2 == 0 ? first : second, $"Paralelo {i}", ct)));
        var numbers = created.Select(m => long.Parse((string)m["number"]!, System.Globalization.CultureInfo.InvariantCulture)).Order().ToList();
        Assert.Equal(Enumerable.Range(104235, 20).Select(n => (long)n), numbers);

        // The whole code finds the Matter.
        var found = await JsonAsync(await api.GetAsync("/api/matters/lookup?q=104234", ct), ct);
        Assert.Equal("104234", (string)found["items"]![0]!["code"]!);
    }

    [Fact]
    public async Task Switching_the_scope_on_a_firm_with_Matters_continues_after_the_new_scope_s_highest_number_both_ways()
    {
        var (factory, api, ct) = await StartAsync("num_switch");
        await using var _ = factory;
        var first = await CreateClientAsync(api, "Empresa Troca Um", null, ct);
        var second = await CreateClientAsync(api, "Empresa Troca Dois", null, ct);
        for (var i = 0; i < 3; i++)
        {
            await CreateMatterAsync(api, first, $"Primeiro {i}", ct);
        }

        await CreateMatterAsync(api, second, "Segundo 0", ct); // first: 1-3, second: 1

        // Per Client → firm-wide: the firm's counter was never used, yet the next number is above every Client's.
        await SettingsAsync(api, new() { ["legal.matterNumberScope"] = "tenant" }, ct);
        Assert.Equal("4", (string)(await CreateMatterAsync(api, second, "Firma 1", ct))["number"]!);
        Assert.Equal("5", (string)(await CreateMatterAsync(api, first, "Firma 2", ct))["number"]!);

        // Firm-wide → per Client: each Client's counter is behind the firm-wide numbers it got; it continues after them.
        await SettingsAsync(api, new() { ["legal.matterNumberScope"] = "client" }, ct);
        Assert.Equal("5", (string)(await CreateMatterAsync(api, second, "Cliente 1", ct))["number"]!);
        Assert.Equal("6", (string)(await CreateMatterAsync(api, first, "Cliente 2", ct))["number"]!);
    }

    [Fact]
    public async Task Typed_and_automatic_numbers_saved_at_once_across_the_firm_never_collide()
    {
        var (factory, api, ct) = await StartAsync("num_race");
        await using var _ = factory;
        await SettingsAsync(api, new() { ["legal.matterNumberScope"] = "tenant", ["legal.matterCodeFormat"] = "{number:6}", ["legal.manualNumbers"] = "allowed" }, ct);
        var first = await CreateClientAsync(api, "Empresa Corrida Um", null, ct);
        var second = await CreateClientAsync(api, "Empresa Corrida Dois", null, ct);

        // Ten automatic saves and ten typed ones (1 to 10, the very numbers the automatic ones would take) at the same time.
        var calls = Enumerable.Range(1, 20).Select(async i =>
        {
            var client = factory.CreateClient().As("ana.admin", "num_race", "tenant-admin", "user");
            return await client.PostAsJsonAsync("/api/matters",
                new { clientId = i % 2 == 0 ? first : second, title = $"Corrida {i}", number = i <= 10 ? null : (i - 10).ToString(System.Globalization.CultureInfo.InvariantCulture) }, ct);
        });
        var responses = await Task.WhenAll(calls);
        var created = new List<string>();
        foreach (var response in responses)
        {
            var body = await response.Content.ReadAsStringAsync(ct);
            if (response.StatusCode == HttpStatusCode.Created)
            {
                created.Add((string)JsonNode.Parse(body)!["number"]!);
            }
            else
            {
                Assert.True(response.StatusCode == HttpStatusCode.UnprocessableEntity && body.Contains("number-taken", StringComparison.Ordinal), $"{response.StatusCode}: {body}");
            }
        }

        Assert.Equal(created.Count, created.Distinct(StringComparer.Ordinal).Count()); // no number twice
        Assert.True(created.Count >= 10); // every automatic save succeeded
    }

    [Fact]
    public async Task Codes_two_Clients_share_never_stop_the_migration_or_numbering_and_are_flagged()
    {
        var (factory, api, ct) = await StartAsync("num_clash");
        await using var _ = factory;
        Guid first, second;
        string secondClient;
        await using (var scope = factory.Services.CreateTenantScope("num_clash"))
        {
            var db = scope.ServiceProvider.GetRequiredService<LegalDbContext>();
            var oracle = db.Database.ProviderName!.Contains("Oracle", StringComparison.Ordinal);
            // As a Tenant migrated before codes existed: client codes "ab" and "AB" (legacy codes differ only in case), Matter 1
            // each, so both codes have the key AB/1. The unique index is dropped to load them, as the migration finds them.
            await db.Database.ExecuteSqlRawAsync(oracle ? "DROP INDEX IX_MATTER_CODE_KEY" : "DROP INDEX ix_matter_code_key", ct);
            var now = DateTimeOffset.UtcNow;
            var today = DateOnly.FromDateTime(now.UtcDateTime);
            Matter NewMatter(string code)
            {
                var person = Person.Create(new PersonData(PersonKind.Company, $"Empresa {code}"), "test", now);
                var client = Client.Create(code, person, new ClientData(ClientStage.Active, today, true, false, null, null), "test", now);
                db.AddRange(person, client);
                var matter = Matter.Create(client, "1", MatterCodeFormat.Standard, new MatterData($"Caso {code}", null, null, today, false, null), "test", now);
                db.Matters.Add(matter);
                return matter;
            }

            first = NewMatter("ab").Id;
            var clash = NewMatter("AB");
            await db.SaveChangesAsync(ct);
            (second, secondClient) = (clash.Id, clash.ClientId.ToString());
            await db.SetCounterAtLeastAsync($"matter:{clash.ClientId}", 1, ct);

            // The migration's step: later rows set apart, then the unique index is created without failing.
            await db.Database.ExecuteSqlRawAsync(MatterCodesBackfill.DisambiguateSql(oracle), ct);
            await db.Database.ExecuteSqlRawAsync(oracle ? "CREATE UNIQUE INDEX IX_MATTER_CODE_KEY ON MATTER (CODE_KEY)" : "CREATE UNIQUE INDEX ix_matter_code_key ON matter (code_key)", ct);

            // The background rewrite keeps the later one apart and flags it.
            var rewrite = scope.ServiceProvider.GetRequiredService<IMatterCodeRewrite>();
            while (await rewrite.RunBatchAsync(ct) > 0)
            {
            }

            // Exactly one of the two (the later id; both were created in the same millisecond) is set apart and flagged.
            var dataIssues = scope.ServiceProvider.GetRequiredService<IDataIssues>();
            var flagged = new List<Guid>();
            foreach (var id in new[] { first, second })
            {
                if ((await dataIssues.ForRecordAsync("matter", id, ct)).Any(i => i.Code == "matter-code-collision"))
                {
                    flagged.Add(id);
                }
            }

            Assert.Single(flagged);
            var status = await rewrite.StatusAsync(ct);
            Assert.Equal(status.Total, status.Rewritten); // set apart, the rewrite still ends
        }

        // A new Matter of "AB": number 2, as the code AB/1 is taken by the other Client (never "numbers exhausted").
        Assert.Equal("AB/2", (string)(await CreateMatterAsync(api, secondClient, "Novo caso AB", ct))["code"]!);
    }

    private static object ClientBody(string name, string? code) => new
    {
        code,
        person = new { kind = "Company", name, taxId = Cnpj(name), addresses = new[] { new { street = "Rua Exemplo", municipalityCode = "3550308", main = true } } },
    };

    /// <summary>A valid synthetic CNPJ derived from the name (a stable hash of its characters, modulo 11 check digits).</summary>
    private static string Cnpj(string name)
    {
        var hash = name.Aggregate(17L, (h, c) => (h * 31 + c) % 100_000_000);
        var digits = hash.ToString("00000000", System.Globalization.CultureInfo.InvariantCulture) + "0001";
        int Digit(string d)
        {
            var sum = 0;
            for (int i = d.Length - 1, w = 2; i >= 0; i--, w = w == 9 ? 2 : w + 1)
            {
                sum += (d[i] - '0') * w;
            }

            var rest = sum % 11;
            return rest < 2 ? 0 : 11 - rest;
        }

        digits += Digit(digits);
        return digits + Digit(digits);
    }

    private static async Task<string> CreateClientAsync(HttpClient api, string name, string? code, CancellationToken ct) =>
        (string)(await JsonAsync(await api.PostAsJsonAsync("/api/clients", ClientBody(name, code), ct), ct, HttpStatusCode.Created))["id"]!;

    private static async Task<JsonObject> CreateMatterAsync(HttpClient api, string clientId, string title, CancellationToken ct, string? number = null) =>
        await JsonAsync(await api.PostAsJsonAsync("/api/matters", new { clientId, title, number }, ct), ct, HttpStatusCode.Created);

    private static async Task SettingsAsync(HttpClient api, Dictionary<string, object?> values, CancellationToken ct)
    {
        var current = await JsonAsync(await api.GetAsync("/api/configuration/settings", ct), ct);
        await JsonAsync(await api.PutAsJsonAsync("/api/configuration/settings", new { basedOn = (int)current["version"]!, values }, ct), ct);
    }

    private static async Task SettingsProblemAsync(HttpClient api, Dictionary<string, object?> values, string code, CancellationToken ct)
    {
        var current = await JsonAsync(await api.GetAsync("/api/configuration/settings", ct), ct);
        var response = await api.PutAsJsonAsync("/api/configuration/settings", new { basedOn = (int)current["version"]!, values }, ct);
        var body = await response.Content.ReadAsStringAsync(ct);
        Assert.True(response.StatusCode == HttpStatusCode.UnprocessableEntity, $"{response.StatusCode}: {body}");
        Assert.Contains($"\"{code}\"", body, StringComparison.Ordinal);
    }

    private static async Task<string> ProblemAsync(HttpResponseMessage response, CancellationToken ct)
    {
        var body = await response.Content.ReadAsStringAsync(ct);
        Assert.True(response.StatusCode == HttpStatusCode.UnprocessableEntity, $"{response.StatusCode}: {body}");
        var problem = JsonNode.Parse(body)!["problems"]!.AsArray()[0]!;
        return $"{problem["path"]}:{problem["code"]}";
    }

    private static async Task<JsonObject> JsonAsync(HttpResponseMessage response, CancellationToken ct, HttpStatusCode expected = HttpStatusCode.OK)
    {
        var body = await response.Content.ReadAsStringAsync(ct);
        Assert.True(response.StatusCode == expected, $"{response.StatusCode}: {body}");
        return JsonNode.Parse(body)!.AsObject();
    }

    private async Task<(ApiFactory Factory, HttpClient Api, CancellationToken Ct)> StartAsync(string tenant)
    {
        var factory = new ApiFactory(database);
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<TenantProvisioner>().ProvisionAsync(tenant, "Synthetic Firm " + tenant, TestContext.Current.CancellationToken);
        }

        return (factory, factory.CreateClient().As("ana.admin", tenant, "tenant-admin", "user"), TestContext.Current.CancellationToken);
    }
}
