using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using LegalDesk.Modules.Billing.Application;
using LegalDesk.Modules.Billing.Domain;
using LegalDesk.Modules.Billing.Infrastructure;
using LegalDesk.Platform.Identity.Contracts;
using LegalDesk.Platform.Tenancy;
using LegalDesk.Platform.Tenancy.Application;
using LegalDesk.TestSupport;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace LegalDesk.Host.Api.Tests;

/// <summary>
/// Invoice Numbering Series (docs/specs/invoices.md §3.3, §3.13): Administração › Séries de faturas under invoice-series.manage, the
/// next number upward only, reserved ranges, history; and gapless allocation under concurrency (examples 7 and 8). Synthetic data.
/// Ana (ana.admin, Administrador), Elisa (elisa.billingadmin, Administrador de faturamento), Fábio (fabio.billing, Faturista).
/// </summary>
public sealed class InvoiceSeriesApiTests(DatabaseFixture database)
{
    [Fact]
    public async Task Billing_admins_keep_the_series_the_next_number_only_goes_up_and_every_change_is_history()
    {
        var ct = TestContext.Current.CancellationToken;
        var s = await StartAsync("series_api", ct);
        await using var _ = s.Factory;

        // Only the Administrador de faturamento (and the Administrator) get invoice-series.manage.
        var profiles = (await s.Admin.GetFromJsonAsync<JsonArray>("/api/access/profiles", ct))!;
        bool Has(string key) => profiles.Single(p => (string?)p!["builtInKey"] == key)!["permissions"]!.AsArray().Any(p => (string?)p == Permissions.InvoiceSeriesManage);
        Assert.True(Has(BuiltInProfiles.BillingAdmin));
        Assert.False(Has(BuiltInProfiles.BillingClerk));
        Assert.Equal(HttpStatusCode.Forbidden, (await s.Clerk.GetAsync("/api/invoice-series", ct)).StatusCode);
        Assert.Empty((await s.BillingAdmin.GetFromJsonAsync<JsonArray>("/api/invoice-series", ct))!);

        var created = await JsonAsync(await s.BillingAdmin.PostAsJsonAsync("/api/invoice-series",
            new { officeId = s.Office, document = "Invoice", kind = "Standard", firstNumber = 18345, prefix = " SP- " }, ct), ct, HttpStatusCode.Created);
        var id = (string)created["id"]!;
        Assert.Equal((18345L, "SP-", true), ((long)created["nextNumber"]!, (string?)created["prefix"], (bool)created["active"]!));
        Assert.Equal("Unidade de teste", (string)created["officeName"]!);

        await AssertProblemAsync(s.BillingAdmin.PostAsJsonAsync("/api/invoice-series", new { officeId = s.Office, document = "Invoice", kind = "Standard", firstNumber = 1 }, ct), "duplicate-series", ct);
        await AssertProblemAsync(s.BillingAdmin.PostAsJsonAsync("/api/invoice-series", new { officeId = Guid.NewGuid(), document = "Invoice", kind = "Standard", firstNumber = 1 }, ct), "office-unknown", ct);
        await AssertProblemAsync(s.BillingAdmin.PostAsJsonAsync("/api/invoice-series", new { officeId = s.Office, document = "Invoice", kind = "FeesOnly", firstNumber = 0 }, ct), "out-of-range", ct);
        await AssertProblemAsync(s.BillingAdmin.PostAsJsonAsync("/api/invoice-series", new { officeId = s.Office, document = "Invoice", firstNumber = 5 }, ct), "required", ct);
        await AssertProblemAsync(s.BillingAdmin.PostAsJsonAsync("/api/invoice-series", new { officeId = s.Office, document = "Invoice", kind = "FeesOnly", firstNumber = 50, lastNumber = 10 }, ct), "last-below-next", ct);

        // A draft series is always standard, whatever kind is sent.
        var draft = await JsonAsync(await s.BillingAdmin.PostAsJsonAsync("/api/invoice-series",
            new { officeId = s.Office, document = "Draft", kind = "ForeignCurrency", firstNumber = 731 }, ct), ct, HttpStatusCode.Created);
        Assert.Equal("Standard", (string)draft["kind"]!);

        // Upward only; a stale version is refused.
        var version = (int)created["version"]!;
        await AssertProblemAsync(s.BillingAdmin.PutAsJsonAsync($"/api/invoice-series/{id}", new { version, nextNumber = 18000, active = true }, ct), "series-would-reuse", ct);
        var moved = await JsonAsync(await s.BillingAdmin.PutAsJsonAsync($"/api/invoice-series/{id}", new { version, nextNumber = 18399, prefix = "SP-", active = true }, ct), ct);
        Assert.Equal(18399L, (long)moved["nextNumber"]!);
        Assert.Equal(HttpStatusCode.Conflict, (await s.BillingAdmin.PutAsJsonAsync($"/api/invoice-series/{id}", new { version, nextNumber = 18400, active = true }, ct)).StatusCode);
        version = (int)moved["version"]!;

        // Reserved ranges: no overlap, from ≤ to; one the counter hasn't reached can be removed.
        var reserved = await JsonAsync(await s.BillingAdmin.PostAsJsonAsync($"/api/invoice-series/{id}/reserved", new { version, from = 18400, to = 18499, reason = "Faturas manuais" }, ct), ct);
        version = (int)reserved["version"]!;
        await AssertProblemAsync(s.BillingAdmin.PostAsJsonAsync($"/api/invoice-series/{id}/reserved", new { version, from = 18450, to = 18600 }, ct), "range-overlaps", ct);
        await AssertProblemAsync(s.BillingAdmin.PostAsJsonAsync($"/api/invoice-series/{id}/reserved", new { version, from = 18700, to = 18600 }, ct), "range-invalid", ct);
        var later = await JsonAsync(await s.BillingAdmin.PostAsJsonAsync($"/api/invoice-series/{id}/reserved", new { version, from = 19000, to = 19009 }, ct), ct);
        var ranges = later["reserved"]!.AsArray();
        Assert.Equal([18400L, 19000L], ranges.Select(r => (long)r!["from"]!));
        Assert.All(ranges, r => Assert.True((bool)r!["removable"]!));
        var removed = await JsonAsync(await s.BillingAdmin.DeleteAsync($"/api/invoice-series/{id}/reserved/{(string)ranges[1]!["id"]!}?version={(int)later["version"]!}", ct), ct);
        Assert.Single(removed["reserved"]!.AsArray());

        // Example 7: from 18.399, three Invoices take 18.399, 18.500, 18.501; then the passed range can't be removed.
        await using (var tenant = s.Factory.Services.CreateTenantScope("series_api"))
        {
            var db = tenant.ServiceProvider.GetRequiredService<BillingDbContext>();
            await using var tx = await db.Database.BeginTransactionAsync(ct);
            var taken = await InvoiceNumbering.TakeAsync(db, Guid.Parse(s.Office), Choice(), 3, "test", DateTimeOffset.UtcNow, ct);
            Assert.Null(taken.Refusal);
            Assert.Equal([18399L, 18500L, 18501L], taken.Numbers);
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
        }

        var after = await JsonAsync(await s.BillingAdmin.GetAsync($"/api/invoice-series/{id}", ct), ct);
        Assert.Equal((18502L, 18501L, 18502L), ((long)after["nextNumber"]!, (long)after["highestIssued"]!, (long)after["minimumNext"]!));
        var passed = after["reserved"]!.AsArray().Single()!;
        Assert.False((bool)passed["removable"]!);
        await AssertProblemAsync(s.BillingAdmin.DeleteAsync($"/api/invoice-series/{id}/reserved/{(string)passed["id"]!}?version={(int)after["version"]!}", ct), "range-passed", ct);

        // History, newest first: created, changed, reserved twice, unreserved (the allocation itself is the document's history, not the series').
        var history = await JsonAsync(await s.BillingAdmin.GetAsync($"/api/invoice-series/{id}/history", ct), ct);
        Assert.Equal(["unreserved", "reserved", "reserved", "changed", "created"], history["rows"]!.AsArray().Select(r => (string)r!["action"]!));
        Assert.False((bool)history["more"]!);

        // Deactivated: no-series.
        await JsonAsync(await s.BillingAdmin.PutAsJsonAsync($"/api/invoice-series/{id}", new { version = (int)after["version"]!, active = false }, ct), ct);
        await using (var tenant = s.Factory.Services.CreateTenantScope("series_api"))
        {
            var db = tenant.ServiceProvider.GetRequiredService<BillingDbContext>();
            await using var tx = await db.Database.BeginTransactionAsync(ct);
            Assert.Equal("no-series", (await InvoiceNumbering.TakeAsync(db, Guid.Parse(s.Office), Choice(), 1, "test", DateTimeOffset.UtcNow, ct)).Refusal?.Code);
        }
    }

