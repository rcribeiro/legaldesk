using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using LegalDesk.Platform.Tenancy.Application;
using LegalDesk.TestSupport;
using Microsoft.Extensions.DependencyInjection;

namespace LegalDesk.Host.Api.Tests;

/// <summary>Narrative Shortcuts (docs/specs/timesheet-productivity.md §3.8, Acceptance Example 9). Synthetic data only.</summary>
public sealed class NarrativeShortcutApiTests(DatabaseFixture database)
{
    [Fact]
    public async Task Tenant_Admins_keep_the_shortcuts_and_every_User_reads_the_active_ones()
    {
        var ct = TestContext.Current.CancellationToken;
        const string tenant = "te_shortcuts";
        await using var factory = new ApiFactory(database);
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<TenantProvisioner>().ProvisionAsync(tenant, "Synthetic Firm", ct);
        }

        var admin = factory.CreateClient().As("ana.admin", tenant, "tenant-admin", "user");
        var lawyer = factory.CreateClient().As("bruno.lawyer", tenant, "user");

        Assert.Equal(HttpStatusCode.Forbidden, (await lawyer.PostAsJsonAsync("/api/narrative-shortcuts", new { abbreviation = "pi", expansion = "petição inicial" }, ct)).StatusCode);
        var pi = await WorkGroupTeam.JsonAsync(await admin.PostAsJsonAsync("/api/narrative-shortcuts", new { abbreviation = "pi", expansion = "petição inicial" }, ct), ct, HttpStatusCode.Created);
        await WorkGroupTeam.AssertProblemAsync(admin.PostAsJsonAsync("/api/narrative-shortcuts", new { abbreviation = "PÍ", expansion = "outra" }, ct), "duplicate-abbreviation", ct);
        await WorkGroupTeam.AssertProblemAsync(admin.PostAsJsonAsync("/api/narrative-shortcuts", new { abbreviation = "duas palavras", expansion = "x" }, ct), "abbreviation-one-word", ct);
        await WorkGroupTeam.AssertProblemAsync(admin.PostAsJsonAsync("/api/narrative-shortcuts", new { abbreviation = "x" }, ct), "required", ct);
        // An inactive one may share the abbreviation, as in LegalDesk 12.
        await WorkGroupTeam.JsonAsync(await admin.PostAsJsonAsync("/api/narrative-shortcuts", new { abbreviation = "PI", expansion = "peça inicial", active = false }, ct), ct, HttpStatusCode.Created);

        var active = (await lawyer.GetFromJsonAsync<JsonArray>("/api/narrative-shortcuts?active=true", ct))!;
        Assert.Equal(["petição inicial"], active.Select(s => (string)s!["expansion"]!));

        var off = await WorkGroupTeam.JsonAsync(await admin.PutAsJsonAsync($"/api/narrative-shortcuts/{(string)pi["id"]!}",
            new { version = (int)pi["version"]!, abbreviation = "pi", expansion = "petição inicial", active = false }, ct), ct);
        Assert.False((bool)off["active"]!);
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PutAsJsonAsync($"/api/narrative-shortcuts/{(string)pi["id"]!}",
            new { version = (int)pi["version"]!, abbreviation = "pi", expansion = "x" }, ct)).StatusCode);
        Assert.Empty((await lawyer.GetFromJsonAsync<JsonArray>("/api/narrative-shortcuts?active=true", ct))!);
    }
}
