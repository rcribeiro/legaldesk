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
        // Only what the Narrative field can expand: letters, digits, dots, dashes, underscores.
        await WorkGroupTeam.AssertProblemAsync(admin.PostAsJsonAsync("/api/narrative-shortcuts", new { abbreviation = "p/i", expansion = "x" }, ct), "abbreviation-characters", ct);
        // An inactive one may share the abbreviation, as in LegalDesk 12.
        await WorkGroupTeam.JsonAsync(await admin.PostAsJsonAsync("/api/narrative-shortcuts", new { abbreviation = "PI", expansion = "peça inicial", active = false }, ct), ct, HttpStatusCode.Created);

        var active = (await lawyer.GetFromJsonAsync<JsonArray>("/api/narrative-shortcuts/active", ct))!;
        Assert.Equal(["petição inicial"], active.Select(s => (string)s!["expansion"]!));

        var off = await WorkGroupTeam.JsonAsync(await admin.PutAsJsonAsync($"/api/narrative-shortcuts/{(string)pi["id"]!}",
            new { version = (int)pi["version"]!, abbreviation = "pi", expansion = "petição inicial", active = false }, ct), ct);
        Assert.False((bool)off["active"]!);
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PutAsJsonAsync($"/api/narrative-shortcuts/{(string)pi["id"]!}",
            new { version = (int)pi["version"]!, abbreviation = "pi", expansion = "x" }, ct)).StatusCode);
        Assert.Empty((await lawyer.GetFromJsonAsync<JsonArray>("/api/narrative-shortcuts/active", ct))!);
    }

    [Fact]
    public async Task The_admin_list_filters_sorts_pages_50_at_a_time_and_exports()
    {
        var ct = TestContext.Current.CancellationToken;
        const string tenant = "te_shortcuts_list";
        await using var factory = new ApiFactory(database);
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<TenantProvisioner>().ProvisionAsync(tenant, "Synthetic Firm", ct);
        }

        var admin = factory.CreateClient().As("ana.admin", tenant, "tenant-admin", "user");
        var lawyer = factory.CreateClient().As("bruno.lawyer", tenant, "user");
        for (var i = 0; i < 60; i++)
        {
            await WorkGroupTeam.JsonAsync(await admin.PostAsJsonAsync("/api/narrative-shortcuts", new { abbreviation = $"t{i:00}", expansion = $"Termo fictício {i}", active = i % 10 != 0 }, ct), ct, HttpStatusCode.Created);
        }

        // Only Tenant Admins see the admin list.
        Assert.Equal(HttpStatusCode.Forbidden, (await lawyer.GetAsync("/api/narrative-shortcuts", ct)).StatusCode);

        var first = (await admin.GetFromJsonAsync<JsonObject>("/api/narrative-shortcuts", ct))!;
        Assert.Equal((50, 60), (first["items"]!.AsArray().Count, (int)first["total"]!));
        var rest = (await admin.GetFromJsonAsync<JsonObject>($"/api/narrative-shortcuts?after={Uri.EscapeDataString((string)first["next"]!)}", ct))!;
        Assert.Equal(10, rest["items"]!.AsArray().Count);
        Assert.Null(rest["next"]);
        var all = first["items"]!.AsArray().Concat(rest["items"]!.AsArray()).Select(s => (string)s!["abbreviation"]!).ToList();
        Assert.Equal(Enumerable.Range(0, 60).Select(i => $"t{i:00}"), all);

        // Descending, and filtered by state.
        var down = (await admin.GetFromJsonAsync<JsonObject>("/api/narrative-shortcuts?sort=-abbreviation", ct))!;
        Assert.Equal("t59", (string)down["items"]![0]!["abbreviation"]!);
        var inactive = (await admin.GetFromJsonAsync<JsonObject>("/api/narrative-shortcuts?f=active:eq:false", ct))!;
        Assert.Equal(6, (int)inactive["total"]!);

        var csv = await admin.ExportStringAsync("narrative-shortcuts", "f=active:eq:false", ct);
        Assert.Equal(7, csv.Split("\r\n", StringSplitOptions.RemoveEmptyEntries).Length); // header and 6 rows
    }
}
