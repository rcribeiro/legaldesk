using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using LegalDesk.Platform.Identity.Contracts;
using LegalDesk.Platform.Tenancy.Application;
using LegalDesk.TestSupport;
using Microsoft.Extensions.DependencyInjection;

namespace LegalDesk.Host.Api.Tests;

/// <summary>
/// Every billing read needs <c>billing-arrangements.view</c> (or an edit Permission): arrangements list, detail, history and
/// export, Fee Types and their export, a Matter's Billing card and a Client's E-billing card (docs/specs/access-by-permission.md
/// §3.3, examples 1-3; ADR-0036 §11). Each built-in Profile is checked. Synthetic data only.
/// </summary>
public sealed class BillingReadGateTests(DatabaseFixture database)
{
    /// <summary>Which built-in Profiles read billing data (Spec §3.2); the Administrator has every Permission.</summary>
    private static readonly Dictionary<string, bool> Reads = new()
    {
        [BuiltInProfiles.Administrator] = true,
        [BuiltInProfiles.Partner] = true,
        [BuiltInProfiles.BillingClerk] = true,
        [BuiltInProfiles.BillingAdmin] = true,
        [BuiltInProfiles.FinanceAdmin] = true,
        [BuiltInProfiles.Lawyer] = false,
        [BuiltInProfiles.Paralegal] = false,
        [BuiltInProfiles.Trainee] = false,
        [BuiltInProfiles.Secretary] = false,
        [BuiltInProfiles.ReadOnly] = false,
    };

    [Fact]
    public async Task Billing_reads_answer_only_to_Profiles_that_view_or_edit_billing_data()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = new ApiFactory(database);
        const string tenant = "billing_reads";
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<TenantProvisioner>().ProvisionAsync(tenant, $"Synthetic Firm {tenant}", ct);
        }

        var admin = factory.CreateClient().As("ana.admin", tenant, "tenant-admin", "user");
        var client = await admin.PostAsJsonAsync("/api/clients", new
        {
            person = new { kind = "Company", name = "Empresa Fictícia Ltda", taxId = "11222333000181", addresses = new[] { new { street = "Rua Exemplo", municipalityCode = "3550308", main = true } } },
        }, ct).OkAsync(ct, HttpStatusCode.Created);
        var matter = await admin.PostAsJsonAsync("/api/matters", new { officeId = await StaffReferences.OfficeAsync(admin), clientId = (string)client["id"]!, title = "Consultoria Fictícia", openedOn = "2024-01-02" }, ct)
            .OkAsync(ct, HttpStatusCode.Created);
        var arrangement = await admin.OwnArrangementAsync((string)matter["id"]!, ct);
        var feeType = (string)(await admin.GetFromJsonAsync<JsonArray>("/api/fee-types", ct))![0]!["id"]!;
        string[] reads =
        [
            "/api/billing-arrangements",
            $"/api/billing-arrangements/{(string)arrangement["id"]!}",
            $"/api/billing-arrangements/{(string)arrangement["id"]!}/history",
            "/api/fee-types",
            $"/api/fee-types/{feeType}",
            $"/api/matters/{(string)matter["id"]!}/billing-coverage",
        ];

        var profiles = (await admin.GetFromJsonAsync<JsonArray>("/api/access/profiles", ct))!;
        foreach (var (key, allowed) in Reads)
        {
            var login = $"reads.{key}";
            await admin.PutAsJsonAsync($"/api/access/users/{login}/profiles",
                new { profileIds = new[] { (string)profiles.Single(p => (string?)p!["builtInKey"] == key)!["id"]! } }, ct).OkAsync(ct);
            var who = factory.CreateClient().As(login, tenant, "user");
            foreach (var path in reads)
            {
                var status = (await who.GetAsync(path, ct)).StatusCode;
                Assert.True(allowed ? status == HttpStatusCode.OK : status == HttpStatusCode.Forbidden, $"{key} GET {path}: {status}");
            }

            // The E-billing card: no profile yet is 404 to those who may read it, 403 to the rest.
            var ebilling = (await who.GetAsync($"/api/clients/{(string)client["id"]!}/ebilling-profile", ct)).StatusCode;
            Assert.True(allowed ? ebilling != HttpStatusCode.Forbidden : ebilling == HttpStatusCode.Forbidden, $"{key} e-billing: {ebilling}");

            // A fixed-fee arrangement's instalments (#151): the arrangement's read gate (404 here: this arrangement bills by the hour).
            var instalments = (await who.GetAsync($"/api/billing-arrangements/{(string)arrangement["id"]!}/instalments", ct)).StatusCode;
            Assert.True(allowed ? instalments != HttpStatusCode.Forbidden : instalments == HttpStatusCode.Forbidden, $"{key} instalments: {instalments}");

            // The coverage check's status is Billing Issues data: billing-issues.view or billing-arrangements.edit (not the finance read).
            var check = (await who.GetAsync($"/api/billing-issues/coverage-check/{Guid.NewGuid()}", ct)).StatusCode;
            var checks = allowed && key != BuiltInProfiles.FinanceAdmin;
            Assert.True(checks ? check == HttpStatusCode.NotFound : check == HttpStatusCode.Forbidden, $"{key} coverage check: {check}");

            // Exports need the list's read gate.
            foreach (var list in new[] { "billing-arrangements", "fee-types" })
            {
                var export = (await who.PostAsJsonAsync("/api/exports", new { list, query = "" }, ct)).StatusCode;
                Assert.True(allowed ? export == HttpStatusCode.Created : export == HttpStatusCode.Forbidden, $"{key} export {list}: {export}");
            }
        }

        // A Tenant's own Profile that edits arrangements reads them (an edit Permission implies the view).
        var editor = await admin.PostAsJsonAsync("/api/access/profiles", new { name = "Só regras", permissions = new[] { Permissions.BillingArrangementsEdit } }, ct)
            .OkAsync(ct, HttpStatusCode.Created);
        await admin.PutAsJsonAsync("/api/access/users/rita.regras/profiles", new { profileIds = new[] { (string)editor["id"]! } }, ct).OkAsync(ct);
        Assert.Equal(HttpStatusCode.OK, (await factory.CreateClient().As("rita.regras", tenant, "user").GetAsync(reads[0], ct)).StatusCode);
    }
}
