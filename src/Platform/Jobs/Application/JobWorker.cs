using LegalDesk.Platform.Tenancy.Contracts;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace LegalDesk.Platform.Jobs.Application;

/// <summary>The worker's loop (Host.Worker only): every poll, start due jobs for every Tenant and run due periodic jobs.</summary>
internal sealed partial class JobWorker(IServiceProvider services, JobRunner runner, PeriodicJobs periodic, JobsOptions options, TimeProvider clock, ILogger<JobWorker> logger)
    : BackgroundService
{
    private IReadOnlyList<string> tenants = [];
    private DateTimeOffset tenantsReadAt = DateTimeOffset.MinValue;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                var slugs = await TenantsAsync(stoppingToken);
                await runner.StartDueAsync(slugs, stoppingToken);
                await periodic.RunDueAsync(slugs, stoppingToken);
            }
            catch (Exception e) when (!stoppingToken.IsCancellationRequested)
            {
                LogPassFailed(e);
            }

            try
            {
                await Task.Delay(options.PollInterval, clock, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }

        await runner.DrainAsync(); // running jobs see the stop and go back to the queue
    }

    private async Task<IReadOnlyList<string>> TenantsAsync(CancellationToken ct)
    {
        if (clock.GetUtcNow() - tenantsReadAt < options.TenantListFor)
        {
            return tenants;
        }

        await using var scope = services.CreateAsyncScope();
        tenants = await scope.ServiceProvider.GetRequiredService<ITenantCatalog>().SlugsAsync(ct);
        tenantsReadAt = clock.GetUtcNow();
        return tenants;
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "The job runner's pass failed; it tries again at the next poll")]
    private partial void LogPassFailed(Exception error);
}
