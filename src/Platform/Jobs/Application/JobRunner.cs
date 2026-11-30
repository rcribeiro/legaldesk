using System.Collections.Concurrent;
using LegalDesk.Platform.Jobs.Contracts;
using LegalDesk.Platform.Jobs.Domain;
using LegalDesk.Platform.Jobs.Infrastructure;
using LegalDesk.Platform.Tenancy.Contracts;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace LegalDesk.Platform.Jobs.Application;

/// <summary>
/// The worker's lease-based job runner (ADR-0047 §4, ADR-0048 §5-6). Each pass visits the Tenants round-robin, starting one job per
/// Tenant per round, so one firm's queue never starves another's; at most <see cref="JobsOptions.WorkerConcurrency"/> jobs run in
/// this worker and at most <see cref="JobLimits.PerTenant"/> of a kind per Tenant across workers.
/// <list type="bullet">
/// <item><b>Claim:</b> a conditional update (queued and due, or running with an expired lease → running with this worker's lease),
/// counting affected rows; the same SQL on PostgreSQL and Oracle.</item>
/// <item><b>Lease:</b> renewed every <see cref="JobsOptions.LeaseRenewal"/>; a renewal that finds another owner stops the run.</item>
/// <item><b>Outcome:</b> success; a technical failure retried with backoff up to <see cref="JobLimits.MaxAttempts"/>;
/// <see cref="JobFailedException"/>, a timeout or a cancel end it for good (the handler's <see cref="IJobHandler.EndedAsync"/>
/// records it on the subject); a worker that stops puts its jobs back in the queue.</item>
/// </list>
/// </summary>
internal sealed partial class JobRunner(ITenantScopeFactory scopes, JobsOptions options, TimeProvider clock, ILogger<JobRunner> logger) : IDisposable
{
    private readonly string owner = Owner();
    private readonly SemaphoreSlim slots = new(options.WorkerConcurrency, options.WorkerConcurrency);
    private readonly ConcurrentDictionary<Guid, Task> running = new();
    private int rotation;

    /// <summary>Jobs running in this worker now.</summary>
    public int Running => running.Count;

    /// <summary>
    /// Claims and starts due jobs of <paramref name="tenants"/> while this worker has free slots. Returns how many it started; they
    /// run in the background (<see cref="DrainAsync"/> waits for them).
    /// </summary>
    public async Task<int> StartDueAsync(IReadOnlyList<string> tenants, CancellationToken stopping)
    {
        if (tenants.Count == 0)
        {
            return 0;
        }

        var started = 0;
        var idle = new HashSet<string>(StringComparer.Ordinal);
        var first = (int)((uint)Interlocked.Increment(ref rotation) % (uint)tenants.Count);
        while (idle.Count < tenants.Count && slots.CurrentCount > 0 && !stopping.IsCancellationRequested)
        {
            for (var i = 0; i < tenants.Count && slots.CurrentCount > 0; i++)
            {
                var tenant = tenants[(first + i) % tenants.Count];
                if (idle.Contains(tenant))
                {
                    continue;
                }

                if (await TryStartOneAsync(tenant, stopping))
                {
                    started++;
                }
                else
                {
                    idle.Add(tenant);
                }
            }
        }

        return started;
    }

    /// <summary>Waits until every job this worker started has ended (or was put back in the queue).</summary>
    public Task DrainAsync() => Task.WhenAll(running.Values);

    private async Task<bool> TryStartOneAsync(string tenant, CancellationToken stopping)
    {
        await using var scope = scopes.CreateTenantScope(tenant);
        var handlers = scope.ServiceProvider.GetServices<IJobHandler>().ToDictionary(h => h.Kind, StringComparer.Ordinal);
        if (handlers.Count == 0)
        {
            return false;
        }

        var db = scope.ServiceProvider.GetRequiredService<JobsDbContext>();
        var now = clock.GetUtcNow();
        var kinds = handlers.Keys.ToList();
        var candidates = await db.Jobs.AsNoTracking()
            .Where(j => kinds.Contains(j.Kind) && ((j.State == JobState.Queued && j.NextAttemptAt <= now) || (j.State == JobState.Running && j.LeaseExpiresAt < now)))
            .OrderBy(j => j.NextAttemptAt).ThenBy(j => j.Id)
            .Select(j => new { j.Id, j.Kind })
            .Take(20)
            .ToListAsync(stopping);
        if (candidates.Count == 0)
        {
            return false;
        }

        var busy = await db.Jobs.AsNoTracking()
            .Where(j => j.State == JobState.Running && j.LeaseExpiresAt >= now)
            .GroupBy(j => j.Kind).Select(g => new { g.Key, Count = g.Count() })
            .ToDictionaryAsync(g => g.Key, g => g.Count, StringComparer.Ordinal, stopping);
        foreach (var candidate in candidates)
        {
            var handler = handlers[candidate.Kind];
            if (busy.GetValueOrDefault(candidate.Kind) >= handler.Limits.PerTenant)
            {
                continue;
            }

            if (!slots.Wait(0))
            {
                return false;
            }

            var claimed = await db.Jobs
                .Where(j => j.Id == candidate.Id && ((j.State == JobState.Queued && j.NextAttemptAt <= now) || (j.State == JobState.Running && j.LeaseExpiresAt < now)))
                .ExecuteUpdateAsync(s => s
                    .SetProperty(j => j.State, JobState.Running)
                    .SetProperty(j => j.LeaseOwner, owner)
                    .SetProperty(j => j.LeaseExpiresAt, now + options.LeaseDuration)
                    .SetProperty(j => j.Attempts, j => j.Attempts + 1)
                    .SetProperty(j => j.StartedAt, now), stopping);
            if (claimed == 0)
            {
                slots.Release(); // another worker took it
                continue;
            }

            var job = await db.Jobs.AsNoTracking().FirstAsync(j => j.Id == candidate.Id, stopping);
            var task = Task.Run(() => RunClaimedAsync(tenant, job, stopping), CancellationToken.None);
            running[job.Id] = task;
            _ = task.ContinueWith(t => running.TryRemove(job.Id, out _), TaskScheduler.Default);
            return true;
        }

        return false;
    }

