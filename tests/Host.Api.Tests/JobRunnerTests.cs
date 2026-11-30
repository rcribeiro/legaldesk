using System.Collections.Concurrent;
using LegalDesk.Platform.Jobs.Application;
using LegalDesk.Platform.Jobs.Contracts;
using LegalDesk.Platform.Jobs.Domain;
using LegalDesk.Platform.Jobs.Infrastructure;
using LegalDesk.Platform.Tenancy;
using LegalDesk.Platform.Tenancy.Application;
using LegalDesk.TestSupport;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace LegalDesk.Host.Api.Tests;

/// <summary>The worker's lease-based job runner (ADR-0047 §4-5, ADR-0048 §5-6), driven pass by pass. Synthetic jobs only.</summary>
public sealed class JobRunnerTests(DatabaseFixture database)
{
    [Fact]
    public async Task A_queued_job_runs_once_and_succeeds()
    {
        await using var s = await StartAsync("jobs_run");
        var ct = TestContext.Current.CancellationToken;
        var subject = Guid.NewGuid();
        var id = await s.EnqueueAsync(subject, (_, _) => Task.CompletedTask);

        Assert.Equal(1, await s.PassAsync());
        Assert.Equal(0, await s.PassAsync()); // nothing left

        var job = await s.JobAsync(id);
        Assert.Equal(JobState.Succeeded, job.State);
        Assert.Equal(1, job.Attempts);
        Assert.Null(job.LeaseOwner);
        Assert.Equal(1, TestJob.Runs.GetValueOrDefault(subject));
        Assert.Equal(0, s.Runner.Running);
        Assert.Equal(TestJob.Options.WorkerConcurrency, s.Runner.FreeSlots); // every slot back
    }

    [Fact]
    public async Task A_run_that_lost_its_lease_stops_and_never_writes_over_the_run_that_took_it()
    {
        await using var s = await StartAsync("jobs_lease_lost");
        var ct = TestContext.Current.CancellationToken;
        var subject = Guid.NewGuid();
        var started = new TaskCompletionSource();
        var id = await s.EnqueueAsync(subject, async (_, token) =>
        {
            started.TrySetResult();
            await Task.Delay(TimeSpan.FromMinutes(5), token);
        });

        await s.StartOnlyAsync();
        await started.Task.WaitAsync(TimeSpan.FromSeconds(30), ct);
        var other = Guid.NewGuid();
        await using (var scope = s.Factory.Services.CreateTenantScope(s.Tenant))
        {
            // Another worker claimed it (its lease had expired): a new token.
            await scope.ServiceProvider.GetRequiredService<JobsDbContext>().Jobs.Where(j => j.Id == id)
                .ExecuteUpdateAsync(u => u.SetProperty(j => j.LeaseToken, other).SetProperty(j => j.LeaseOwner, "other-worker"), ct);
        }

        await s.Runner.DrainAsync().WaitAsync(TimeSpan.FromSeconds(30), ct); // the renewal finds another token and stops the run
        var job = await s.JobAsync(id);
        Assert.Equal(JobState.Running, job.State);
        Assert.Equal(other, job.LeaseToken);
        Assert.False(TestJob.Ends.ContainsKey(subject));
        Assert.Equal(TestJob.Options.WorkerConcurrency, s.Runner.FreeSlots);
    }

    [Fact]
    public async Task A_technical_failure_is_retried_and_a_lasting_one_fails_and_tells_the_handler()
    {
        await using var s = await StartAsync("jobs_retry");
        var flaky = Guid.NewGuid();
        var broken = Guid.NewGuid();
        var flakyJob = await s.EnqueueAsync(flaky, (run, _) => run.Attempt < 2 ? throw new TimeoutException("synthetic") : Task.CompletedTask);
        var brokenJob = await s.EnqueueAsync(broken, (_, _) => throw new InvalidOperationException("synthetic"));

        for (var i = 0; i < 4; i++)
        {
            await s.PassAsync();
        }

        Assert.Equal(JobState.Succeeded, (await s.JobAsync(flakyJob)).State);
        var failed = await s.JobAsync(brokenJob);
        Assert.Equal(JobState.Failed, failed.State);
        Assert.Equal(TestJob.Limit.MaxAttempts, failed.Attempts);
        Assert.Equal("failed", failed.ErrorCode);
        Assert.Equal((JobOutcome.Failed, "failed"), TestJob.Ends[broken]);
        Assert.False(TestJob.Ends.ContainsKey(flaky));
    }

