using LegalDesk.Platform.Configuration.Contracts;
using LegalDesk.Platform.Exports.Api;
using LegalDesk.Platform.Exports.Application;
using LegalDesk.Platform.Exports.Contracts;
using LegalDesk.Platform.Exports.Infrastructure;
using LegalDesk.Platform.Jobs.Contracts;
using LegalDesk.Platform.Notifications.Contracts;
using LegalDesk.Platform.Tenancy.Contracts;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace LegalDesk.Platform.Exports;

/// <summary>
/// Registers the Exports module (ADR-0048): the <c>export</c> and <c>export_download</c> tables, <c>/api/exports</c>, the worker's
/// <c>export</c> job, the hourly clean-up, the Tenant Setting <c>exports.fileRetentionDays</c> and the <c>export.finished</c>
/// notification. Each list's module registers its <see cref="IListExportSource"/>.
/// </summary>
public static class ExportsModule
{
    /// <summary>Module name, used for its migrations history table in each Tenant schema.</summary>
    public const string Name = "exports";

    public static IServiceCollection AddExportsModule(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddTenantDbContext<ExportsDbContext, OracleExportsDbContext>(Name);
        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton(configuration.GetSection(ExportsOptions.Section).Get<ExportsOptions>() ?? new ExportsOptions());
        services.AddScoped<ExportService>();
        services.AddScoped<ExportWriter>();
        services.AddScoped<ITenantSettingsProvider, ExportSettings>();
        services.AddJobHandler<ExportJob>();
        services.AddPeriodicJob<ExportsCleanup>();
        services.AddPeriodicJob<ExportsNotifier>();
        services.AddNotificationKind(ExportNotifications.Definition);
        services.AddListExportSource<ExportsListSource>();
        return services;
    }

    public static IEndpointRouteBuilder MapExportEndpoints(this IEndpointRouteBuilder endpoints)
    {
        ExportEndpoints.Map(endpoints);
        return endpoints;
    }
}
