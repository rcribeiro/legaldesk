using LegalDesk.Platform.Tenancy.Contracts;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace LegalDesk.Platform.Jobs.Application;

/// <summary>The worker's loop (Host.Worker only): every poll, start due jobs for every Tenant and run due periodic jobs.</summary>
internal sealed partial class JobWorker(IServiceProvider services, JobRunner runner, PeriodicJobs periodic, JobsOptions options, TimeProvider clock, ILogger<JobWorker> logger)
    : BackgroundService
{
    private static readonly string Worker = $"{Environment.MachineName}:{Environment.ProcessId}";
    private IReadOnlyList<string> tenants = [];
    private DateTimeOffset tenantsReadAt = DateTimeOffset.MinValue;
    private DateTimeOffset stampedAt = DateTimeOffset.MinValue;
    private int stamps;

    /// <summary>Two loops: jobs, and periodic clean-ups, so a slow clean-up never delays starting jobs (nor the reverse).</summary>
    protected override Task ExecuteAsync(CancellationToken stoppingToken) =>
        Task.WhenAll(LoopAsync(async slugs => { await runner.StartDueAsync(slugs, stoppingToken); await StampAsync(stoppingToken); }, stoppingToken), LoopAsync(slugs => periodic.RunDueAsync(slugs, stoppingToken), stoppingToken))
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

    /// <summary>
    /// The heartbeat (<see cref="IWorkerHeartbeat"/>): after a pass of the job loop, at most every <see cref="WorkerHeartbeat.Interval"/>, so it
    /// proves this worker claims jobs. One statement in the platform schema whatever the number of Tenants; about once an hour the rows
    /// of workers gone for a day are deleted. A failed stamp is logged with the pass and tried again at the next one.
    /// </summary>
    private async Task StampAsync(CancellationToken ct)
    {
        if (clock.GetUtcNow() - stampedAt < WorkerHeartbeat.Interval)
        {
            return;
        }

        stampedAt = clock.GetUtcNow();
        await using var scope = services.CreateAsyncScope();
        var heartbeat = scope.ServiceProvider.GetRequiredService<IWorkerHeartbeat>();
        await heartbeat.StampAsync(Worker, ct);
        if (stamps++ % 240 == 0)
        {
            await heartbeat.ForgetGoneAsync(ct);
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