    [Fact]
    public async Task A_permanent_failure_and_a_timeout_end_the_job_without_retrying()
    {
        await using var s = await StartAsync("jobs_permanent");
        var lost = Guid.NewGuid();
        var slow = Guid.NewGuid();
        var lostJob = await s.EnqueueAsync(lost, (_, _) => throw new JobFailedException("permission-lost"));
        var slowJob = await s.EnqueueAsync(slow, (_, ct) => Task.Delay(TimeSpan.FromMinutes(5), ct), kind: ShortTestJob.ShortKind);

        await s.PassAsync();

        Assert.Equal(("permission-lost", 1), ((await s.JobAsync(lostJob)).ErrorCode, (await s.JobAsync(lostJob)).Attempts));
        Assert.Equal((JobOutcome.Failed, "permission-lost"), TestJob.Ends[lost]);
        Assert.Equal(JobState.Failed, (await s.JobAsync(slowJob)).State);
        Assert.Equal((JobOutcome.TimedOut, "timeout"), TestJob.Ends[slow]);
    }

    [Fact]
    public async Task A_queued_job_is_canceled_at_once_and_a_running_one_stops_at_its_next_check()
    {
        await using var s = await StartAsync("jobs_cancel");
        var ct = TestContext.Current.CancellationToken;
        var queued = Guid.NewGuid();
        var running = Guid.NewGuid();
        var started = new TaskCompletionSource();
        var runningJob = await s.EnqueueAsync(running, async (_, token) =>
        {
            started.TrySetResult();
            await Task.Delay(TimeSpan.FromMinutes(5), token);
        });

        await s.StartOnlyAsync();
        await started.Task.WaitAsync(TimeSpan.FromSeconds(30), ct);
        var queuedJob = await s.EnqueueAsync(queued, (_, _) => Task.CompletedTask);
        await using (var scope = s.Factory.Services.CreateTenantScope(s.Tenant))
        {
            var queue = scope.ServiceProvider.GetRequiredService<IJobQueue>();
            Assert.Equal(JobCancel.Canceled, await queue.CancelAsync(queuedJob, ct));
            Assert.Equal(JobCancel.Requested, await queue.CancelAsync(runningJob, ct));
            Assert.Equal(JobCancel.Ended, await queue.CancelAsync(queuedJob, ct));
        }

        await s.Runner.DrainAsync().WaitAsync(TimeSpan.FromSeconds(30), ct);
        Assert.Equal(JobState.Canceled, (await s.JobAsync(runningJob)).State);
        Assert.Equal((JobOutcome.Canceled, "canceled"), TestJob.Ends[running]);
        Assert.Equal(JobState.Canceled, (await s.JobAsync(queuedJob)).State);
        Assert.False(TestJob.Runs.ContainsKey(queued));
    }

    [Fact]
    public async Task At_most_the_kinds_per_Tenant_limit_run_at_once_and_other_Tenants_are_not_held_up()
    {
        await using var s = await StartAsync("jobs_cap_a", "jobs_cap_b");
        var ct = TestContext.Current.CancellationToken;
        var release = new TaskCompletionSource();
        var a = Enumerable.Range(0, 3).Select(_ => Guid.NewGuid()).ToList();
        foreach (var subject in a)
        {
            await s.EnqueueAsync(subject, (_, token) => release.Task.WaitAsync(token));
        }

        var other = Guid.NewGuid();
        await s.EnqueueAsync(other, (_, _) => Task.CompletedTask, tenant: "jobs_cap_b");

        Assert.Equal(TestJob.Limit.PerTenant + 1, await s.StartOnlyAsync()); // two of A's three, and B's
        Assert.Equal(0, await s.StartOnlyAsync()); // A is at its limit
        release.SetResult();
        await s.Runner.DrainAsync().WaitAsync(TimeSpan.FromSeconds(30), ct);
        Assert.Equal(1, await s.PassAsync()); // the third starts when one ended
        Assert.True(a.All(TestJob.Runs.ContainsKey));
        Assert.True(TestJob.Runs.ContainsKey(other));
    }

