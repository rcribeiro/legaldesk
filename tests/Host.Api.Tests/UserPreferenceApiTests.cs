using System.Net;
using System.Net.Http.Json;
using LegalDesk.Platform.Tenancy.Application;
using LegalDesk.TestSupport;
using Microsoft.Extensions.DependencyInjection;

namespace LegalDesk.Host.Api.Tests;

/// <summary>A User's own preferences (Guided Tours seen, menu collapsed) follow them across browsers and stay private.</summary>
public sealed class UserPreferenceApiTests(DatabaseFixture database)
{
    [Fact]
    public async Task A_User_saves_changes_and_removes_their_own_preferences_only()
    {
        var (ana, bruno) = await ClientsAsync("prefs_flow");
        var ct = TestContext.Current.CancellationToken;

        Assert.Empty((await ana.GetFromJsonAsync<Dictionary<string, string>>("/api/me/preferences", ct))!);

        Assert.Equal(HttpStatusCode.NoContent, (await ana.PutAsJsonAsync("/api/me/preferences/tour.clients.list", new { value = "done" }, ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await ana.PutAsJsonAsync("/api/me/preferences/shell.sidebar", new { value = "expanded" }, ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await ana.PutAsJsonAsync("/api/me/preferences/shell.sidebar", new { value = "rail" }, ct)).StatusCode);

        var anas = await ana.GetFromJsonAsync<Dictionary<string, string>>("/api/me/preferences", ct);
        Assert.Equal("done", anas!["tour.clients.list"]);
        Assert.Equal("rail", anas["shell.sidebar"]);
        Assert.Empty((await bruno.GetFromJsonAsync<Dictionary<string, string>>("/api/me/preferences", ct))!);

        Assert.Equal(HttpStatusCode.NoContent, (await ana.DeleteAsync("/api/me/preferences/tour.clients.list", ct)).StatusCode);
        Assert.False((await ana.GetFromJsonAsync<Dictionary<string, string>>("/api/me/preferences", ct))!.ContainsKey("tour.clients.list"));
    }

    [Fact]
    public async Task Bad_names_and_values_are_refused_and_anonymous_callers_are_not_let_in()
    {
        var (ana, _) = await ClientsAsync("prefs_rules");
        var ct = TestContext.Current.CancellationToken;

        Assert.Equal(HttpStatusCode.BadRequest, (await ana.PutAsJsonAsync("/api/me/preferences/Tour%20Clients", new { value = "done" }, ct)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await ana.PutAsJsonAsync("/api/me/preferences/shell.sidebar", new { value = new string('x', 2001) }, ct)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await ana.PutAsJsonAsync("/api/me/preferences/shell.sidebar", new { }, ct)).StatusCode);

        using var anonymous = new ApiFactory(database).CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync("/api/me/preferences", ct)).StatusCode);
    }

    private async Task<(HttpClient Ana, HttpClient Bruno)> ClientsAsync(string tenant)
    {
        var factory = new ApiFactory(database);
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<TenantProvisioner>()
                .ProvisionAsync(tenant, "Synthetic Firm " + tenant, TestContext.Current.CancellationToken);
        }
        return (factory.CreateClient().As("ana.admin", tenant, "tenant-admin", "user"), factory.CreateClient().As("bruno.lawyer", tenant, "user"));
    }
}
