using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using LegalDesk.Modules.Legal.Domain;
using LegalDesk.Modules.Legal.Infrastructure;
using LegalDesk.Platform.DataIssues.Application;
using LegalDesk.Platform.DataIssues.Contracts;
using LegalDesk.Platform.DataIssues.Infrastructure;
using LegalDesk.Platform.Tenancy;
using LegalDesk.Platform.Tenancy.Application;
using LegalDesk.TestSupport;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace LegalDesk.Host.Api.Tests;

/// <summary>Data Issues and migrated duplicates (ADR-0028). Synthetic data only.</summary>
public sealed class DataIssueApiTests(DatabaseFixture database)
{
    private const string Cnpj = "11222333000181";

    [Fact]
    public async Task A_migrated_duplicate_stays_editable_and_a_valid_save_resolves_its_field_issues()
    {
        var (factory, admin, lawyer) = await ApiAsync("di_save");
        var ct = TestContext.Current.CancellationToken;
        var client = await CreateClientAsync(admin, ct);
        var personId = Guid.Parse((string)client["person"]!["id"]!);
        var duplicate = await MigratedDuplicateAsync(factory, "di_save", ct);
        await RaiseAsync(factory, "di_save", ct,
            new DataIssueInput("person", personId, "possible-duplicate", "p-1", Cnpj),
            new DataIssueInput("person", personId, "invalid-email", "p-1", "financeiro@@exemplo"),
            new DataIssueInput("person", duplicate, "possible-duplicate", "p-2", Cnpj));

        var before = await lawyer.GetFromJsonAsync<JsonArray>($"/api/data-issues/record/person/{personId}", ct);
        Assert.Equal(2, before!.Count(i => (string)i!["status"]! == "Open"));
        var flagged = (await lawyer.GetFromJsonAsync<JsonObject>("/api/clients?withIssues=true", ct))!["items"]!.AsArray();
        Assert.Equal(2, (int)Assert.Single(flagged)!["openIssues"]!); // the Client's Person has two open issues

        // Saving the Client without touching the shared CNPJ is allowed, and settles the field issues it confirms.
        var saved = await admin.PutAsJsonAsync($"/api/clients/{client["id"]}", UpdateOf(client), ct);
        Assert.Equal(HttpStatusCode.OK, saved.StatusCode);
        var after = (await lawyer.GetFromJsonAsync<JsonArray>($"/api/data-issues/record/person/{personId}", ct))!
            .ToDictionary(i => (string)i!["code"]!, i => (string)i!["status"]!);
        Assert.Equal("Resolved", after["invalid-email"]);
        Assert.Equal("Open", after["possible-duplicate"]); // the other Person still has the CNPJ
        Assert.Equal(1, (int)(await lawyer.GetFromJsonAsync<JsonObject>("/api/clients?withIssues=true", ct))!["items"]![0]!["openIssues"]!);

        // A new Person with a CNPJ that is already taken is still refused.
        var again = await admin.PostAsJsonAsync("/api/clients", new { person = CompanyPerson() }, ct);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, again.StatusCode);
    }

    [Fact]
    public async Task A_Tenant_Admin_lists_exports_and_accepts_Data_Issues_and_other_Users_cannot()
    {
        var (factory, admin, lawyer) = await ApiAsync("di_admin");
        var ct = TestContext.Current.CancellationToken;
        var client = await CreateClientAsync(admin, ct);
        var personId = Guid.Parse((string)client["person"]!["id"]!);
        await RaiseAsync(factory, "di_admin", ct, new DataIssueInput("person", personId, "invalid-tax-id", "p-1", "11222333000199"));

        Assert.Equal(HttpStatusCode.Forbidden, (await lawyer.GetAsync("/api/data-issues", ct)).StatusCode);

        var page = (await admin.GetFromJsonAsync<JsonObject>("/api/data-issues", ct))!;
        Assert.Equal(1, (int)page["total"]!);
        var item = page["items"]![0]!;
        Assert.Equal($"Empresa Exemplo Ltda ({Cnpj})", (string)item["record"]!["label"]!);
        Assert.Equal($"/clients/{client["id"]}", (string)item["record"]!["link"]!);
        Assert.Equal("11222333000199", (string)item["issue"]!["legacyValue"]!);
        var id = (string)item["issue"]!["id"]!;

        Assert.Equal(HttpStatusCode.Forbidden, (await lawyer.PostAsJsonAsync($"/api/data-issues/{id}/accept", new { reason = "x" }, ct)).StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await admin.PostAsJsonAsync($"/api/data-issues/{id}/accept", new { reason = " " }, ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await admin.PostAsJsonAsync($"/api/data-issues/{id}/accept", new { reason = "CNPJ antigo, empresa baixada" }, ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PostAsJsonAsync($"/api/data-issues/{id}/accept", new { reason = "again" }, ct)).StatusCode);
        Assert.Equal(0, (int)(await admin.GetFromJsonAsync<JsonObject>("/api/data-issues", ct))!["total"]!);
        Assert.Equal(1, (int)(await admin.GetFromJsonAsync<JsonObject>("/api/data-issues?status=All", ct))!["total"]!);
        Assert.Empty((await admin.GetFromJsonAsync<JsonObject>("/api/clients?withIssues=true", ct))!["items"]!.AsArray());

        var bytes = await admin.ExportBytesAsync("data-issues", "", ct);
        Assert.Equal([0xEF, 0xBB, 0xBF], bytes[..3]); // BOM: Excel in pt-BR opens it directly
        var csv = System.Text.Encoding.UTF8.GetString(bytes[3..]);
        Assert.StartsWith(ExportClient.Headers("entity", "code", "status", "record") + ";", csv);
        Assert.Contains("\"person\";\"invalid-tax-id\";" + ExportClient.V(LegalDesk.Platform.DataIssues.Contracts.DataIssueStatus.Accepted) + ";", csv);
        Assert.Contains("CNPJ antigo, empresa baixada", csv);
    }

    [Fact]
    public async Task The_export_holds_every_issue_and_neutralises_values_that_look_like_formulas()
    {
        var (factory, admin, _) = await ApiAsync("di_export");
        var ct = TestContext.Current.CancellationToken;
        var client = await CreateClientAsync(admin, ct);
        var personId = Guid.Parse((string)client["person"]!["id"]!);
        string[] hostile = ["=1+1", "+SUM(A1)", "-2+3", "@cmd", "\tTAB", "\rCR"];
        await RaiseAsync(factory, "di_export", ct, [.. hostile.Select((v, i) => new DataIssueInput("person", personId, $"code-{i}", $"p-{i}", v))]);

        var csv = System.Text.Encoding.UTF8.GetString((await admin.ExportBytesAsync("data-issues", "", ct))[3..]);
        foreach (var value in hostile)
        {
            Assert.Contains($"\"'{value}\"", csv, StringComparison.Ordinal);
        }

        Assert.Equal(hostile.Length, csv.Split('\n').Count(l => l.Contains("\"person\";", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task The_export_reads_more_than_a_page_once_each_in_order()
    {
        var (factory, admin, _) = await ApiAsync("di_export_pages");
        var ct = TestContext.Current.CancellationToken;
        var client = await CreateClientAsync(admin, ct);
        var personId = Guid.Parse((string)client["person"]!["id"]!);
        const int Count = 2_300; // more than one page (ListPages.Size)
        await RaiseAsync(factory, "di_export_pages", ct, [.. Enumerable.Range(0, Count).Select(i => new DataIssueInput("person", personId, $"code-{i:D5}", $"p-{i}", $"v-{i}"))]);

        var csv = System.Text.Encoding.UTF8.GetString((await admin.ExportBytesAsync("data-issues", "", ct))[3..]);
        var codes = csv.Split("\r\n", StringSplitOptions.RemoveEmptyEntries).Skip(1).Select(l => l.Split(';')[1].Trim('"')).ToList();
        Assert.Equal(Count, codes.Count);
        Assert.Equal(codes.Order(StringComparer.Ordinal).ToList(), codes); // the default order: entity, code, raised at
        Assert.Equal(Count, codes.Distinct(StringComparer.Ordinal).Count());
    }

    [Fact]
    [QueryBudget("GET /api/data-issues (a later page)")]
    public async Task The_list_pages_by_keyset_in_every_order_without_gaps_or_repeats_across_ties()
    {
        var (factory, admin, _) = await ApiAsync("di_keyset");
        var ct = TestContext.Current.CancellationToken;
        // Eleven issues raised at the same instant: three codes that tie ignoring case, records apart only by id, legacy values
        // sometimes missing, two entities; only the id tells most rows apart (ADR-0048: ties broken by id, never OFFSET).
        var person = Guid.Parse((string)(await CreateClientAsync(admin, ct))["person"]!["id"]!);
        await RaiseAsync(factory, "di_keyset", ct, [.. Enumerable.Range(0, 11).Select(i => new DataIssueInput(
            i % 4 == 0 ? "matter" : "person", i == 0 ? person : Guid.NewGuid(), (i % 3) switch { 0 => "email", 1 => "Email", _ => "tax-id" },
            $"p-{i % 2}", i % 3 == 0 ? null : $"v-{i % 2}"))]);

        foreach (var sort in new[] { "", "code", "-entity,code", "status,-raisedAt", "legacyValue", "-legacyValue,legacyId" })
        {
            Assert.Equal(11, await KeysetWalk.AssertAsync(admin, $"/api/data-issues?sort={sort}", ct, pageSize: 3, id: i => (string)i["issue"]!["id"]!));
        }

        var first = (await admin.GetFromJsonAsync<JsonObject>("/api/data-issues?pageSize=3", ct))!;
        var cursor = Uri.EscapeDataString((string)first["next"]!);
        var second = await admin.MeasuredGetAsync("GET /api/data-issues (a later page)", $"/api/data-issues?pageSize=3&after={cursor}", ct).OkAsync(ct);
        Assert.Null(second["total"]); // a later page: the client keeps the first page's total and counts
        Assert.Null(second["counts"]);
        // The next page starts an index range on the leading key, one parameter and >=, never "k > @a OR k = @b" (ADR-0048).
        await using (var scope = factory.Services.CreateTenantScope("di_keyset"))
        {
            var db = scope.ServiceProvider.GetRequiredService<DataIssuesDbContext>();
            var sql = DataIssueService.Fields.Default.PageQuery(db.Issues.AsNoTracking(), db.Database, i => i.Id, (string)first["next"]!, 25).ToQueryString();
            Assert.Matches(new Regex(@"upper\([^)]*entity""?\)(\s*COLLATE\s*""C"")?\)?\s*>=\s*[@:]", RegexOptions.IgnoreCase), sql);
        }

        await KeysetWalk.AssertRefusedAsync(admin, $"/api/data-issues?sort=code&after={cursor}", ct);
        await KeysetWalk.AssertRefusedAsync(admin, "/api/data-issues?after=not-a-cursor", ct);
    }

    private static object CompanyPerson(string name = "Empresa Exemplo Ltda") => new
    {
        kind = "Company",
        name,
        taxId = Cnpj,
        addresses = new[] { new { street = "Rua Exemplo", number = "100", municipalityCode = "3550308", main = true } },
    };

    private static async Task<JsonObject> CreateClientAsync(HttpClient api, CancellationToken ct)
    {
        var created = await api.PostAsJsonAsync("/api/clients", new { person = CompanyPerson() }, ct);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        return (await created.Content.ReadFromJsonAsync<JsonObject>(ct))!;
    }

    private static object UpdateOf(JsonObject client) => new
    {
        version = (int)client["version"]!,
        personVersion = (int)client["person"]!["version"]!,
        person = CompanyPerson(),
        stage = (string)client["stage"]!,
        openedOn = (string)client["openedOn"]!,
        acceptsNewMatters = (bool)client["acceptsNewMatters"]!,
        confidential = (bool)client["confidential"]!,
        notes = (string?)client["notes"],
    };

    /// <summary>A second Person with the same CNPJ, as the Pre-load writes it (the API would refuse it).</summary>
    private static async Task<Guid> MigratedDuplicateAsync(ApiFactory factory, string tenant, CancellationToken ct)
    {
        await using var scope = factory.Services.CreateTenantScope(tenant);
        var db = scope.ServiceProvider.GetRequiredService<LegalDbContext>();
        var person = Person.Create(new PersonData(PersonKind.Company, "EMPRESA EXEMPLO LTDA (cobrança)", TaxId: Cnpj), "migration", DateTimeOffset.UtcNow);
        db.Persons.Add(person);
        await db.SaveChangesAsync(ct);
        return person.Id;
    }

    private static async Task RaiseAsync(ApiFactory factory, string tenant, CancellationToken ct, params DataIssueInput[] issues)
    {
        await using var scope = factory.Services.CreateTenantScope(tenant);
        foreach (var group in issues.GroupBy(i => i.Entity))
        {
            await scope.ServiceProvider.GetRequiredService<IDataIssues>()
                .SyncMigrationIssuesAsync(group.Key, group.Select(i => i.RecordId).Distinct().ToList(), group.ToList(), ct);
        }
    }

    private async Task<(ApiFactory Factory, HttpClient Admin, HttpClient Lawyer)> ApiAsync(string tenant)
    {
        var factory = new ApiFactory(database);
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<TenantProvisioner>().ProvisionAsync(tenant, "Synthetic Firm " + tenant, TestContext.Current.CancellationToken);
        }
        return (factory, factory.CreateClient().As("ana.admin", tenant, "tenant-admin", "user"), factory.CreateClient().As("bruno.lawyer", tenant, "user"));
    }
}