    [Fact]
    public async Task A_job_whose_worker_died_is_claimed_again_when_its_lease_expires()
    {
        await using var s = await StartAsync("jobs_lease");
        var ct = TestContext.Current.CancellationToken;
        var subject = Guid.NewGuid();
        var id = await s.EnqueueAsync(subject, (_, _) => Task.CompletedTask);
        await using (var scope = s.Factory.Services.CreateTenantScope(s.Tenant))
        {
            // A worker claimed it and died: running, with a lease that expired.
            var db = scope.ServiceProvider.GetRequiredService<JobsDbContext>();
            var past = DateTimeOffset.UtcNow.AddMinutes(-5);
            await db.Jobs.Where(j => j.Id == id).ExecuteUpdateAsync(u => u
                .SetProperty(j => j.State, JobState.Running).SetProperty(j => j.LeaseOwner, "dead-worker")
                .SetProperty(j => j.LeaseExpiresAt, past).SetProperty(j => j.Attempts, 1), ct);
        }

        Assert.Equal(1, await s.PassAsync());
        var job = await s.JobAsync(id);
        Assert.Equal(JobState.Succeeded, job.State);
        Assert.Equal(2, job.Attempts);
    }

    [Fact]
    public async Task A_light_job_runs_in_a_reserved_slot_while_long_jobs_fill_the_worker_and_crowd_the_queue()
    {
        var options = new JobsOptions
        {
            WorkerConcurrency = 1,
            ReservedConcurrency = 1,
            Backoff = TestJob.Options.Backoff,
            CancelCheck = TestJob.Options.CancelCheck,
            LeaseRenewal = TestJob.Options.LeaseRenewal,
            LeaseDuration = TestJob.Options.LeaseDuration,
        };
        await using var s = await StartAsync(options, "jobs_reserved");
        var ct = TestContext.Current.CancellationToken;
        var release = new TaskCompletionSource();
        for (var i = 0; i < 25; i++)
        {
            await s.EnqueueAsync(Guid.NewGuid(), (_, token) => release.Task.WaitAsync(token)); // 25 long jobs, queued first
        }

        var light = Guid.NewGuid();
        var ran = new TaskCompletionSource();
        await s.EnqueueAsync(light, (_, _) =>
        {
            ran.TrySetResult();
            return Task.CompletedTask;
        }, kind: LightTestJob.LightKind);

        Assert.Equal(2, await s.StartOnlyAsync()); // one long job fills the only general slot; the e-mail-like job gets the reserved one
        await ran.Task.WaitAsync(TimeSpan.FromSeconds(30), ct);
        release.SetResult();
        await s.Runner.DrainAsync().WaitAsync(TimeSpan.FromSeconds(30), ct);
    }

    internal sealed record Setup(ApiFactory Base, Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<Program> Factory, string Tenant) : IAsyncDisposable
    {
        public JobRunner Runner => Factory.Services.GetRequiredService<JobRunner>();

        public async Task<Guid> EnqueueAsync(Guid subject, Func<JobRun, CancellationToken, Task> behaviour, string? tenant = null, string kind = TestJob.KindName)
        {
            TestJob.Behaviours[subject] = behaviour;
            await using var scope = Factory.Services.CreateTenantScope(tenant ?? Tenant);
            return await scope.ServiceProvider.GetRequiredService<IJobQueue>().EnqueueAsync(kind, subject, "ana.admin", TestContext.Current.CancellationToken);
        }

        /// <summary>Starts what is due and waits for it to end.</summary>
        public async Task<int> PassAsync()
        {
            var started = await StartOnlyAsync();
            await Runner.DrainAsync().WaitAsync(TimeSpan.FromSeconds(60), TestContext.Current.CancellationToken);
            return started;
        }

        public Task<int> StartOnlyAsync() => Runner.StartDueAsync(Tenants, TestContext.Current.CancellationToken);

        public IReadOnlyList<string> Tenants { get; init; } = [Tenant];

