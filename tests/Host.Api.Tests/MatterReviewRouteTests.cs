using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using LegalDesk.Modules.Legal.Contracts;
using LegalDesk.Modules.TimeExpense.Infrastructure;
using LegalDesk.Platform.Jobs.Contracts;
using LegalDesk.Platform.Tenancy;
using LegalDesk.Platform.Tenancy.Application;
using LegalDesk.TestSupport;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace LegalDesk.Host.Api.Tests;

/// <summary>
/// The Matter review route read model (docs/specs/time-review-by-matter.md §3.1, Example 21; ADR-0053 §3): rewritten in the
/// request that saves a Matter, and repaired by the nightly reconciliation. Synthetic data only.
/// </summary>
public sealed class MatterReviewRouteTests(DatabaseFixture database)
{
    [Fact]
    public async Task A_Matter_save_rewrites_its_route_and_the_reconciliation_repairs_a_stale_one()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = new ApiFactory(database);
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<TenantProvisioner>().ProvisionAsync("review_route", "Synthetic Firm review_route", ct);
        }

        var api = factory.CreateClient().As("ana.admin", "review_route", "tenant-admin", "user");
        var category = (string)(await JsonAsync(await api.PostAsJsonAsync("/api/professional-categories", new { code = "ADV", name = "Advogado" }, ct), ct, HttpStatusCode.Created))["id"]!;
        var carla = Guid.Parse(await ProfessionalAsync(api, category, "CF", "Carla Fictícia", "11144477735", partner: true, ct));
        var diego = Guid.Parse(await ProfessionalAsync(api, category, "DF", "Diego Fictício", "39053344705", partner: true, ct));
        var elisa = Guid.Parse(await ProfessionalAsync(api, category, "EF", "Elisa Fictícia", "24681357928", partner: false, ct));
        var client = await JsonAsync(await api.PostAsJsonAsync("/api/clients", new
        {
            person = new { kind = "Company", name = "Empresa Fictícia Ltda", taxId = "11222333000181" },
            responsiblePartnerId = carla,
        }, ct), ct, HttpStatusCode.Created);
        var m1 = await JsonAsync(await api.PostAsJsonAsync("/api/matters", new { clientId = (string)client["id"]!, title = "Consultoria Fictícia", responsiblePartnerId = carla }, ct), ct, HttpStatusCode.Created);
        var m2 = await JsonAsync(await api.PostAsJsonAsync("/api/matters", new
        {
            clientId = (string)client["id"]!,
            title = "Contencioso Fictício",
            responsiblePartnerId = diego,
            otherReviewerIds = new[] { carla },
        }, ct), ct, HttpStatusCode.Created);
        var m1Id = Guid.Parse((string)m1["id"]!);
        var m2Id = Guid.Parse((string)m2["id"]!);

        async Task<List<(Guid Matter, MatterReviewRole Role)>> RouteOfAsync(Guid professional)
        {
            await using var tenant = factory.Services.CreateTenantScope("review_route");
            return (await tenant.ServiceProvider.GetRequiredService<TimeExpenseDbContext>().MatterReviewRoutes.AsNoTracking()
                .Where(r => r.ProfessionalId == professional).OrderBy(r => r.MatterCode).Select(r => new { r.MatterId, r.Role }).ToListAsync(ct))
                .Select(r => (r.MatterId, r.Role)).ToList();
        }

        Assert.Equal([(m1Id, MatterReviewRole.Responsible), (m2Id, MatterReviewRole.Other)], await RouteOfAsync(carla));
        Assert.Equal([(m2Id, MatterReviewRole.Responsible)], await RouteOfAsync(diego));

        // Example 21: EF added to M1's Other Reviewers is on M1's route within the request; removing her takes it away.
        var edit = new JsonObject
        {
            ["version"] = (int)m1["version"]!,
            ["title"] = "Consultoria Fictícia",
            ["openedOn"] = (string)m1["openedOn"]!,
            ["confidential"] = false,
            ["otherReviewerIds"] = new JsonArray(elisa.ToString()),
        };
        m1 = await JsonAsync(await api.PutAsJsonAsync($"/api/matters/{m1Id}", edit, ct), ct);
        Assert.Equal([(m1Id, MatterReviewRole.Other)], await RouteOfAsync(elisa));
        edit["version"] = (int)m1["version"]!;
        edit["reviewerProfessionalId"] = null;
        edit["otherReviewerIds"] = new JsonArray();
        await JsonAsync(await api.PutAsJsonAsync($"/api/matters/{m1Id}", edit, ct), ct);
        Assert.Empty(await RouteOfAsync(elisa));

        // A stale read model (a lost update): the nightly job rewrites the Matters that differ, and only those.
        await using (var tenant = factory.Services.CreateTenantScope("review_route"))
        {
            var db = tenant.ServiceProvider.GetRequiredService<TimeExpenseDbContext>();
            await db.MatterReviewRoutes.Where(r => r.MatterId == m2Id).ExecuteDeleteAsync(ct);
            var job = tenant.ServiceProvider.GetServices<IPeriodicJob>().Single(j => j.Name == "time-expense.matter-review-route");
            await job.RunAsync(ct);
        }

        Assert.Equal([(m1Id, MatterReviewRole.Responsible), (m2Id, MatterReviewRole.Other)], await RouteOfAsync(carla));
        Assert.Equal([(m2Id, MatterReviewRole.Responsible)], await RouteOfAsync(diego));
    }

    private static async Task<string> ProfessionalAsync(HttpClient api, string category, string initials, string name, string cpf, bool partner, CancellationToken ct)
    {
        var person = (string)(await JsonAsync(await api.PostAsJsonAsync("/api/persons", new { kind = "Individual", name, taxId = cpf }, ct), ct, HttpStatusCode.Created))["id"]!;
        return (string)(await JsonAsync(await api.PostAsJsonAsync("/api/professionals", new
        {
            personId = person,
            initials,
            startedOn = "2020-01-02",
            period = new { officeId = await StaffReferences.OfficeAsync(api), practiceGroupId = await StaffReferences.PracticeGroupAsync(api), categoryId = category, partner, dailyHours = 8m },
        }, ct), ct, HttpStatusCode.Created))["id"]!;
    }

    private static async Task<JsonObject> JsonAsync(HttpResponseMessage response, CancellationToken ct, HttpStatusCode expected = HttpStatusCode.OK)
    {
        var body = await response.Content.ReadAsStringAsync(ct);
        Assert.True(response.StatusCode == expected, $"{response.StatusCode}: {body}");
        return JsonNode.Parse(body)!.AsObject();
    }
}
