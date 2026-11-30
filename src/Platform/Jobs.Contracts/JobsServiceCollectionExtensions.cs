using Microsoft.Extensions.DependencyInjection;

namespace LegalDesk.Platform.Jobs.Contracts;

public static class JobsServiceCollectionExtensions
{
    /// <summary>Registers the handler of a job kind (scoped: one instance per run, acting for the job's Tenant).</summary>
    public static IServiceCollection AddJobHandler<THandler>(this IServiceCollection services)
        where THandler : class, IJobHandler =>
        services.AddScoped<IJobHandler, THandler>();

    /// <summary>Registers work the worker runs for every Tenant at an interval.</summary>
    public static IServiceCollection AddPeriodicJob<TJob>(this IServiceCollection services)
        where TJob : class, IPeriodicJob =>
        services.AddScoped<IPeriodicJob, TJob>();
}
