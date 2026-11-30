using LegalDesk.Platform.Dashboard.Contracts;
using LegalDesk.Platform.Exports.Contracts;
using LegalDesk.Platform.Migration.Api;
using LegalDesk.Platform.Migration.Application;
using LegalDesk.Platform.Migration.Contracts;
using LegalDesk.Platform.Migration.Dashboard;
using LegalDesk.Platform.Migration.Infrastructure;
using LegalDesk.Platform.Tenancy.Contracts;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace LegalDesk.Platform.Migration;

/// <summary>
/// Registers the Migration module: the Legacy Archive and its Pre-load step (ADR-0029), and the Migration Runs behind the
/// Migration Report (ADR-0028).
/// </summary>
public static class MigrationModule
{
    /// <summary>Module name, used for its migrations history table in each Tenant schema.</summary>
    public const string Name = "migration";

    public static IServiceCollection AddMigrationModule(this IServiceCollection services)
    {
        services.AddTenantDbContext<MigrationDbContext, OracleMigrationDbContext>(Name);
        services.TryAddSingleton(TimeProvider.System);
        services.AddScoped<IPreloadStep, LegacyArchiveStep>();
        services.AddScoped<IMigrationRunLog, MigrationRunLog>();
        services.AddScoped<MigrationReportService>();
        services.AddDataset<MigrationRunsDataset>();
        services.AddWidget<MigrationStatusWidget>();
        services.AddListExportSource<Api.MigrationProblemsExportSource>();
        return services;
    }

    public static IEndpointRouteBuilder MapMigrationReportEndpoints(this IEndpointRouteBuilder endpoints)
    {
        MigrationReportEndpoints.Map(endpoints);
        return endpoints;
    }
}
