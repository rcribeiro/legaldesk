using LegalDesk.Modules.Billing;
using LegalDesk.Platform.Tenancy;
using LegalDesk.Platform.Tenancy.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Host.Worker;

/// <summary>
/// The nightly Coverage Check (ADR-0045 §2, owner decision 2026-11-30): for every Tenant, lists each Matter, kind and month with
/// unbilled work that no Billing Arrangement covers, as Billing Issues. Runs once soon after start and then every night at
/// 02:00 (Brasília); one Tenant failing never stops the others. On demand: <c>POST /api/billing-issues/coverage-check</c>.
/// </summary>
internal sealed partial class CoverageCheckJob(IServiceProvider services, ILogger<CoverageCheckJob> logger, TimeProvider time) : BackgroundService
{
    private static readonly TimeZoneInfo Zone = TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo");

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await Task.Delay(TimeSpan.FromMinutes(1), time, stoppingToken);
        while (!stoppingToken.IsCancellationRequested)
        {
            await RunAllAsync(stoppingToken);
            await Task.Delay(UntilNextRun(time.GetUtcNow()), time, stoppingToken);
        }
    }

    /// <summary>Time from <paramref name="now"/> to the next 02:00 in Brasília.</summary>
    internal static TimeSpan UntilNextRun(DateTimeOffset now)
    {
        var local = TimeZoneInfo.ConvertTime(now, Zone);
        var next = new DateTimeOffset(local.Date.AddHours(2), local.Offset);
        if (next <= local)
        {
            next = next.AddDays(1);
        }

        return next - local;
    }

    public async Task RunAllAsync(CancellationToken ct)
    {
        List<string> slugs;
        await using (var scope = services.CreateAsyncScope())
        {
            slugs = await scope.ServiceProvider.GetRequiredService<TenancyDbContext>().Tenants.AsNoTracking().OrderBy(t => t.Slug).Select(t => t.Slug).ToListAsync(ct);
        }

        foreach (var slug in slugs)
        {
            try
            {
                await using var scope = services.CreateTenantScope(slug);
                var result = await BillingModule.RunCoverageCheckAsync(scope.ServiceProvider, ct);
                LogChecked(slug, result.OpenIssues, result.Matters);
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                LogFailed(slug, e);
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Coverage Check of {Tenant}: {Issues} open issue(s) on {Matters} Matter(s)")]
    private partial void LogChecked(string tenant, int issues, int matters);

    [LoggerMessage(Level = LogLevel.Error, Message = "Coverage Check of {Tenant} failed")]
    private partial void LogFailed(string tenant, Exception exception);
}
