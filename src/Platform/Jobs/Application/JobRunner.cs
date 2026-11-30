using System.Collections.Concurrent;
using System.Diagnostics;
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
/// this worker (plus <see cref="JobsOptions.ReservedConcurrency"/> for light kinds) and at most <see cref="JobLimits.PerTenant"/> of a
/// kind per Tenant across workers.
/// <list type="bullet">
/// <item><b>Claim:</b> a conditional update (queued and due, or running with an expired lease → running with a new lease token),
/// counting affected rows; the same SQL on PostgreSQL and Oracle. Times are the database's, so workers' clocks don't matter.</item>
/// <item><b>Lease:</b> renewed every <see cref="JobsOptions.LeaseRenewal"/> by the run that holds its token. A renewal that fails is
/// tried again at each check; when the lease is about to expire without one, or another run holds it, the run is stopped (it can
/// no longer prove it is the only one).</item>
/// <item><b>Outcome:</b> success; a technical failure retried with backoff up to <see cref="JobLimits.MaxAttempts"/>;
/// <see cref="JobFailedException"/>, a timeout or a cancel end it for good (the handler's <see cref="IJobHandler.EndedAsync"/>
/// records it on the subject); a worker that stops puts its jobs back in the queue. Every write tests the run's lease token.</item>
/// </list>
/// Delivery is at least once: a run that did its work but died before recording it runs again, so handlers are idempotent.
/// </summary>
internal sealed partial class JobRunner(ITenantScopeFactory scopes, JobsOptions options, TimeProvider clock, ILogger<JobRunner> logger) : IDisposable
{
    private readonly string owner = Owner();
    private readonly SemaphoreSlim slots = new(options.WorkerConcurrency, options.WorkerConcurrency);
    private readonly SemaphoreSlim reserved = new(Math.Max(0, options.ReservedConcurrency), Math.Max(1, options.ReservedConcurrency));
    private readonly ConcurrentDictionary<Guid, Task> running = new();
    private int rotation;

    /// <summary>Jobs running in this worker now.</summary>
    public int Running => running.Count;

    /// <summary>Free general slots (tests check none leaks).</summary>
    public int FreeSlots => slots.CurrentCount;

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
        while (idle.Count < tenants.Count && AnySlotFree() && !stopping.IsCancellationRequested)
        {
            for (var i = 0; i < tenants.Count && AnySlotFree(); i++)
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

    private bool AnySlotFree() => slots.CurrentCount > 0 || reserved.CurrentCount > 0;

    /// <summary>A slot for a job of these limits: a light kind takes a reserved one first. Null when none is free.</summary>
    private SemaphoreSlim? TakeSlot(JobLimits limits)
    {
        if (limits.Light && reserved.Wait(0))
        {
            return reserved;
        }

        return slots.Wait(0) ? slots : null;
    }

    private async Task<bool> TryStartOneAsync(string tenant, CancellationToken stopping)
    {
        await using var scope = scopes.CreateTenantScope(tenant);
        var handlers = scope.ServiceProvider.GetServices<IJobHandler>().ToDictionary(h => h.Kind, StringComparer.Ordinal);
        if (handlers.Count == 0)
        {
            return false;
        }

        var db = scope.ServiceProvider.GetRequiredService<JobsDbContext>();
        var now = await DatabaseTime.NowAsync(db, stopping);
        // Light kinds are read on their own, so 20 due Exports never hide an e-mail from the reserved slots (or the reverse).
        var light = handlers.Values.Where(h => h.Limits.Light).Select(h => h.Kind).ToList();
        var heavy = handlers.Values.Where(h => !h.Limits.Light).Select(h => h.Kind).ToList();
        var candidates = new List<Job>();
        foreach (var kinds in new[] { light, heavy }.Where(k => k.Count > 0))
        {
            candidates.AddRange(await db.Jobs.AsNoTracking()
                .Where(j => kinds.Contains(j.Kind) && ((j.State == JobState.Queued && j.NextAttemptAt <= now) || (j.State == JobState.Running && j.LeaseExpiresAt < now)))
                .OrderBy(j => j.NextAttemptAt).ThenBy(j => j.Id)
                .Take(20)
                .ToListAsync(stopping));
        }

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
            var limits = handlers[candidate.Kind].Limits;
            if (busy.GetValueOrDefault(candidate.Kind) >= limits.PerTenant)
            {
                continue;
            }

            if (TakeSlot(limits) is not { } slot)
            {
                continue; // no slot for this kind; a light kind further down may still have one
            }

            var token = Guid.NewGuid();
            var handedOver = false;
            try
            {
                var claimed = await db.Jobs
                    .Where(j => j.Id == candidate.Id && ((j.State == JobState.Queued && j.NextAttemptAt <= now) || (j.State == JobState.Running && j.LeaseExpiresAt < now)))
                    .ExecuteUpdateAsync(s => s
                        .SetProperty(j => j.State, JobState.Running)
                        .SetProperty(j => j.LeaseOwner, owner)
                        .SetProperty(j => j.LeaseToken, token)
                        .SetProperty(j => j.LeaseExpiresAt, now + options.LeaseDuration)
                        .SetProperty(j => j.Attempts, j => j.Attempts + 1)
                        .SetProperty(j => j.StartedAt, now), stopping);
                if (claimed == 0)
                {
                    continue; // another worker took it
                }

                // The run is built from the row as read plus the claim's own changes: nothing more to read before it starts.
                var run = new ClaimedRun(candidate.Id, candidate.Kind, candidate.SubjectId, candidate.RequestedBy, candidate.Attempts + 1, candidate.CancelRequested, token, slot);
                var task = Task.Run(() => RunClaimedAsync(tenant, run, stopping), CancellationToken.None);
                handedOver = true;
                running[run.JobId] = task;
                _ = task.ContinueWith(_ => running.TryRemove(run.JobId, out var _), TaskScheduler.Default);
                return true;
            }
            catch (Exception e) when (!handedOver)
            {
                // The claim may or may not have been written: undo it if it was, so the job doesn't wait for the lease nor lose an attempt.
                await ReleaseClaimAsync(tenant, candidate.Id, token);
                if (e is not OperationCanceledException)
                {
                    LogClaimFailed(e, candidate.Kind, candidate.Id);
                }

                return false;
            }
            finally
            {
                if (!handedOver)
                {
                    slot.Release();
                }
            }
        }

        return false;
    }

