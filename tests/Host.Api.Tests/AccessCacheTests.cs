using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Json.Nodes;
using LegalDesk.Platform.Identity.Contracts;
using LegalDesk.Platform.Identity.Infrastructure;
using LegalDesk.Platform.Tenancy;
using LegalDesk.Platform.Tenancy.Application;
using LegalDesk.Platform.Tenancy.Contracts.Caching;
using LegalDesk.TestSupport;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace LegalDesk.Host.Api.Tests;

/// <summary>
/// Resolved access is cached across requests under the Tenant's access generation (ADR-0036 §3): never stale after a change,
/// on the instance that made it or on any other. Synthetic Users only.
/// </summary>
public sealed class AccessCacheTests(DatabaseFixture database)
{
    private const string Area = "/api/configuration/draft"; // configuration.manage

    [Fact]
    public async Task A_revoked_Permission_is_refused_on_the_next_request_on_every_instance()
    {
        var ct = TestContext.Current.CancellationToken;
        const string tenant = "acc_cache_revoke";
        await using var one = await ProvisionedAsync(tenant);
        await using var two = new ApiFactory(database); // a second API instance on the same database
        var admin = one.CreateClient().As("ana.admin", tenant, "tenant-admin", "user");
        var profile = await JsonAsync(await admin.PostAsJsonAsync("/api/access/profiles", new { name = "Configuração", permissions = new[] { Permissions.ConfigurationManage } }, ct), HttpStatusCode.Created, ct);
        await JsonAsync(await admin.PutAsJsonAsync("/api/access/users/olga.config/profiles", new { profileIds = new[] { (string)profile["id"]! } }, ct), HttpStatusCode.OK, ct);
        var onOne = one.CreateClient().As("olga.config", tenant, "user");
        var onTwo = two.CreateClient().As("olga.config", tenant, "user");
        for (var i = 0; i < 3; i++) // cached on both instances
        {
            Assert.Equal(HttpStatusCode.OK, (await onOne.GetAsync(Area, ct)).StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await onTwo.GetAsync(Area, ct)).StatusCode);
        }

        await JsonAsync(await admin.PutAsJsonAsync($"/api/access/profiles/{profile["id"]}", new
        {
            version = (int)profile["version"]!,
            name = "Configuração",
            permissions = new[] { Permissions.DataIssuesManage },
        }, ct), HttpStatusCode.OK, ct);

        Assert.Equal(HttpStatusCode.Forbidden, (await onTwo.GetAsync(Area, ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await onOne.GetAsync(Area, ct)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await onTwo.GetAsync("/api/data-issues", ct)).StatusCode);
    }

    [Fact]
    public async Task A_Profile_taken_away_is_refused_on_the_next_request()
    {
        var ct = TestContext.Current.CancellationToken;
        const string tenant = "acc_cache_unassign";
        await using var api = await ProvisionedAsync(tenant);
        var admin = api.CreateClient().As("ana.admin", tenant, "tenant-admin", "user");
        var profile = await JsonAsync(await admin.PostAsJsonAsync("/api/access/profiles", new { name = "Configuração", permissions = new[] { Permissions.ConfigurationManage } }, ct), HttpStatusCode.Created, ct);
        var user = await JsonAsync(await admin.PutAsJsonAsync("/api/access/users/olga.config/profiles", new { profileIds = new[] { (string)profile["id"]! } }, ct), HttpStatusCode.OK, ct);
        var olga = api.CreateClient().As("olga.config", tenant, "user");
        Assert.Equal(HttpStatusCode.OK, (await olga.GetAsync(Area, ct)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await olga.GetAsync(Area, ct)).StatusCode);

        await JsonAsync(await admin.PutAsJsonAsync("/api/access/users/olga.config/profiles", new { version = (int)user["version"]!, profileIds = Array.Empty<string>() }, ct), HttpStatusCode.OK, ct);

        Assert.Equal(HttpStatusCode.Forbidden, (await olga.GetAsync(Area, ct)).StatusCode);
    }

