using System.Collections.Concurrent;
using LegalDesk.Platform.Jobs.Contracts;
using LegalDesk.Platform.Tenancy.Contracts;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace LegalDesk.Platform.Jobs.Application;

/// <summary>
/// Runs each <see cref="IPeriodicJob"/> for each Tenant once per its interval. Each pass starts with the next Tenant (round-robin),
/// so with time-bounded jobs (the outbox dispatcher) no Tenant always waits behind the same others.
/// </summary>
internal sealed partial class PeriodicJobs(ITenantScopeFactory scopes, TimeProvider clock, ILogger<PeriodicJobs> logger)
{
    private readonly ConcurrentDictionary<(string Tenant, string Job), DateTimeOffset> lastRun = new();
    private int pass;

    public async Task RunDueAsync(IReadOnlyList<string> tenants, CancellationToken stopping)
    {
        var start = tenants.Count == 0 ? 0 : (int)((uint)Interlocked.Increment(ref pass) % (uint)tenants.Count);
        foreach (var tenant in tenants.Skip(start).Concat(tenants.Take(start)))
        {
            await using var scope = scopes.CreateTenantScope(tenant);
            foreach (var job in scope.ServiceProvider.GetServices<IPeriodicJob>())
            {
                var now = clock.GetUtcNow();
                if (lastRun.TryGetValue((tenant, job.Name), out var last) && now - last < job.Interval)
                {
                    continue;
                }

                lastRun[(tenant, job.Name)] = now;
                try
                {
                    await job.RunAsync(stopping);
                }
                catch (Exception e) when (e is not OperationCanceledException || !stopping.IsCancellationRequested)
                {
                    LogFailed(e, job.Name, tenant);
                }
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Periodic job {Job} failed for Tenant {Tenant}")]
    private partial void LogFailed(Exception error, string job, string tenant);
}
