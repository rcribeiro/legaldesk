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
// Brotli, then gzip, for JSON and NDJSON (docs/specs/prebill-review.md §4 "Response compression"): GUID-heavy pages shrink 3–5×.
// Safe over HTTPS here: no response echoes user input next to a secret (tokens travel in headers). A streamed NDJSON response stays
// streamed: each FlushAsync flushes the compressor, so every line still leaves as it is written (DashboardEndpoints).
builder.Services.AddResponseCompression(options =>
{
    options.EnableForHttps = true;
    options.Providers.Add<Microsoft.AspNetCore.ResponseCompression.BrotliCompressionProvider>();
    options.Providers.Add<Microsoft.AspNetCore.ResponseCompression.GzipCompressionProvider>();
    options.MimeTypes = ["application/json", "application/problem+json", "application/x-ndjson"];
});
builder.Services.Configure<Microsoft.AspNetCore.ResponseCompression.BrotliCompressionProviderOptions>(o => o.Level = System.IO.Compression.CompressionLevel.Fastest);
builder.Services.Configure<Microsoft.AspNetCore.ResponseCompression.GzipCompressionProviderOptions>(o => o.Level = System.IO.Compression.CompressionLevel.Fastest);
builder.Services.AddHealthChecks().AddDbContextCheck<TenancyDbContext>("database");

var app = builder.Build();

// Maintenance verbs: `migrate` brings every Tenant schema up to date; `seed` provisions the demo Tenant
// (synthetic data only; never real customer data, ADR-0015); `seed-volume [small|medium|large] [reset]` adds large synthetic Pre-bills
// to it (DemoVolume, `make seed-volume`).
if (args.Length > 0 && args[0] is "seed" or "seed-volume" && !app.Environment.IsDevelopment())
{
    // Demo data is for a developer's own stack: never into a shared or production database (ADR-0015).
    Console.Error.WriteLine($"`{args[0]}` runs only in the Development environment (ASPNETCORE_ENVIRONMENT), never against a shared database.");
    Environment.ExitCode = 1;
    return;
}

if (args.Length > 0 && args[0] == "seed-volume")
{
    await DemoVolume.SeedAsync(app.Services, args.Length > 1 ? args[1] : "medium", args.Contains("reset"), CancellationToken.None);
    return;
}

if (args.Length > 0 && args[0] == "integrity-check")
{
    Environment.ExitCode = await IntegrityCheckCommand.RunAsync(app.Services, args.Length > 1 ? args[1] : null, CancellationToken.None);
    return;
}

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
        await DemoTenant.SeedAsync(app.Services, CancellationToken.None);
        // Series for every demo office and a Pre-bill ready to issue Drafts from two offices (the worker emits it).
        await DemoIssue.SeedAsync(app.Services, CancellationToken.None);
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

app.UseResponseCompression();
app.UseClientAbortHandling();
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