    private async Task ReleaseClaimAsync(string tenant, Guid jobId, Guid token)
    {
        try
        {
            await using var scope = scopes.CreateTenantScope(tenant);
            await scope.ServiceProvider.GetRequiredService<JobsDbContext>().Jobs
                .Where(j => j.Id == jobId && j.State == JobState.Running && j.LeaseToken == token)
                .ExecuteUpdateAsync(s => s
                    .SetProperty(j => j.State, JobState.Queued).SetProperty(j => j.Attempts, j => j.Attempts - 1)
                    .SetProperty(j => j.LeaseOwner, (string?)null).SetProperty(j => j.LeaseToken, (Guid?)null)
                    .SetProperty(j => j.LeaseExpiresAt, (DateTimeOffset?)null));
        }
        catch (Exception e)
        {
            LogReleaseFailed(e, jobId); // the lease expires and another pass claims it again
        }
    }

    private async Task RunClaimedAsync(string tenant, ClaimedRun job, CancellationToken stopping)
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
            var watcher = WatchAsync(tenant, job, state, watch, endWatch.Token);
            Exception? error = null;
            try
            {
                await handler.RunAsync(new JobRun(job.JobId, job.SubjectId, job.Attempts, job.RequestedBy), linked.Token);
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
            LogRunnerError(e, job.Kind, job.JobId);
        }
        finally
        {
            job.Slot.Release();
        }
    }

    /// <summary>Only the run holding the lease may change the job.</summary>
    private static IQueryable<Job> Mine(JobsDbContext db, ClaimedRun job) =>
        db.Jobs.Where(j => j.Id == job.JobId && j.State == JobState.Running && j.LeaseToken == job.Token);

    private async Task FinishAsync(AsyncServiceScope scope, IJobHandler handler, ClaimedRun job, Exception? error, RunState state, bool timedOut, bool stopping)
    {
        if (state.LeaseLost)
        {
            return; // another run owns it now, or may: never write over it
        }

        var db = scope.ServiceProvider.GetRequiredService<JobsDbContext>();
        var now = await DatabaseTime.NowAsync(db, CancellationToken.None);
        var mine = Mine(db, job);
        if (error is null)
        {
            await mine.ExecuteUpdateAsync(s => s
                .SetProperty(j => j.State, JobState.Succeeded).SetProperty(j => j.FinishedAt, now).SetProperty(j => j.ErrorCode, (string?)null)
                .SetProperty(j => j.LeaseOwner, (string?)null).SetProperty(j => j.LeaseToken, (Guid?)null).SetProperty(j => j.LeaseExpiresAt, (DateTimeOffset?)null));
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
                .SetProperty(j => j.LeaseOwner, (string?)null).SetProperty(j => j.LeaseToken, (Guid?)null).SetProperty(j => j.LeaseExpiresAt, (DateTimeOffset?)null));
        }
        else if (error is JobFailedException failed)
        {
            await EndAsync(scope, handler, job, JobOutcome.Failed, failed.Code);
        }
        else if (job.Attempts < handler.Limits.MaxAttempts)
        {
            LogRetry(error, job.Kind, job.JobId, job.Attempts);
            var wait = options.Backoff.Count == 0 ? TimeSpan.Zero : options.Backoff[Math.Min(job.Attempts, options.Backoff.Count) - 1];
            await mine.ExecuteUpdateAsync(s => s
                .SetProperty(j => j.State, JobState.Queued).SetProperty(j => j.NextAttemptAt, now + wait).SetProperty(j => j.ErrorCode, "retrying")
                .SetProperty(j => j.LeaseOwner, (string?)null).SetProperty(j => j.LeaseToken, (Guid?)null).SetProperty(j => j.LeaseExpiresAt, (DateTimeOffset?)null));
        }
        else
        {
            LogFailed(error, job.Kind, job.JobId, job.Attempts);
            await EndAsync(scope, handler, job, JobOutcome.Failed, "failed");
        }
    }

    /// <summary>Ends the job for good and lets its handler record it on the subject.</summary>
    private async Task EndAsync(AsyncServiceScope scope, IJobHandler handler, ClaimedRun job, JobOutcome outcome, string code)
    {
        var db = scope.ServiceProvider.GetRequiredService<JobsDbContext>();
        var now = await DatabaseTime.NowAsync(db, CancellationToken.None);
        var ended = await Mine(db, job)
            .ExecuteUpdateAsync(s => s
                .SetProperty(j => j.State, outcome == JobOutcome.Canceled ? JobState.Canceled : JobState.Failed)
                .SetProperty(j => j.FinishedAt, now).SetProperty(j => j.ErrorCode, code)
                .SetProperty(j => j.LeaseOwner, (string?)null).SetProperty(j => j.LeaseToken, (Guid?)null).SetProperty(j => j.LeaseExpiresAt, (DateTimeOffset?)null));
        if (ended == 1)
        {
            await handler.EndedAsync(new JobEnd(job.JobId, job.SubjectId, outcome, code), CancellationToken.None);
        }
    }

    /// <summary>
    /// Renews the lease and watches for a cancel request until the run ends. A failed renewal is tried again at each check; the run
    /// is stopped as lease lost when another run holds the token, or when the last successful renewal is about to run out.
    /// </summary>
    private async Task WatchAsync(string tenant, ClaimedRun job, RunState state, CancellationTokenSource stop, CancellationToken end)
    {
        var sinceRenewal = Stopwatch.StartNew(); // the claim was a renewal
        // Stop before the lease runs out: two checks of margin, so no other worker can claim it while this run still works.
        var giveUpAfter = options.LeaseDuration - (2 * options.CancelCheck);
        while (!end.IsCancellationRequested)
        {
            try
            {
                await Task.Delay(options.CancelCheck, clock, end);
            }
            catch (OperationCanceledException)
            {
                return; // the run ended
            }

            try
            {
                await using var scope = scopes.CreateTenantScope(tenant);
                var db = scope.ServiceProvider.GetRequiredService<JobsDbContext>();
                if (sinceRenewal.Elapsed >= options.LeaseRenewal) // until it succeeds, at every check
                {
                    var now = await DatabaseTime.NowAsync(db, end);
                    var renewed = await Mine(db, job).ExecuteUpdateAsync(s => s.SetProperty(j => j.LeaseExpiresAt, now + options.LeaseDuration), end);
                    if (renewed == 0)
                    {
                        await LoseAsync(state, stop);
                        return;
                    }

                    sinceRenewal.Restart();
                }

                if (await db.Jobs.AsNoTracking().AnyAsync(j => j.Id == job.JobId && j.CancelRequested, end))
                {
                    state.CancelRequested = true;
                    await stop.CancelAsync();
                    return;
                }
            }
            catch (OperationCanceledException) when (end.IsCancellationRequested)
            {
                return;
            }
            catch (Exception e)
            {
                LogWatchError(e, job.JobId);
                if (sinceRenewal.Elapsed >= giveUpAfter)
                {
                    await LoseAsync(state, stop); // can't keep the lease: another worker may claim the job, so this run stops
                    return;
                }
            }
        }
    }

    private static async Task LoseAsync(RunState state, CancellationTokenSource stop)
    {
        state.LeaseLost = true;
        await stop.CancelAsync();
    }

    public void Dispose()
    {
        slots.Dispose();
        reserved.Dispose();
    }

    /// <summary>This worker's name on the leases it holds, for diagnostics: host, process and a random part.</summary>
    private static string Owner()
    {
        var name = $"{Environment.MachineName}:{Environment.ProcessId}:{Guid.NewGuid():N}";
        return name.Length > 200 ? name[^200..] : name;
    }

    private sealed record ClaimedRun(
        Guid JobId, string Kind, Guid SubjectId, string RequestedBy, int Attempts, bool CancelRequested, Guid Token, SemaphoreSlim Slot);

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

    [LoggerMessage(Level = LogLevel.Warning, Message = "Could not claim job {Kind} {JobId}")]
    private partial void LogClaimFailed(Exception error, string kind, Guid jobId);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Could not give back the claim of job {JobId}")]
    private partial void LogReleaseFailed(Exception error, Guid jobId);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Could not renew the lease of job {JobId}; trying again")]
    private partial void LogWatchError(Exception error, Guid jobId);
}