    private async Task RunClaimedAsync(string tenant, Job job, CancellationToken stopping)
    {
        try
        {
            await using var scope = scopes.CreateTenantScope(tenant);
            var handler = scope.ServiceProvider.GetServices<IJobHandler>().First(h => h.Kind == job.Kind);
            if (job.Attempts > handler.Limits.MaxAttempts)
            {
                // Its worker died while running it, more often than it may be retried.
                await EndAsync(scope, handler, job, JobOutcome.Failed, "too-many-attempts");
                return;
            }

            if (job.CancelRequested)
            {
                await EndAsync(scope, handler, job, JobOutcome.Canceled, "canceled");
                return;
            }

            using var watch = new CancellationTokenSource();
            using var timeout = new CancellationTokenSource(handler.Limits.Timeout, clock);
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(stopping, watch.Token, timeout.Token);
            var state = new RunState();
            using var endWatch = new CancellationTokenSource();
            var watcher = WatchAsync(tenant, job.Id, state, watch, endWatch.Token);
            Exception? error = null;
            try
            {
                await handler.RunAsync(new JobRun(job.Id, job.SubjectId, job.Attempts, job.RequestedBy), linked.Token);
            }
            catch (Exception e)
            {
                error = e;
            }
            finally
            {
                await endWatch.CancelAsync();
                await watcher;
            }

            await FinishAsync(scope, handler, job, error, state, timeout.IsCancellationRequested, stopping.IsCancellationRequested);
        }
        catch (Exception e)
        {
            LogRunnerError(e, job.Kind, job.Id);
        }
        finally
        {
            slots.Release();
        }
    }

    private async Task FinishAsync(AsyncServiceScope scope, IJobHandler handler, Job job, Exception? error, RunState state, bool timedOut, bool stopping)
    {
        var db = scope.ServiceProvider.GetRequiredService<JobsDbContext>();
        var now = clock.GetUtcNow();
        var mine = db.Jobs.Where(j => j.Id == job.Id && j.State == JobState.Running && j.LeaseOwner == owner);
        if (state.LeaseLost)
        {
            return; // another worker owns it now
        }

        if (error is null)
        {
            await mine.ExecuteUpdateAsync(s => s
                .SetProperty(j => j.State, JobState.Succeeded).SetProperty(j => j.FinishedAt, now).SetProperty(j => j.ErrorCode, (string?)null)
                .SetProperty(j => j.LeaseOwner, (string?)null).SetProperty(j => j.LeaseExpiresAt, (DateTimeOffset?)null));
            return;
        }

        if (error is OperationCanceledException && state.CancelRequested)
        {
            await EndAsync(scope, handler, job, JobOutcome.Canceled, "canceled");
        }
        else if (error is OperationCanceledException && timedOut)
        {
            await EndAsync(scope, handler, job, JobOutcome.TimedOut, "timeout");
        }
        else if (error is OperationCanceledException && stopping)
        {
            // The worker is stopping: the job goes back to the queue and runs again from the start; this run doesn't count.
            await mine.ExecuteUpdateAsync(s => s
                .SetProperty(j => j.State, JobState.Queued).SetProperty(j => j.NextAttemptAt, now).SetProperty(j => j.Attempts, j => j.Attempts - 1)
                .SetProperty(j => j.LeaseOwner, (string?)null).SetProperty(j => j.LeaseExpiresAt, (DateTimeOffset?)null));
        }
        else if (error is JobFailedException failed)
        {
            await EndAsync(scope, handler, job, JobOutcome.Failed, failed.Code);
        }
        else if (job.Attempts < handler.Limits.MaxAttempts)
        {
            LogRetry(error, job.Kind, job.Id, job.Attempts);
            var wait = options.Backoff.Count == 0 ? TimeSpan.Zero : options.Backoff[Math.Min(job.Attempts, options.Backoff.Count) - 1];
            await mine.ExecuteUpdateAsync(s => s
                .SetProperty(j => j.State, JobState.Queued).SetProperty(j => j.NextAttemptAt, now + wait).SetProperty(j => j.ErrorCode, "retrying")
                .SetProperty(j => j.LeaseOwner, (string?)null).SetProperty(j => j.LeaseExpiresAt, (DateTimeOffset?)null));
        }
        else
        {
            LogFailed(error, job.Kind, job.Id, job.Attempts);
            await EndAsync(scope, handler, job, JobOutcome.Failed, "failed");
        }
    }

