using LegalDesk.Platform.Jobs.Application;
using LegalDesk.Platform.Jobs.Contracts;
using LegalDesk.Platform.Jobs.Infrastructure;
using LegalDesk.Platform.Tenancy.Contracts;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace LegalDesk.Platform.Jobs;

/// <summary>
/// Registers the Jobs module: the Tenant's durable job queue (<c>worker_job</c>, <see cref="IJobQueue"/>) for the API and the worker,
/// and, in the worker only (<see cref="AddJobsWorker"/>), the runner that claims and runs the jobs (ADR-0047 §4, ADR-0048 §5).
/// </summary>
public static class JobsModule
{
    /// <summary>Module name, used for its migrations history table in each Tenant schema.</summary>
    public const string Name = "jobs";

    public static IServiceCollection AddJobsModule(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddTenantDbContext<JobsDbContext, OracleJobsDbContext>(Name);
        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton(configuration.GetSection(JobsOptions.Section).Get<JobsOptions>() ?? new JobsOptions());
        services.AddScoped<IJobQueue, JobQueue>();
        services.AddSingleton<JobRunner>();
        services.AddSingleton<PeriodicJobs>();
        // First of the periodic jobs (registration order), so a slow clean-up never makes the worker look gone.
        services.AddScoped<IPeriodicJob, WorkerHeartbeatJob>();
        services.AddScoped<IWorkerHeartbeat, WorkerHeartbeatReader>();
        return services;
    }

    /// <summary>The worker host's loop that runs the queued jobs of every Tenant.</summary>
    public static IServiceCollection AddJobsWorker(this IServiceCollection services) =>
        services.AddHostedService<JobWorker>();
}
