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

    /// <summary>Two loops: jobs, and periodic clean-ups, so a slow clean-up never delays starting jobs (nor the reverse).</summary>
    protected override Task ExecuteAsync(CancellationToken stoppingToken) =>
        Task.WhenAll(LoopAsync(slugs => runner.StartDueAsync(slugs, stoppingToken), stoppingToken), LoopAsync(slugs => periodic.RunDueAsync(slugs, stoppingToken), stoppingToken))
            .ContinueWith(_ => runner.DrainAsync(), TaskScheduler.Default).Unwrap(); // running jobs see the stop and go back to the queue

    private async Task LoopAsync(Func<IReadOnlyList<string>, Task> pass, CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await pass(await TenantsAsync(stoppingToken));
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
                return;
            }
        }
    }

    private async Task<IReadOnlyList<string>> TenantsAsync(CancellationToken ct)
    {
        if (clock.GetUtcNow() - tenantsReadAt < options.TenantListFor)
        {
            return tenants;
        }

        await using var scope = services.CreateAsyncScope();
        var read = await scope.ServiceProvider.GetRequiredService<ITenantCatalog>().SlugsAsync(ct);
        (tenants, tenantsReadAt) = (read, clock.GetUtcNow()); // both loops read it; a stale copy is fine
        return read;
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "A pass of the worker's loop failed; it tries again at the next poll")]
    private partial void LogPassFailed(Exception error);
}