    /// <summary>Ends the job for good and lets its handler record it on the subject.</summary>
    private async Task EndAsync(AsyncServiceScope scope, IJobHandler handler, Job job, JobOutcome outcome, string code)
    {
        var db = scope.ServiceProvider.GetRequiredService<JobsDbContext>();
        var now = clock.GetUtcNow();
        var ended = await db.Jobs.Where(j => j.Id == job.Id && j.State == JobState.Running && j.LeaseOwner == owner)
            .ExecuteUpdateAsync(s => s
                .SetProperty(j => j.State, outcome == JobOutcome.Canceled ? JobState.Canceled : JobState.Failed)
                .SetProperty(j => j.FinishedAt, now).SetProperty(j => j.ErrorCode, code)
                .SetProperty(j => j.LeaseOwner, (string?)null).SetProperty(j => j.LeaseExpiresAt, (DateTimeOffset?)null));
        if (ended == 1)
        {
            await handler.EndedAsync(new JobEnd(job.Id, job.SubjectId, outcome, code), CancellationToken.None);
        }
    }

    /// <summary>Renews the lease and watches for a cancel request until the run ends; stops the run when either says so.</summary>
    private async Task WatchAsync(string tenant, Guid jobId, RunState state, CancellationTokenSource stop, CancellationToken end)
    {
        var lastRenewal = clock.GetUtcNow();
        try
        {
            while (!end.IsCancellationRequested)
            {
                await Task.Delay(options.CancelCheck, clock, end);
                await using var scope = scopes.CreateTenantScope(tenant);
                var db = scope.ServiceProvider.GetRequiredService<JobsDbContext>();
                var now = clock.GetUtcNow();
                if (now - lastRenewal >= options.LeaseRenewal)
                {
                    var renewed = await db.Jobs.Where(j => j.Id == jobId && j.State == JobState.Running && j.LeaseOwner == owner)
                        .ExecuteUpdateAsync(s => s.SetProperty(j => j.LeaseExpiresAt, now + options.LeaseDuration), end);
                    lastRenewal = now;
                    if (renewed == 0)
                    {
                        state.LeaseLost = true;
                        await stop.CancelAsync();
                        return;
                    }
                }

                if (await db.Jobs.AsNoTracking().AnyAsync(j => j.Id == jobId && j.CancelRequested, end))
                {
                    state.CancelRequested = true;
                    await stop.CancelAsync();
                    return;
                }
            }
        }
        catch (OperationCanceledException) when (end.IsCancellationRequested)
        {
            // The run ended.
        }
        catch (Exception e)
        {
            LogWatchError(e, jobId); // a database hiccup: the lease may expire and another worker run the job again
        }
    }

    public void Dispose() => slots.Dispose();

    /// <summary>This worker's name on the leases it holds: host, process and a random part (a restarted process is a new owner).</summary>
    private static string Owner()
    {
        var name = $"{Environment.MachineName}:{Environment.ProcessId}:{Guid.NewGuid():N}";
        return name.Length > 200 ? name[^200..] : name;
    }

    private sealed class RunState
    {
        public volatile bool CancelRequested;
        public volatile bool LeaseLost;
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Job {Kind} {JobId} failed on attempt {Attempt}; it will be retried")]
    private partial void LogRetry(Exception error, string kind, Guid jobId, int attempt);

    [LoggerMessage(Level = LogLevel.Error, Message = "Job {Kind} {JobId} failed after {Attempt} attempts")]
    private partial void LogFailed(Exception error, string kind, Guid jobId, int attempt);

    [LoggerMessage(Level = LogLevel.Error, Message = "The job runner failed while running {Kind} {JobId}")]
    private partial void LogRunnerError(Exception error, string kind, Guid jobId);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Could not renew the lease of job {JobId}")]
    private partial void LogWatchError(Exception error, Guid jobId);
}