    /// <summary>Examples 8 and §4 "How it is tested": concurrent issues of one office never leave a gap or a duplicate; a rollback keeps no number.</summary>
    [Fact]
    public async Task Concurrent_allocations_take_a_contiguous_range_and_a_rollback_keeps_no_number()
    {
        var ct = TestContext.Current.CancellationToken;
        var s = await StartAsync("series_race", ct);
        await using var _ = s.Factory;
        var created = await JsonAsync(await s.BillingAdmin.PostAsJsonAsync("/api/invoice-series",
            new { officeId = s.Office, document = "Invoice", kind = "Standard", firstNumber = 1000 }, ct), ct, HttpStatusCode.Created);
        await JsonAsync(await s.BillingAdmin.PostAsJsonAsync($"/api/invoice-series/{(string)created["id"]!}/reserved", new { version = (int)created["version"]!, from = 1050, to = 1059 }, ct), ct);

        var numbers = new ConcurrentBag<long>();
        async Task WorkerAsync(bool rollbackSome)
        {
            for (var i = 0; i < 25; i++)
            {
                await using var tenant = s.Factory.Services.CreateTenantScope("series_race");
                var db = tenant.ServiceProvider.GetRequiredService<BillingDbContext>();
                await using var tx = await db.Database.BeginTransactionAsync(ct);
                var taken = await InvoiceNumbering.TakeAsync(db, Guid.Parse(s.Office), Choice(), 2, "test", DateTimeOffset.UtcNow, ct);
                await db.SaveChangesAsync(ct);
                if (rollbackSome && i % 5 == 0)
                {
                    await tx.RollbackAsync(ct); // a failed issue: its numbers go back
                    continue;
                }

                await tx.CommitAsync(ct);
                foreach (var n in taken.Numbers)
                {
                    numbers.Add(n);
                }
            }
        }

        await Task.WhenAll(WorkerAsync(false), WorkerAsync(true), WorkerAsync(false), WorkerAsync(true));
        var all = numbers.Order().ToList();
        Assert.Equal(all.Distinct().Count(), all.Count);
        var expected = Enumerable.Range(1000, 200).Select(n => (long)n).Where(n => n is < 1050 or > 1059).Take(all.Count);
        Assert.Equal(expected, all);
    }

