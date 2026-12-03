using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using LegalDesk.Platform.Identity.Contracts;
using LegalDesk.Platform.Tenancy.Application;
using LegalDesk.TestSupport;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace LegalDesk.Host.Api.Tests;

/// <summary>
/// The Home Dashboard framework (ADR-0040; docs/specs/home-dashboard.md §3, §7, §8): layouts per User and Active Profile, the
/// Widget Catalogue and the streamed batch, over the fake Datasets of <see cref="DashboardFakes"/>. Synthetic Users only.
/// </summary>
public sealed class DashboardApiTests(DatabaseFixture database)
{
    [Fact]
    public async Task A_User_saves_their_layout_with_a_version_and_resets_it_to_the_Profile_default()
    {
        var (api, _, lawyer) = await StartAsync("dash_layout");
        await using var _f = api;
        var ct = TestContext.Current.CancellationToken;

        var start = await lawyer.GetFromJsonAsync<JsonObject>("/api/dashboard", ct);
        Assert.True((bool)start!["isDefault"]!);
        Assert.Equal(0, (int)start["version"]!);
        Assert.Equal("lawyer", (string)start["profile"]!["builtInKey"]!);

        // Example 11: save (version 1), a second tab's stale save gets 409.
        var saved = await JsonAsync(await lawyer.PutAsJsonAsync("/api/dashboard", new
        {
            version = 0,
            widgets = new object[] { new { key = "test.own", size = "L", settings = new { period = "month", view = "table" } }, new { key = "test.shared-a", size = "S" } },
        }, ct), ct);
        Assert.Equal(1, (int)saved["version"]!);
        Assert.False((bool)saved["isDefault"]!);
        Assert.Equal(["test.own", "test.shared-a"], saved["widgets"]!.AsArray().Select(w => (string)w!["key"]!));
        Assert.Equal("month", (string)saved["widgets"]![0]!["settings"]!["period"]!);
        Assert.Equal(HttpStatusCode.Conflict, (await lawyer.PutAsJsonAsync("/api/dashboard", new { version = 0, widgets = Array.Empty<object>() }, ct)).StatusCode);

        await AssertProblemAsync(lawyer.PutAsJsonAsync("/api/dashboard", new { version = 1, widgets = new[] { new { key = "test.everyone", size = "L" } } }, ct), "widget-not-available", ct);
        await AssertProblemAsync(lawyer.PutAsJsonAsync("/api/dashboard", new { version = 1, widgets = new[] { new { key = "no.such-widget", size = "L" } } }, ct), "widget-not-available", ct);
        await AssertProblemAsync(lawyer.PutAsJsonAsync("/api/dashboard", new { version = 1, widgets = new[] { new { key = "test.own", size = "S" }, new { key = "test.own", size = "M" } } }, ct), "duplicate-widget", ct);
        await AssertProblemAsync(lawyer.PutAsJsonAsync("/api/dashboard", new { version = 1, widgets = new[] { new { key = "test.shared-a", size = "L" } } }, ct), "invalid-size", ct);
        await AssertProblemAsync(lawyer.PutAsJsonAsync("/api/dashboard", new { version = 1, widgets = new[] { new { key = "test.own", size = "S", settings = new { professionalId = Guid.NewGuid().ToString() } } } }, ct), "invalid-setting", ct);
        await AssertProblemAsync(lawyer.PutAsJsonAsync("/api/dashboard", new { version = 1, widgets = Enumerable.Range(0, 25).Select(_ => new { key = "test.own", size = "S" }) }, ct), "too-many-widgets", ct);

        // Example 12: reset returns to the Profile default.
        var reset = await JsonAsync(await lawyer.DeleteAsync("/api/dashboard", ct), ct);
        Assert.True((bool)reset["isDefault"]!);
        Assert.Equal(0, (int)reset["version"]!);
    }