        public async Task<Job> JobAsync(Guid id)
        {
            await using var scope = Factory.Services.CreateTenantScope(Tenant);
            var db = scope.ServiceProvider.GetRequiredService<JobsDbContext>();
            var job = await db.Jobs.AsNoTracking().FirstOrDefaultAsync(j => j.Id == id, TestContext.Current.CancellationToken);
            if (job is null)
            {
                // A job of the other Tenant.
                await using var other = Factory.Services.CreateTenantScope(Tenants[^1]);
                job = await other.ServiceProvider.GetRequiredService<JobsDbContext>().Jobs.AsNoTracking().FirstAsync(j => j.Id == id, TestContext.Current.CancellationToken);
            }

            return job;
        }

        public async ValueTask DisposeAsync()
        {
            await Factory.DisposeAsync();
            await Base.DisposeAsync();
        }
    }

    private Task<Setup> StartAsync(params string[] tenants) => StartAsync(TestJob.Options, tenants);

    private async Task<Setup> StartAsync(JobsOptions options, params string[] tenants)
    {
        var baseFactory = new ApiFactory(database);
        var factory = baseFactory.WithWebHostBuilder(b => b.ConfigureTestServices(services =>
        {
            services.AddJobHandler<TestJob>();
            services.AddJobHandler<ShortTestJob>();
            services.AddJobHandler<LightTestJob>();
            services.AddSingleton(options);
        }));
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            foreach (var tenant in tenants)
            {
                await scope.ServiceProvider.GetRequiredService<TenantProvisioner>().ProvisionAsync(tenant, "Synthetic Firm " + tenant, TestContext.Current.CancellationToken);
            }
        }

        return new Setup(baseFactory, factory, tenants[0]) { Tenants = tenants };
    }
}

/// <summary>A job kind for tests: each subject's behaviour is set by the test that queued it.</summary>
internal class TestJob : IJobHandler
{
    public const string KindName = "test-job";

    public static readonly JobLimits Limit = new(PerTenant: 2, Timeout: TimeSpan.FromMinutes(5), MaxAttempts: 3);

    /// <summary>Short waits, so a test runs in seconds: no backoff, cancel checks and lease renewals every few hundred ms.</summary>
    public static readonly JobsOptions Options = new()
    {
        Backoff = [TimeSpan.Zero, TimeSpan.Zero, TimeSpan.Zero],
        CancelCheck = TimeSpan.FromMilliseconds(100),
        LeaseRenewal = TimeSpan.FromMilliseconds(300),
        LeaseDuration = TimeSpan.FromSeconds(30),
    };

    public static readonly ConcurrentDictionary<Guid, Func<JobRun, CancellationToken, Task>> Behaviours = new();
    public static readonly ConcurrentDictionary<Guid, int> Runs = new();
    public static readonly ConcurrentDictionary<Guid, (JobOutcome, string)> Ends = new();

    public virtual string Kind => KindName;

    public virtual JobLimits Limits => Limit;

    public Task RunAsync(JobRun run, CancellationToken cancellationToken)
    {
        Runs.AddOrUpdate(run.SubjectId, 1, (_, n) => n + 1);
        return Behaviours[run.SubjectId](run, cancellationToken);
    }

    public Task EndedAsync(JobEnd end, CancellationToken cancellationToken)
    {
        Ends[end.SubjectId] = (end.Outcome, end.ErrorCode);
        return Task.CompletedTask;
    }
}

/// <summary>The same, with a run limited to 300 ms.</summary>
internal sealed class ShortTestJob : TestJob
{
    public const string ShortKind = "test-job-short";

    public override string Kind => ShortKind;

    public override JobLimits Limits { get; } = new(PerTenant: 2, Timeout: TimeSpan.FromMilliseconds(300), MaxAttempts: 3);
}

/// <summary>A light kind (like notification e-mails): it may use the worker's reserved slots.</summary>
internal sealed class LightTestJob : TestJob
{
    public const string LightKind = "test-job-light";

    public override string Kind => LightKind;

    public override JobLimits Limits { get; } = new(PerTenant: 4, Timeout: TimeSpan.FromMinutes(1), MaxAttempts: 3, Light: true);
}
