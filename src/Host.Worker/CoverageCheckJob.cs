using LegalDesk.Modules.Billing;
using LegalDesk.Platform.Tenancy;
using LegalDesk.Platform.Tenancy.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Host.Worker;

/// <summary>
/// The nightly Coverage Check (ADR-0045 §2, owner decision 2026-11-30): for every Tenant, lists each Matter, kind and month with
/// unbilled work that no Billing Arrangement covers, as Billing Issues. Runs once soon after start and then every night at
/// 02:00 (Brasília); one Tenant failing never stops the others. The same nightly pass checks each Tenant's running cap amounts against
/// its Cap Ledger (billing-methods-m3.md §4). Checks asked for with <c>POST /api/billing-issues/coverage-check</c>
/// are queued and run here within a minute.
/// </summary>
internal sealed partial class CoverageCheckJob(IServiceProvider services, ILogger<CoverageCheckJob> logger, TimeProvider time) : BackgroundService
{
    private static readonly TimeZoneInfo Zone = TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo");

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // Every minute: the checks Users asked for. Once a night (and soon after start): the full check of every Tenant.
        var nextFull = time.GetUtcNow().AddMinutes(1);
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(1), time);
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            if (time.GetUtcNow() >= nextFull)
            {
                await RunAllAsync(stoppingToken);
                nextFull = time.GetUtcNow() + UntilNextRun(time.GetUtcNow());
            }
            else
            {
                await RunRequestedAsync(stoppingToken);
            }
        }
    }

    /// <summary>The checks Users queued, in every Tenant.</summary>
    public async Task RunRequestedAsync(CancellationToken ct)
    {
        foreach (var slug in await SlugsAsync(ct))
        {
            try
            {
                await using var scope = services.CreateTenantScope(slug);
                await BillingModule.RunRequestedCoverageChecksAsync(scope.ServiceProvider, ct);
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                LogFailed(slug, e);
            }
        }
    }

    private async Task<List<string>> SlugsAsync(CancellationToken ct)
    {
        await using var scope = services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<TenancyDbContext>().Tenants.AsNoTracking().OrderBy(t => t.Slug).Select(t => t.Slug).ToListAsync(ct);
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
        foreach (var slug in await SlugsAsync(ct))
        {
            try
            {
                await using var scope = services.CreateTenantScope(slug);
                await BillingModule.RunRequestedCoverageChecksAsync(scope.ServiceProvider, ct);
                var result = await BillingModule.RunCoverageCheckAsync(scope.ServiceProvider, ct);
                LogChecked(slug, result.OpenIssues, result.Matters);
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                LogFailed(slug, e);
            }

            // The running cap amounts against the Cap Ledger (billing-methods-m3.md §4): a difference becomes a Billing Issue, never a fix.
            try
            {
                await using var scope = services.CreateTenantScope(slug);
                var caps = await BillingModule.RunCapLedgerCheckAsync(scope.ServiceProvider, ct);
                if (caps.Skipped)
                {
                    LogCapCheckSkipped(slug);
                }
                else if (caps.Mismatches > 0)
                {
                    LogCapMismatches(slug, caps.Mismatches, caps.Arrangements);
                }
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                LogCapCheckFailed(slug, e);
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Coverage Check of {Tenant}: {Issues} open issue(s) on {Matters} Matter(s)")]
    private partial void LogChecked(string tenant, int issues, int matters);

    [LoggerMessage(Level = LogLevel.Error, Message = "Coverage Check of {Tenant} failed")]
    private partial void LogFailed(string tenant, Exception exception);

    [LoggerMessage(Level = LogLevel.Error, Message = "Cap Ledger check of {Tenant}: {Mismatches} of {Arrangements} arrangement(s) differ from their ledger")]
    private partial void LogCapMismatches(string tenant, int mismatches, int arrangements);

    [LoggerMessage(Level = LogLevel.Information, Message = "Cap Ledger check of {Tenant} skipped: another Worker holds its lease")]
    private partial void LogCapCheckSkipped(string tenant);

    [LoggerMessage(Level = LogLevel.Error, Message = "Cap Ledger check of {Tenant} failed")]
    private partial void LogCapCheckFailed(string tenant, Exception exception);
}
