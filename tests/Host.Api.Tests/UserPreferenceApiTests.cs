using System.Net;
using System.Net.Http.Json;
using LegalDesk.Platform.Configuration.Application;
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
        // Empty is not a value (Oracle would store NULL); clearing a preference is a DELETE.
        Assert.Equal(HttpStatusCode.BadRequest, (await ana.PutAsJsonAsync("/api/me/preferences/shell.sidebar", new { value = "" }, ct)).StatusCode);

        using var anonymous = new ApiFactory(database).CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync("/api/me/preferences", ct)).StatusCode);
    }

    [Fact]
    public async Task A_User_keeps_at_most_200_preferences_and_a_token_without_a_user_name_has_none()
    {
        var (ana, _) = await ClientsAsync("prefs_cap", out var factory);
        var ct = TestContext.Current.CancellationToken;

        for (var i = 0; i < UserPreferenceService.MaxPerUser; i++)
        {
            Assert.Equal(HttpStatusCode.NoContent, (await ana.PutAsJsonAsync($"/api/me/preferences/tour.f{i}.main", new { value = "done" }, ct)).StatusCode);
        }

        Assert.Equal(HttpStatusCode.Conflict, (await ana.PutAsJsonAsync("/api/me/preferences/one.too.many", new { value = "x" }, ct)).StatusCode);
        // Changing one that exists is still allowed.
        Assert.Equal(HttpStatusCode.NoContent, (await ana.PutAsJsonAsync("/api/me/preferences/tour.f0.main", new { value = "skipped" }, ct)).StatusCode);

        var nameless = factory.CreateClient().As(TestSignIn.NoUserName, "prefs_cap", "user");
        Assert.Equal(HttpStatusCode.Forbidden, (await nameless.GetAsync("/api/me/preferences", ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await nameless.PutAsJsonAsync("/api/me/preferences/shell.sidebar", new { value = "rail" }, ct)).StatusCode);
    }

    private Task<(HttpClient Ana, HttpClient Bruno)> ClientsAsync(string tenant) => ClientsAsync(tenant, out _);

    private Task<(HttpClient Ana, HttpClient Bruno)> ClientsAsync(string tenant, out ApiFactory factory)
    {
        factory = new ApiFactory(database);
        return ProvisionAsync(factory, tenant);
    }

    private static async Task<(HttpClient Ana, HttpClient Bruno)> ProvisionAsync(ApiFactory factory, string tenant)
    {
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<TenantProvisioner>()
                .ProvisionAsync(tenant, "Synthetic Firm " + tenant, TestContext.Current.CancellationToken);
        }
        return (factory.CreateClient().As("ana.admin", tenant, "tenant-admin", "user"), factory.CreateClient().As("bruno.lawyer", tenant, "user"));
    }
}