    private static SeriesChoiceInput Choice() => new(SeriesDocument.Invoice, "BRL", "BRL", HasFees: true, HasExpenses: false, ActiveKinds: []);

    [Fact]
    [QueryBudget("GET /api/invoice-series")]
    public async Task The_series_list_reads_a_bounded_number_of_queries()
    {
        var ct = TestContext.Current.CancellationToken;
        var s = await StartAsync("series_budget", ct);
        await using var _ = s.Factory;
        // An office's Invoice series never overlap (series-overlaps): the standard one stops below the foreign-currency one.
        foreach (var (document, kind, first, last) in new[] { ("Invoice", "Standard", 1, (int?)899999), ("Invoice", "ForeignCurrency", 900000, null), ("Draft", "Standard", 1, null) })
        {
            var created = await JsonAsync(await s.BillingAdmin.PostAsJsonAsync("/api/invoice-series", new { officeId = s.Office, document, kind, firstNumber = first, lastNumber = last }, ct), ct, HttpStatusCode.Created);
            await JsonAsync(await s.BillingAdmin.PostAsJsonAsync($"/api/invoice-series/{(string)created["id"]!}/reserved", new { version = (int)created["version"]!, from = first + 100, to = first + 110 }, ct), ct);
        }

        var list = JsonNode.Parse(await (await s.BillingAdmin.MeasuredAsync("GET /api/invoice-series", new HttpRequestMessage(HttpMethod.Get, "/api/invoice-series"), ct)).Content.ReadAsStringAsync(ct))!.AsArray();
        Assert.Equal(3, list.Count);
    }

    private async Task<Setup> StartAsync(string tenant, CancellationToken ct)
    {
        var factory = new ApiFactory(database);
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<TenantProvisioner>().ProvisionAsync(tenant, "Synthetic Firm " + tenant, ct);
        }

        var admin = factory.CreateClient().As("ana.admin", tenant, "tenant-admin", "user");
        var profiles = (await admin.GetFromJsonAsync<JsonArray>("/api/access/profiles", ct))!;
        string Profile(string key) => (string)profiles.Single(p => (string?)p!["builtInKey"] == key)!["id"]!;
        await admin.PutAsJsonAsync("/api/access/users/elisa.billingadmin/profiles", new { profileIds = new[] { Profile(BuiltInProfiles.BillingAdmin) } }, ct).OkAsync(ct);
        await admin.PutAsJsonAsync("/api/access/users/fabio.billing/profiles", new { profileIds = new[] { Profile(BuiltInProfiles.BillingClerk) } }, ct).OkAsync(ct);
        var office = await StaffReferences.OfficeAsync(admin);
        return new(factory, admin, factory.CreateClient().As("elisa.billingadmin", tenant, "user"), factory.CreateClient().As("fabio.billing", tenant, "user"), office);
    }

    private sealed record Setup(ApiFactory Factory, HttpClient Admin, HttpClient BillingAdmin, HttpClient Clerk, string Office);

    private static async Task AssertProblemAsync(Task<HttpResponseMessage> call, string code, CancellationToken ct)
    {
        var response = await call;
        var body = await response.Content.ReadAsStringAsync(ct);
        Assert.True(response.StatusCode == HttpStatusCode.UnprocessableEntity, $"{response.StatusCode}: {body}");
        Assert.Contains($"\"{code}\"", body, StringComparison.Ordinal);
    }

    private static async Task<JsonObject> JsonAsync(HttpResponseMessage response, CancellationToken ct, HttpStatusCode expected = HttpStatusCode.OK)
    {
        var body = await response.Content.ReadAsStringAsync(ct);
        Assert.True(response.StatusCode == expected, $"{response.StatusCode}: {body}");
        return JsonNode.Parse(body)!.AsObject();
    }
}