    [Fact]
    public async Task Nothing_in_a_request_names_another_User_and_each_Active_Profile_has_its_own_layout()
    {
        var (api, admin, lawyer) = await StartAsync("dash_identity");
        await using var _f = api;
        var ct = TestContext.Current.CancellationToken;
        await JsonAsync(await admin.PutAsJsonAsync("/api/dashboard", new { version = 0, widgets = new[] { new { key = "test.everyone", size = "L" } } }, ct), ct);

        // Example 18: the query string never chooses whose layout.
        var mine = await lawyer.GetFromJsonAsync<JsonObject>("/api/dashboard?login=ana.admin&user=ana.admin", ct);
        Assert.True((bool)mine!["isDefault"]!);
        Assert.Equal("lawyer", (string)mine["profile"]!["builtInKey"]!);

        // Bruno holds two Profiles: each Active Profile keeps its own arrangement.
        var profiles = (await admin.GetFromJsonAsync<JsonArray>("/api/access/profiles", ct))!;
        string ProfileId(string key) => (string)profiles.Single(p => (string?)p!["builtInKey"] == key)!["id"]!;
        await JsonAsync(await admin.PutAsJsonAsync("/api/access/users/bruno.lawyer/profiles",
            new { profileIds = new[] { ProfileId(BuiltInProfiles.Lawyer), ProfileId(BuiltInProfiles.Partner) } }, ct), ct);
        await JsonAsync(await lawyer.PutAsJsonAsync("/api/me/active-profile", new { profileId = ProfileId(BuiltInProfiles.Lawyer) }, ct), ct);
        await JsonAsync(await lawyer.PutAsJsonAsync("/api/dashboard", new { version = 0, widgets = new[] { new { key = "test.own", size = "S" } } }, ct), ct);
        await JsonAsync(await lawyer.PutAsJsonAsync("/api/me/active-profile", new { profileId = ProfileId(BuiltInProfiles.Partner) }, ct), ct);
        var asPartner = (await lawyer.GetFromJsonAsync<JsonObject>("/api/dashboard", ct))!;
        Assert.Equal("partner", (string)asPartner["profile"]!["builtInKey"]!);
        Assert.True((bool)asPartner["isDefault"]!);
        await JsonAsync(await lawyer.PutAsJsonAsync("/api/me/active-profile", new { profileId = ProfileId(BuiltInProfiles.Lawyer) }, ct), ct);
        Assert.Equal("test.own", (string)(await lawyer.GetFromJsonAsync<JsonObject>("/api/dashboard", ct))!["widgets"]![0]!["key"]!);

        // Example 9: a setting naming a Professional is refused, and query parameters are ignored.
        var lines = await BatchAsync(lawyer, "/api/dashboard/data?professionalId=x&prof_id=x&login=ana.admin",
            new { widgets = new object[] { new { key = "test.own", settings = new { professionalId = "carla" } }, new { key = "test.shared-a" } } }, ct);
        Assert.Equal("invalid-setting", (string)lines["test.own"]["error"]!);
        Assert.Equal("bruno.lawyer".Length, (decimal)lines["test.shared-a"]["data"]!["value"]!);
    }

