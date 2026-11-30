using System.Threading.RateLimiting;
using LegalDesk.Host.Api;
using LegalDesk.Platform.Identity;
using LegalDesk.Platform.Identity.Contracts;
using LegalDesk.Platform.Tenancy;
using LegalDesk.Platform.Tenancy.Application;
using LegalDesk.Platform.Tenancy.Contracts;
using LegalDesk.Platform.Tenancy.Infrastructure;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.Extensions.Diagnostics.HealthChecks;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddLegalDeskModules(builder.Configuration);
builder.Services.AddIdentityPlatform(builder.Configuration);
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy(LookupRateLimit.Policy, http => RateLimitPartition.GetTokenBucketLimiter(
        // Per Tenant and User: the same login in two Tenants is two people.
        $"{http.User.FindFirst(LegalDeskClaims.Tenant)?.Value}/{http.User.Identity?.Name ?? http.Connection.RemoteIpAddress?.ToString() ?? "anonymous"}",
        _ => new TokenBucketRateLimiterOptions
        {
            TokenLimit = LookupRateLimit.Burst,
            TokensPerPeriod = LookupRateLimit.PerSecond,
            ReplenishmentPeriod = TimeSpan.FromSeconds(1),
            QueueLimit = 0,
        }));
});
builder.Services.AddHealthChecks().AddDbContextCheck<TenancyDbContext>("database");

var app = builder.Build();

// Maintenance verbs: `migrate` brings every Tenant schema up to date; `seed` provisions the demo Tenant
// (synthetic data only; never real customer data, ADR-0015).
if (args.Length > 0 && args[0] is "migrate" or "seed")
{
    await using var scope = app.Services.CreateAsyncScope();
    var provisioner = scope.ServiceProvider.GetRequiredService<TenantProvisioner>();
    if (args[0] == "migrate")
    {
        await provisioner.MigrateAllAsync(CancellationToken.None);
    }
    else
    {
        await provisioner.ProvisionAsync(DemoTenant.Slug, DemoTenant.Name, CancellationToken.None);
        await DemoTenant.AssignProfilesAsync(app.Services, CancellationToken.None);
    }

    return;
}

// Local development only (compose sets Database__MigrateOnStartup): bring every Tenant schema up to date at startup, so
// pulling new migrations never leaves the local API failing. Elsewhere migrations run as an explicit job (`migrate`).
if (app.Configuration.GetValue<bool>("Database:MigrateOnStartup"))
{
    await using var scope = app.Services.CreateAsyncScope();
    await scope.ServiceProvider.GetRequiredService<TenantProvisioner>().MigrateAllAsync(CancellationToken.None);
}

app.UseAuthentication();
app.UseTenantResolution();
app.UseAuthorization();
app.UseRateLimiter();

app.MapHealthChecks("/health", new HealthCheckOptions { ResponseWriter = HealthResponse.WriteAsync });

app.MapGet("/api/me", (HttpContext http, ITenantContext tenant) => Results.Ok(new
{
    user = http.User.Identity?.Name,
    tenant = tenant.Slug,
    roles = http.User.FindAll(LegalDeskClaims.Roles).Select(c => c.Value),
})).RequireAuthorization();

app.MapLegalDeskModules();

await app.RunAsync();

/// <summary>Entry point, public so integration tests can host it.</summary>
public partial class Program
{
}

namespace LegalDesk.Host.Api
{
    internal static class DemoTenant
    {
        public const string Slug = "demo";
        public const string Name = "Escritório Demonstração (dados sintéticos)";

        /// <summary>The demo Users of infra/keycloak/realm-dev.json and their built-in Profiles (ADR-0036). Synthetic Users only.</summary>
        public static async Task AssignProfilesAsync(IServiceProvider services, CancellationToken ct)
        {
            await using var scope = services.CreateTenantScope(Slug);
            var assignments = scope.ServiceProvider.GetRequiredService<IProfileAssignments>();
            await assignments.AssignBuiltInAsync("ana.admin", BuiltInProfiles.Administrator, "seed", ct);
            await assignments.AssignBuiltInAsync("bruno.lawyer", BuiltInProfiles.Lawyer, "seed", ct);
        }
    }

    internal static class HealthResponse
    {
        public static Task WriteAsync(HttpContext http, HealthReport report) =>
            http.Response.WriteAsJsonAsync(new
            {
                status = report.Status == HealthStatus.Healthy ? "healthy" : report.Status.ToString().ToLowerInvariant(),
                checks = report.Entries.ToDictionary(e => e.Key, e => e.Value.Status.ToString().ToLowerInvariant()),
            });
    }
}
