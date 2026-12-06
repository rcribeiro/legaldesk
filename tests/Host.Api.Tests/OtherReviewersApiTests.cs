using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using LegalDesk.Modules.Legal.Contracts;
using LegalDesk.Platform.Tenancy;
using LegalDesk.Platform.Tenancy.Application;
using LegalDesk.TestSupport;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace LegalDesk.Host.Api.Tests;

/// <summary>
/// A Matter's Other Reviewers (docs/specs/time-review-by-matter.md §3.1, Example 21 without the route; ADR-0053 §3): kept
/// on the Matter, at most 20, never the Responsible Partner or the Matter Reviewer, the Matters list's <c>reviewerAny</c>
/// filter and export column, and <see cref="IMatterDirectory.ReviewersAsync"/>. Synthetic data only.
/// </summary>
public sealed class OtherReviewersApiTests(DatabaseFixture database)
{
    [Fact]
    public async Task A_Matter_keeps_its_Other_Reviewers_and_the_list_finds_a_Professional_in_any_reviewer_role()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = new ApiFactory(database);
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<TenantProvisioner>().ProvisionAsync("other_reviewers", "Synthetic Firm other_reviewers", ct);
        }

        var api = factory.CreateClient().As("ana.admin", "other_reviewers", "tenant-admin", "user");
        var category = (string)(await JsonAsync(await api.PostAsJsonAsync("/api/professional-categories", new { code = "ADV", name = "Advogado" }, ct), ct, HttpStatusCode.Created))["id"]!;
        var carla = await ProfessionalAsync(api, category, "CF", "Carla Fictícia", "11144477735", partner: true, ct);
        var diego = await ProfessionalAsync(api, category, "DF", "Diego Fictício", "39053344705", partner: true, ct);
        var elisa = await ProfessionalAsync(api, category, "EF", "Elisa Fictícia", "24681357928", partner: false, ct);
        var bruno = await ProfessionalAsync(api, category, "BF", "Bruno Fictício", "13579246828", partner: false, ct);
        var client = await JsonAsync(await api.PostAsJsonAsync("/api/clients", new
        {
            person = new { kind = "Company", name = "Empresa Fictícia Ltda", taxId = "11222333000181" },
            responsiblePartnerId = carla,
        }, ct), ct, HttpStatusCode.Created);

        // M1: Responsible Partner CF. M2: Responsible Partner DF, Other Reviewer CF (created with it).
        var m1 = await JsonAsync(await api.PostAsJsonAsync("/api/matters", new { clientId = (string)client["id"]!, title = "Consultoria Fictícia", responsiblePartnerId = carla }, ct), ct, HttpStatusCode.Created);
        Assert.Empty(m1["otherReviewers"]!.AsArray());
        var m2 = await JsonAsync(await api.PostAsJsonAsync("/api/matters", new
        {
            clientId = (string)client["id"]!,
            title = "Contencioso Fictício",
            responsiblePartnerId = diego,
            otherReviewerIds = new[] { carla },
        }, ct), ct, HttpStatusCode.Created);
        Assert.Equal(["CF"], m2["otherReviewers"]!.AsArray().Select(r => (string)r!["initials"]!));

        // Adding EF to M1's Other Reviewers: saved and listed. CF (its Responsible Partner): already-reviewer.
        JsonObject Edit(JsonObject m, object? reviewers)
        {
            var body = new JsonObject
            {
                ["version"] = (int)m["version"]!,
                ["title"] = (string)m["title"]!,
                ["openedOn"] = (string)m["openedOn"]!,
                ["confidential"] = false,
            };
            if (reviewers is not null)
            {
                body["otherReviewerIds"] = System.Text.Json.JsonSerializer.SerializeToNode(reviewers);
            }

            return body;
        }

        Assert.Equal("otherReviewerIds:already-reviewer", await ProblemAsync(await api.PutAsJsonAsync($"/api/matters/{m1["id"]}", Edit(m1, new[] { carla }), ct), ct));
        Assert.Equal("otherReviewerIds:too-many-reviewers",
            await ProblemAsync(await api.PutAsJsonAsync($"/api/matters/{m1["id"]}", Edit(m1, Enumerable.Range(0, 21).Select(_ => Guid.NewGuid()).ToArray()), ct), ct));
        Assert.Equal("otherReviewerIds:not-found", await ProblemAsync(await api.PutAsJsonAsync($"/api/matters/{m1["id"]}", Edit(m1, new[] { Guid.NewGuid() }), ct), ct));
        m1 = await JsonAsync(await api.PutAsJsonAsync($"/api/matters/{m1["id"]}", Edit(m1, new[] { elisa, bruno }), ct), ct);
        Assert.Equal(["EF", "BF"], m1["otherReviewers"]!.AsArray().Select(r => (string)r!["initials"]!)); // in the order sent, not by name

        // Reordering is a save with the same people in another order (prebill-review.md §3.2: the flow follows it); the list shows it.
        m1 = await JsonAsync(await api.PutAsJsonAsync($"/api/matters/{m1["id"]}", Edit(m1, new[] { bruno, elisa }), ct), ct);
        Assert.Equal(["BF", "EF"], (await JsonAsync(await api.GetAsync($"/api/matters/{m1["id"]}", ct), ct))["otherReviewers"]!.AsArray().Select(r => (string)r!["initials"]!));
        m1 = await JsonAsync(await api.PutAsJsonAsync($"/api/matters/{m1["id"]}", Edit(m1, new[] { elisa, bruno }), ct), ct);
        Assert.Contains("Elisa Fictícia; Bruno Fictício", await api.ExportStringAsync("matters", $"f=reviewerAny:in:{bruno}", ct), StringComparison.Ordinal);
        await using (var ordered = factory.Services.CreateTenantScope("other_reviewers"))
        {
            var m1Route = (await ordered.ServiceProvider.GetRequiredService<IMatterDirectory>().ReviewersAsync([Guid.Parse((string)m1["id"]!)], ct)).Single().Value;
            Assert.Equal([Guid.Parse(elisa), Guid.Parse(bruno)], m1Route.OtherReviewerIds);
        }

        // Left out of a PUT: kept. An empty list clears them; a GET shows what is saved.
        m1 = await JsonAsync(await api.PutAsJsonAsync($"/api/matters/{m1["id"]}", Edit(m1, null), ct), ct);
        Assert.Equal(2, m1["otherReviewers"]!.AsArray().Count);
        m1 = await JsonAsync(await api.PutAsJsonAsync($"/api/matters/{m1["id"]}", Edit(m1, new[] { elisa }), ct), ct);
        Assert.Equal(["EF"], (await JsonAsync(await api.GetAsync($"/api/matters/{m1["id"]}", ct), ct))["otherReviewers"]!.AsArray().Select(r => (string)r!["initials"]!));

        // A kept Other Reviewer who becomes the Responsible Partner leaves the list (they review the Matter already).
        var promoted = Edit(m1, null);
        promoted["responsiblePartnerId"] = carla;
        promoted["reviewerProfessionalId"] = null;
        Assert.Equal(["EF"], (await JsonAsync(await api.PutAsJsonAsync($"/api/matters/{m1["id"]}", promoted, ct), ct))["otherReviewers"]!.AsArray().Select(r => (string)r!["initials"]!));

        // The list's reviewerAny: EF reviews M1 (Other Reviewer); CF M1 (Responsible Partner) and M2 (Other Reviewer).
        async Task<List<string>> TitlesAsync(string query) =>
            (await JsonAsync(await api.GetAsync($"/api/matters?sort=title&{query}", ct), ct))["items"]!.AsArray().Select(m => (string)m!["title"]!).ToList();
        Assert.Equal(["Consultoria Fictícia"], await TitlesAsync($"f=reviewerAny:in:{elisa}"));
        Assert.Equal(["Consultoria Fictícia", "Contencioso Fictício"], await TitlesAsync($"f=reviewerAny:in:{carla}"));
        Assert.Equal(["Contencioso Fictício"], await TitlesAsync($"f=reviewerAny:in:{diego}"));
        Assert.Equal(["Contencioso Fictício"], await TitlesAsync($"f=reviewerAny:notIn:{elisa}"));
        Assert.Empty(await TitlesAsync($"f=reviewerAny:in:{bruno}"));
        Assert.Equal(HttpStatusCode.BadRequest, (await api.GetAsync("/api/matters?f=reviewerAny:eq:x", ct)).StatusCode);

        // The export names them, separated by "; ".
        var csv = await api.ExportStringAsync("matters", $"f=reviewerAny:in:{carla}&sort=title", ct);
        Assert.Contains(ExportClient.H("other_reviewers"), csv, StringComparison.Ordinal);
        Assert.Contains("Carla Fictícia", csv, StringComparison.Ordinal);

        // Other modules read the route from the Matter itself.
        await using var tenant = factory.Services.CreateTenantScope("other_reviewers");
        var reviewers = await tenant.ServiceProvider.GetRequiredService<IMatterDirectory>()
            .ReviewersAsync([Guid.Parse((string)m1["id"]!), Guid.Parse((string)m2["id"]!), Guid.NewGuid()], ct);
        Assert.Equal(2, reviewers.Count);
        var route = reviewers[Guid.Parse((string)m2["id"]!)];
        Assert.Equal((MatterReviewRole?)MatterReviewRole.Other, route.RoleOf(Guid.Parse(carla)));
        Assert.Equal((MatterReviewRole?)MatterReviewRole.Responsible, route.RoleOf(Guid.Parse(diego)));
        Assert.Null(route.RoleOf(Guid.Parse(elisa)));
        Assert.Equal([MatterReviewRole.Responsible, MatterReviewRole.Other], route.Route().Select(r => r.Role));

        // The Pre-load keeps the legacy order (ORDEM_REVISAO, then the legacy id), and rows added here follow the migrated ones;
        // a rerun with another legacy order reorders them.
        var legal = tenant.ServiceProvider.GetRequiredService<LegalDesk.Modules.Legal.Infrastructure.LegalDbContext>();
        var m2Id = Guid.Parse((string)m2["id"]!);
        async Task<IReadOnlyList<Guid>> MigratedAsync(params (string Id, string Legacy)[] rows)
        {
            var tracked = await legal.Matters.Include(m => m.OtherReviewers).SingleAsync(m => m.Id == m2Id, ct);
            // The Matter's own clock value: a re-run within the same instant must still bump the version (the Pre-load marks it).
            if (tracked.ApplyLegacyReviewers(rows.Select(r => (Guid.Parse(r.Id), r.Legacy)).ToList(), "ldesk.cad_caso_revisores", "migration", tracked.UpdatedAt))
            {
                legal.Entry(tracked).State = EntityState.Modified;
            }

            await legal.SaveChangesAsync(ct);
            legal.ChangeTracker.Clear();
            return (await tenant.ServiceProvider.GetRequiredService<IMatterDirectory>().ReviewersAsync([m2Id], ct))[m2Id].OtherReviewerIds;
        }

        Assert.Equal([Guid.Parse(bruno), Guid.Parse(elisa), Guid.Parse(carla)], await MigratedAsync((bruno, "rev-b"), (elisa, "rev-e")));
        Assert.Equal([Guid.Parse(elisa), Guid.Parse(bruno), Guid.Parse(carla)], await MigratedAsync((elisa, "rev-e"), (bruno, "rev-b")));
        Assert.Equal([Guid.Parse(bruno), Guid.Parse(carla)], await MigratedAsync((bruno, "rev-b")));

        // A rerun that changes the order touches the Matter, so its version goes up (a stale save gets 409); one that changes nothing doesn't.
        async Task<int> VersionAsync() => await legal.Matters.AsNoTracking().Where(m => m.Id == m2Id).Select(m => m.Version).SingleAsync(ct);
        var before = await VersionAsync();
        await MigratedAsync((bruno, "rev-b"));
        Assert.Equal(before, await VersionAsync());
        await MigratedAsync((elisa, "rev-e"), (bruno, "rev-b"));
        Assert.Equal(before + 1, await VersionAsync());
        // A pure reorder (same people, other legacy order) bumps it too, and a rerun of the same order doesn't.
        Assert.Equal([Guid.Parse(bruno), Guid.Parse(elisa), Guid.Parse(carla)], await MigratedAsync((bruno, "rev-b"), (elisa, "rev-e")));
        Assert.Equal(before + 2, await VersionAsync());
        await MigratedAsync((bruno, "rev-b"), (elisa, "rev-e"));
        Assert.Equal(before + 2, await VersionAsync());
    }

    [Fact]
    public void A_Pre_bill_flow_puts_the_Matter_Reviewer_first_then_the_Responsible_Partner_then_the_Other_Reviewers_in_order()
    {
        // Owner decision 2026-12-05, Q1 (SISJURI NVL(revisor, socio_responsavel)); each Professional once.
        Guid rp = Guid.NewGuid(), reviewer = Guid.NewGuid(), first = Guid.NewGuid(), second = Guid.NewGuid();
        var route = new MatterReviewers(Guid.NewGuid(), "0001", Guid.NewGuid(), rp, reviewer, [second, first, rp, second]);
        Assert.Equal([reviewer, rp, second, first], route.PrebillFlowOrder());
        Assert.Equal([rp, second, first], (route with { ReviewerProfessionalId = null }).PrebillFlowOrder());
        Assert.Equal([rp, second, first], (route with { ReviewerProfessionalId = rp }).PrebillFlowOrder());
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

    private static async Task<string> ProblemAsync(HttpResponseMessage response, CancellationToken ct)
    {
        var body = await response.Content.ReadAsStringAsync(ct);
        Assert.True(response.StatusCode == HttpStatusCode.UnprocessableEntity, $"{response.StatusCode}: {body}");
        var problem = JsonNode.Parse(body)!["problems"]![0]!;
        return $"{problem["path"]}:{problem["code"]}";
    }

    private static async Task<JsonObject> JsonAsync(HttpResponseMessage response, CancellationToken ct, HttpStatusCode expected = HttpStatusCode.OK)
    {
        var body = await response.Content.ReadAsStringAsync(ct);
        Assert.True(response.StatusCode == expected, $"{response.StatusCode}: {body}");
        return JsonNode.Parse(body)!.AsObject();
    }
}