    [Fact]
    public async Task The_catalogue_and_every_batch_key_are_checked_against_the_Active_Profile()
    {
        var (api, admin, lawyer) = await StartAsync("dash_catalogue");
        await using var _f = api;
        var ct = TestContext.Current.CancellationToken;

        var lawyers = (await lawyer.GetFromJsonAsync<JsonArray>("/api/dashboard/catalogue", ct))!.Select(w => (string)w!["key"]!).ToList();
        Assert.Contains("test.own", lawyers);
        Assert.DoesNotContain("test.everyone", lawyers);
        var own = (await lawyer.GetFromJsonAsync<JsonArray>("/api/dashboard/catalogue", ct))!.Single(w => (string)w!["key"]! == "test.own")!;
        Assert.Equal("kpi", (string)own["visual"]!);
        Assert.Equal(["S", "M", "L"], own["sizes"]!.AsArray().Select(s => (string)s!));
        Assert.Equal("week", (string)own["settings"]![0]!["default"]!);
        Assert.Contains("test.everyone", (await admin.GetFromJsonAsync<JsonArray>("/api/dashboard/catalogue", ct))!.Select(w => (string)w!["key"]!));

        // Example 8: a key the User isn't offered fails alone; the others in the batch still return their data.
        var response = await lawyer.PostAsJsonAsync("/api/dashboard/data",
            new { widgets = new object[] { new { key = "test.everyone" }, new { key = "test.own" }, new { key = "no.such-widget" } } }, ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/x-ndjson", response.Content.Headers.ContentType!.MediaType);
        var lines = Lines(await response.Content.ReadAsStringAsync(ct));
        Assert.Equal("widget-not-available", (string)lines["test.everyone"]["error"]!);
        Assert.Equal("unknown-widget", (string)lines["no.such-widget"]["error"]!);
        Assert.Equal("bruno.lawyer".Length, (decimal)lines["test.own"]["data"]!["value"]!);
        Assert.Equal("week", (string)lines["test.own"]["data"]!["settings"]!["period"]!);
        Assert.NotNull(lines["test.own"]["asOf"]);
        Assert.Equal("/time-entries", (string)lines["test.own"]["link"]!);

        Assert.Equal(HttpStatusCode.BadRequest, (await lawyer.PostAsJsonAsync("/api/dashboard/data", new { widgets = Array.Empty<object>() }, ct)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await lawyer.PostAsJsonAsync("/api/dashboard/data",
            new { widgets = Enumerable.Range(0, 25).Select(i => new { key = $"k{i}" }) }, ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await api.CreateClient().PostAsJsonAsync("/api/dashboard/data", new { widgets = new[] { new { key = "test.own" } } }, ct)).StatusCode);
    }

    [Fact]
    public async Task A_Widget_whose_Permission_is_removed_is_hidden_and_comes_back_in_its_place()
    {
        var (api, admin, lawyer) = await StartAsync("dash_lost");
        await using var _f = api;
        var ct = TestContext.Current.CancellationToken;
        var profiles = (await admin.GetFromJsonAsync<JsonArray>("/api/access/profiles", ct))!;
        var clerk = profiles.Single(p => (string?)p!["builtInKey"] == BuiltInProfiles.BillingClerk)!;
        await JsonAsync(await admin.PutAsJsonAsync("/api/access/users/bruno.lawyer/profiles", new { profileIds = new[] { (string)clerk["id"]! } }, ct), ct);
        await JsonAsync(await lawyer.PutAsJsonAsync("/api/dashboard", new
        {
            version = 0,
            widgets = new[] { new { key = "test.shared-a", size = "S" }, new { key = "test.everyone", size = "L" }, new { key = "test.shared-b", size = "S" } },
        }, ct), ct);

        // Example 10: Ana removes time-entries.view-all from Faturista.
        var withoutViewAll = await ChangePermissionsAsync(admin, clerk, p => p.Where(x => x != Permissions.TimeEntriesViewAll), ct);
        var hidden = (await lawyer.GetFromJsonAsync<JsonObject>("/api/dashboard", ct))!;
        Assert.Equal(["test.shared-a", "test.shared-b"], hidden["widgets"]!.AsArray().Select(w => (string)w!["key"]!));
        Assert.DoesNotContain("test.everyone", (await lawyer.GetFromJsonAsync<JsonArray>("/api/dashboard/catalogue", ct))!.Select(w => (string)w!["key"]!));
        var lines = await BatchAsync(lawyer, "/api/dashboard/data", new { widgets = new[] { new { key = "test.everyone" } } }, ct);
        Assert.Equal("widget-not-available", (string)lines["test.everyone"]["error"]!);

        // Saving meanwhile keeps the hidden Widget in storage.
        await JsonAsync(await lawyer.PutAsJsonAsync("/api/dashboard", new
        {
            version = (int)hidden["version"]!,
            widgets = new[] { new { key = "test.shared-b", size = "S" }, new { key = "test.shared-a", size = "S" } },
        }, ct), ct);

        await ChangePermissionsAsync(admin, withoutViewAll, p => p.Append(Permissions.TimeEntriesViewAll), ct);
        var back = (await lawyer.GetFromJsonAsync<JsonObject>("/api/dashboard", ct))!;
        Assert.Equal(["test.shared-b", "test.everyone", "test.shared-a"], back["widgets"]!.AsArray().Select(w => (string)w!["key"]!));
    }

    /// <param name="brotli">Asked compressed (prebill-review §4 "Response compression"): each line must still leave as it is written.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_slow_Widget_times_out_alone_while_the_others_stream_first(bool brotli)
    {
        var tenant = brotli ? "dash_slow_br" : "dash_slow";
        var (api, _, lawyer) = await StartAsync(tenant);
        await using var _f = api;
        var ct = TestContext.Current.CancellationToken;

        // Example 20.
        var clock = Stopwatch.StartNew();
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/dashboard/data")
        {
            Content = JsonContent.Create(new { widgets = new object[] { new { key = "test.slow" }, new { key = "test.own" }, new { key = "test.shared-a" } } }),
        };
        if (brotli)
        {
            request.Headers.AcceptEncoding.ParseAdd("br");
        }

        using var response = await lawyer.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
        Assert.Equal(brotli ? ["br"] : [], response.Content.Headers.ContentEncoding);
        var body = await response.Content.ReadAsStreamAsync(ct);
        using var reader = new StreamReader(brotli ? new System.IO.Compression.BrotliStream(body, System.IO.Compression.CompressionMode.Decompress) : body);
        var order = new List<string>();
        var firstTwoAt = TimeSpan.Zero;
        while (await reader.ReadLineAsync(ct) is { } text)
        {
            var line = JsonNode.Parse(text)!.AsObject();
            order.Add((string)line["key"]!);
            if (order.Count == 2)
            {
                firstTwoAt = clock.Elapsed;
            }

            if ((string)line["key"]! == "test.slow")
            {
                Assert.Equal("timeout", (string)line["error"]!);
            }
        }

        Assert.Equal("test.slow", order[^1]);
        Assert.Equal(3, order.Count);
        Assert.True(firstTwoAt < TimeSpan.FromSeconds(2), $"the fast Widgets arrived after {firstTwoAt}");
        Assert.InRange(clock.Elapsed, TimeSpan.FromSeconds(2.9), TimeSpan.FromSeconds(6)); // 3 s, plus a loaded CI runner
        await Task.Delay(200, ct);
        Assert.Equal(1, DashboardFakes.Cancelled.GetValueOrDefault(tenant)); // its query was cancelled, not left running
    }

    [Fact]
    public async Task Equal_queries_run_once_per_batch_and_cached_results_never_cross_scopes()
    {
        var (api, admin, lawyer) = await StartAsync("dash_cache");
        await using var _f = api;
        var ct = TestContext.Current.CancellationToken;
        var other = api.CreateClient().As("di.lawyer", "dash_cache", "user");

        // Example 22: two Widgets asking the same query share one run.
        var lines = await BatchAsync(lawyer, "/api/dashboard/data", new { widgets = new[] { new { key = "test.shared-a" }, new { key = "test.shared-b" } } }, ct);
        Assert.Equal(1, DashboardFakes.QueriesOf("dash_cache", "test-own"));
        Assert.Equal("bruno.lawyer".Length, (decimal)lines["test.shared-b"]["data"]!["value"]!);

        // Cached for Bruno; never served to another scope.
        await BatchAsync(lawyer, "/api/dashboard/data", new { widgets = new[] { new { key = "test.shared-a" } } }, ct);
        Assert.Equal(1, DashboardFakes.QueriesOf("dash_cache", "test-own"));
        var others = await BatchAsync(other, "/api/dashboard/data", new { widgets = new[] { new { key = "test.shared-a" } } }, ct);
        Assert.Equal("di.lawyer".Length, (decimal)others["test.shared-a"]["data"]!["value"]!);
        Assert.Equal(2, DashboardFakes.QueriesOf("dash_cache", "test-own"));

        // Example 15: "Atualizar" bypasses the cache, at most once per Widget every 10 seconds.
        var refreshed = await BatchAsync(lawyer, "/api/dashboard/data", new { widgets = new[] { new { key = "test.shared-a" } }, refresh = true }, ct);
        Assert.Null(refreshed["test.shared-a"]["error"]);
        Assert.Equal(3, DashboardFakes.QueriesOf("dash_cache", "test-own"));
        var again = await BatchAsync(lawyer, "/api/dashboard/data", new { widgets = new[] { new { key = "test.shared-a" }, new { key = "test.shared-b" } }, refresh = true }, ct);
        Assert.Equal("refresh-too-soon", (string)again["test.shared-a"]["error"]!);
        Assert.Null(again["test.shared-b"]["error"]);
        Assert.NotNull(await admin.GetFromJsonAsync<JsonArray>("/api/dashboard/catalogue", ct));
    }

    [Fact]
    public async Task A_Widget_about_the_User_s_own_data_is_never_served_from_another_User_s_cache()
    {
        var (api, admin, _) = await StartAsync("dash_mine");
        await using var _f = api;
        var ct = TestContext.Current.CancellationToken;
        var profiles = (await admin.GetFromJsonAsync<JsonArray>("/api/access/profiles", ct))!;
        var clerk = (string)profiles.Single(p => (string?)p!["builtInKey"] == BuiltInProfiles.BillingClerk)!["id"]!;
        await JsonAsync(await admin.PutAsJsonAsync("/api/access/users/fabio.billing/profiles", new { profileIds = new[] { clerk } }, ct), ct);
        var fabio = api.CreateClient().As("fabio.billing", "dash_mine", "user");

        // Both see everyone's rows (the same Dataset scope key), but the Widget shows each one's own.
        var first = await BatchAsync(admin, "/api/dashboard/data", new { widgets = new[] { new { key = "test.mine" } } }, ct);
        Assert.Equal("ana.admin".Length, (decimal)first["test.mine"]["data"]!["value"]!);
        var second = await BatchAsync(fabio, "/api/dashboard/data", new { widgets = new[] { new { key = "test.mine" } } }, ct);
        Assert.Equal("fabio.billing".Length, (decimal)second["test.mine"]["data"]!["value"]!);
    }

    [Fact]
    public async Task A_Widget_waiting_for_its_turn_does_not_spend_its_own_time()
    {
        var (api, _, lawyer) = await StartAsync("dash_queue");
        await using var _f = api;
        var ct = TestContext.Current.CancellationToken;

        // Seven 2-second Widgets, six at a time: the seventh waits about 2 s, then runs its own 2 s, under its 3 s.
        var clock = Stopwatch.StartNew();
        var lines = await BatchAsync(lawyer, "/api/dashboard/data", new { widgets = Enumerable.Range(1, 7).Select(i => new { key = $"test.queued-{i}" }) }, ct);
        Assert.All(lines.Values, l => Assert.Null(l["error"]));
        Assert.True(clock.Elapsed > TimeSpan.FromSeconds(3.5), $"took {clock.Elapsed}: the seventh should have waited for a turn");
    }

    [Fact]
    public async Task Hidden_Widgets_count_towards_the_limit_of_24()
    {
        var (api, admin, lawyer) = await StartAsync("dash_limit");
        await using var _f = api;
        var ct = TestContext.Current.CancellationToken;
        var profiles = (await admin.GetFromJsonAsync<JsonArray>("/api/access/profiles", ct))!;
        var clerk = profiles.Single(p => (string?)p!["builtInKey"] == BuiltInProfiles.BillingClerk)!;
        await JsonAsync(await admin.PutAsJsonAsync("/api/access/users/bruno.lawyer/profiles", new { profileIds = new[] { (string)clerk["id"]! } }, ct), ct);
        var saved = await JsonAsync(await lawyer.PutAsJsonAsync("/api/dashboard", new
        {
            version = 0,
            widgets = Enumerable.Range(1, 23).Select(i => new { key = $"test.n{i:00}", size = "S" }).Prepend(new { key = "test.everyone", size = "M" }),
        }, ct), ct);
        Assert.Equal(24, saved["widgets"]!.AsArray().Count);

        await ChangePermissionsAsync(admin, clerk, p => p.Where(x => x != Permissions.TimeEntriesViewAll), ct);
        var visible = (await lawyer.GetFromJsonAsync<JsonObject>("/api/dashboard", ct))!;
        Assert.Equal(23, visible["widgets"]!.AsArray().Count);
        await AssertProblemAsync(lawyer.PutAsJsonAsync("/api/dashboard", new
        {
            version = (int)visible["version"]!,
            widgets = Enumerable.Range(1, 24).Select(i => new { key = $"test.n{i:00}", size = "S" }),
        }, ct), "too-many-widgets", ct);
    }

    [Fact]
    public void Hidden_Widgets_go_back_where_they_were()
    {
        static Platform.Dashboard.Domain.LayoutWidget W(string key) => new(key, Platform.Dashboard.Contracts.WidgetSize.S);
        var offered = new HashSet<string> { "a", "b", "c" };
        var result = Platform.Dashboard.Application.HomeDashboardService.KeepHidden([W("x"), W("a"), W("y"), W("b")], [W("b"), W("c")], offered);
        Assert.Equal(["x", "b", "y", "c"], result.Select(w => w.Key));
    }

    private static async Task<JsonObject> ChangePermissionsAsync(HttpClient admin, JsonNode profile, Func<IEnumerable<string>, IEnumerable<string>> change, CancellationToken ct)
    {
        var current = (await admin.GetFromJsonAsync<JsonObject>($"/api/access/profiles/{(string)profile["id"]!}", ct))!;
        return await JsonAsync(await admin.PutAsJsonAsync($"/api/access/profiles/{(string)current["id"]!}", new
        {
            version = (int)current["version"]!,
            name = (string)current["name"]!,
            description = (string?)current["description"],
            isDefault = (bool)current["isDefault"]!,
            permissions = change(current["permissions"]!.AsArray().Select(x => (string)x!)).ToArray(),
        }, ct), ct);
    }

    private static async Task<Dictionary<string, JsonObject>> BatchAsync(HttpClient client, string path, object body, CancellationToken ct)
    {
        var response = await client.PostAsJsonAsync(path, body, ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return Lines(await response.Content.ReadAsStringAsync(ct));
    }

    private static Dictionary<string, JsonObject> Lines(string ndjson) =>
        ndjson.Split('\n', StringSplitOptions.RemoveEmptyEntries)
            .Select(l => JsonNode.Parse(l)!.AsObject())
            .ToDictionary(l => (string)l["key"]!);

    private static async Task<JsonObject> JsonAsync(HttpResponseMessage response, CancellationToken ct)
    {
        var body = await response.Content.ReadAsStringAsync(ct);
        Assert.True(response.IsSuccessStatusCode, $"{response.StatusCode}: {body}");
        return JsonNode.Parse(body)!.AsObject();
    }

    private static async Task AssertProblemAsync(Task<HttpResponseMessage> call, string code, CancellationToken ct)
    {
        var response = await call;
        var body = await response.Content.ReadAsStringAsync(ct);
        Assert.True(response.StatusCode == HttpStatusCode.UnprocessableEntity, $"{response.StatusCode}: {body}");
        Assert.Contains($"\"{code}\"", body, StringComparison.Ordinal);
    }

    private async Task<(WebApplicationFactory<Program> Api, HttpClient Admin, HttpClient Lawyer)> StartAsync(string tenant)
    {
        var api = new ApiFactory(database).WithFakes();
        await using (var scope = api.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<TenantProvisioner>().ProvisionAsync(tenant, $"Synthetic Firm {tenant}", TestContext.Current.CancellationToken);
        }

        return (api, api.CreateClient().As("ana.admin", tenant, "tenant-admin", "user"), api.CreateClient().As("bruno.lawyer", tenant, "user"));
    }
}
