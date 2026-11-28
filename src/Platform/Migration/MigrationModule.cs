using LegalDesk.Platform.Migration.Application;
using LegalDesk.Platform.Migration.Contracts;
using LegalDesk.Platform.Migration.Infrastructure;
using LegalDesk.Platform.Tenancy.Contracts;
using Microsoft.Extensions.DependencyInjection;

namespace LegalDesk.Platform.Migration;

/// <summary>Registers the Migration module: the Legacy Archive and its Pre-load step (ADR-0029).</summary>
public static class MigrationModule
{
    /// <summary>Module name, used for its migrations history table in each Tenant schema.</summary>
    public const string Name = "migration";

    public static IServiceCollection AddMigrationModule(this IServiceCollection services)
    {
        services.AddTenantDbContext<MigrationDbContext, OracleMigrationDbContext>(Name);
        services.AddScoped<IPreloadStep, LegacyArchiveStep>();
        return services;
    }
}
