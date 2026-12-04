using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using LegalDesk.Modules.Legal.Contracts;
using LegalDesk.Platform.DataIssues.Contracts;
using LegalDesk.Platform.Tenancy;
using LegalDesk.Platform.Tenancy.Application;
using LegalDesk.TestSupport;
using Microsoft.Extensions.DependencyInjection;

namespace LegalDesk.Host.Api.Tests;

/// <summary>
/// The Matter Data Issues Billing's Pre-load raises (docs/specs/billing-arrangements.md §8): a save of the Matter never settles them;
/// a valid save of the arrangement that bills the Matter's fees does, as the Migration Report's guide says. Synthetic data only.
/// </summary>
public sealed class BillingPreloadIssuesTests(DatabaseFixture database)
{
    [Fact]
    public async Task Only_saving_the_Matters_arrangement_settles_the_billing_Pre_load_issues()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = new ApiFactory(database);
        const string tenant = "ba_issues";
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<TenantProvisioner>().ProvisionAsync(tenant, "Synthetic Firm " + tenant, ct);
        }

        var admin = factory.CreateClient().As("ana.admin", tenant, "tenant-admin", "user");
        var client = await admin.PostAsJsonAsync("/api/clients", new
        {
            person = new { kind = "Company", name = "Empresa Fictícia Ltda", taxId = "11.222.333/0001-81", addresses = new[] { new { street = "Rua Exemplo", municipalityCode = "3550308", main = true } } },
        }, ct).OkAsync(ct, HttpStatusCode.Created);
        var matter = await admin.PostAsJsonAsync("/api/matters", new { officeId = await StaffReferences.OfficeAsync(admin), clientId = (string)client["id"]!, title = "Consultoria Fictícia", openedOn = "2026-01-05" }, ct)
            .OkAsync(ct, HttpStatusCode.Created);
        var matterId = Guid.Parse((string)matter["id"]!);
        await using (var scope = factory.Services.CreateTenantScope(tenant))
        {
            var issues = scope.ServiceProvider.GetRequiredService<IDataIssues>();
            foreach (var code in MatterPayorIssues.RaisedByBillingPreload)
            {
                await issues.RaiseMigrationIssueAsync(new(MatterPayorIssues.Entity, matterId, code, "m-1", "r-1"), ct);
            }
        }

        async Task<string[]> OpenAsync()
        {
            await using var scope = factory.Services.CreateTenantScope(tenant);
            return (await scope.ServiceProvider.GetRequiredService<IDataIssues>().ForRecordAsync(MatterPayorIssues.Entity, matterId, ct))
                .Where(i => i.Status == DataIssueStatus.Open).Select(i => i.Code).Order(StringComparer.Ordinal).ToArray();
        }

        // Saving the Matter leaves them open: they are about how it is billed.
        var loaded = (await admin.GetFromJsonAsync<JsonObject>($"/api/matters/{matterId}", ct))!;
        await admin.PutAsJsonAsync($"/api/matters/{matterId}", new JsonObject
        {
            ["version"] = (int)loaded["version"]!,
            ["title"] = "Consultoria Fictícia (editada)",
            ["openedOn"] = (string)loaded["openedOn"]!,
            ["confidential"] = false,
        }, ct).OkAsync(ct);
        Assert.Equal(MatterPayorIssues.RaisedByBillingPreload.Order(StringComparer.Ordinal), await OpenAsync());

        // Saving the arrangement that bills its fees, with valid Payors, settles them.
        var own = await admin.OwnArrangementAsync(matterId.ToString(), ct);
        var person = (string)own["payors"]![0]!["personId"]!;
        await admin.PutPayorsAsync(own, [new { personId = person, share = 100m }], ct).OkAsync(ct);
        Assert.Empty(await OpenAsync());
    }
}