    [Fact]
    [QueryBudget("GET /api/me/access (first request)")]
    [QueryBudget("GET /api/me/access")]
    [QueryBudget("GET /api/access/profiles")]
    public async Task Access_costs_one_query_per_request_once_resolved()
    {
        var ct = TestContext.Current.CancellationToken;
        const string tenant = "acc_cache_budget";
        await using var api = await ProvisionedAsync(tenant);
        var admin = api.CreateClient().As("ana.admin", tenant, "tenant-admin", "user");

        Assert.Equal(HttpStatusCode.OK, (await admin.MeasuredGetAsync("GET /api/me/access (first request)", "/api/me/access", ct)).StatusCode);
        for (var i = 0; i < 3; i++)
        {
            Assert.Equal(HttpStatusCode.OK, (await admin.MeasuredGetAsync("GET /api/me/access", "/api/me/access", ct)).StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await admin.MeasuredGetAsync("GET /api/access/profiles", "/api/access/profiles", ct)).StatusCode);
        }
    }

    [Fact]
    public async Task A_request_that_leaves_while_access_loads_never_fails_the_others_waiting_for_it()
    {
        var ct = TestContext.Current.CancellationToken;
        const string tenant = "acc_cache_abort";
        await using var api = await ProvisionedAsync(tenant);
        var principal = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(LegalDeskClaims.UserName, "ana.admin"), new Claim(LegalDeskClaims.Roles, LegalDeskRoles.TenantAdmin)],
            "test", LegalDeskClaims.UserName, LegalDeskClaims.Roles));

        for (var round = 0; round < 10; round++)
        {
            // A new generation each round: every round's callers miss the cache and share one load.
            await using (var scope = api.Services.CreateTenantScope(tenant))
            {
                await scope.ServiceProvider.GetRequiredService<IdentityDbContext>().Database
                    .ExecuteSqlRawAsync("UPDATE access_generation SET generation = generation + 1", ct);
            }

            var callers = Enumerable.Range(0, 8).Select(i => CallAsync(abort: i % 2 == 0)).ToList();
            var results = await Task.WhenAll(callers);
            Assert.All(results.Where(r => r is not null), r => Assert.Equal(BuiltInProfiles.Administrator, r!.ActiveProfile?.BuiltInKey));
            Assert.Equal(4, results.Count(r => r is not null));
        }

        // An aborted caller stops waiting and disposes its scope; the others, sharing the load it started, must still get the access.
        async Task<AccessSnapshot?> CallAsync(bool abort)
        {
            var scope = api.Services.CreateTenantScope(tenant);
            using var leave = new CancellationTokenSource();
            var call = scope.ServiceProvider.GetRequiredService<IAccess>().OfAsync(principal, abort ? leave.Token : ct);
            if (!abort)
            {
                var snapshot = await call;
                await scope.DisposeAsync();
                return snapshot;
            }

            // As ASP.NET Core does with an aborted request: the token is cancelled, the request's own wait ends, then its scope
            // (and DbContext) is disposed, possibly while the shared load it started still runs.
            await leave.CancelAsync();
            try
            {
                await call;
            }
            catch (Exception e) when (e is OperationCanceledException or System.Data.Common.DbException)
            {
                // The aborted request's own failure, whatever form it takes: its wait ends (OperationCanceledException), or its
                // own generation read is cancelled, which ODP.NET reports as ORA-01013 (an OracleException), not as a
                // cancellation. Only the callers that stay are under test.
            }

            await scope.DisposeAsync();
            return null;
        }
    }

    /// <summary>
    /// Deterministic: the caller that starts a shared load leaves (its token cancelled, its own resources disposed) while the
    /// load is held half-way; the load still completes for the callers that stayed, and is cached.
    /// </summary>
    [Fact]
    public async Task A_shared_load_finishes_for_the_callers_that_stay_when_the_caller_that_started_it_leaves()
    {
        var ct = TestContext.Current.CancellationToken;
        using var cache = new BoundedCache("test", sizeLimitBytes: 1_000);
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var loads = 0;
        async Task<string> Load()
        {
            Interlocked.Increment(ref loads);
            started.SetResult();
            await release.Task; // the database round trip, held until the first caller has left
            return "access";
        }

        using var leave = new CancellationTokenSource();
        var first = cache.GetOrLoadAsync("k", Load, TimeSpan.FromMinutes(1), _ => 10, leave.Token);
        await started.Task;
        var stayed = Enumerable.Range(0, 5).Select(i => cache.GetOrLoadAsync("k", Load, TimeSpan.FromMinutes(1), _ => 10, ct)).ToList();

        await leave.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => first);
        release.SetResult();

        Assert.All(await Task.WhenAll(stayed), v => Assert.Equal("access", v));
        Assert.Equal("access", await cache.GetOrLoadAsync("k", () => Task.FromResult("reloaded"), TimeSpan.FromMinutes(1), _ => 10, ct));
        Assert.Equal(1, loads);
    }

    [Fact]
    public async Task The_bounded_cache_loads_a_missing_key_once_for_concurrent_callers_and_keeps_within_its_limit()
    {
        var ct = TestContext.Current.CancellationToken;
        using var cache = new BoundedCache("test", sizeLimitBytes: 1_000);
        var loads = 0;
        var gate = new TaskCompletionSource();
        var callers = Enumerable.Range(0, 20).Select(_ => cache.GetOrLoadAsync("k", async () =>
        {
            Interlocked.Increment(ref loads);
            await gate.Task;
            return "v";
        }, TimeSpan.FromMinutes(1), _ => 10, ct)).ToList();
        gate.SetResult();
        Assert.All(await Task.WhenAll(callers), v => Assert.Equal("v", v));
        Assert.Equal(1, loads);

        for (var i = 0; i < 500; i++)
        {
            await cache.GetOrLoadAsync(i, () => Task.FromResult(i), TimeSpan.FromMinutes(1), _ => 100, ct);
        }

        Assert.InRange(cache.Count, 0, 10); // 1,000 bytes / 100 per entry
    }

    private async Task<ApiFactory> ProvisionedAsync(string tenant)
    {
        var factory = new ApiFactory(database);
        await using var scope = factory.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<TenantProvisioner>().ProvisionAsync(tenant, $"Synthetic Firm {tenant}", TestContext.Current.CancellationToken);
        return factory;
    }

    private static async Task<JsonObject> JsonAsync(HttpResponseMessage response, HttpStatusCode expected, CancellationToken ct)
    {
        var body = await response.Content.ReadAsStringAsync(ct);
        Assert.True(response.StatusCode == expected, $"{response.StatusCode}: {body}");
        return JsonNode.Parse(body)!.AsObject();
    }
}
