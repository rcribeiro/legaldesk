using LegalDesk.Host.Api;
using LegalDesk.Platform.Migration.Contracts;
using LegalDesk.Platform.Tenancy;
using LegalDesk.Platform.Tenancy.Application;

namespace LegalDesk.Host.Migration;

/// <summary>
/// Provisions the target Tenant, then runs every module's Pre-load step in order, and stores the run with its summary in the
/// Tenant for the Migration Report (ADR-0028), a dry run (Readiness Scan) included. Used by Program and the tests.
/// </summary>
public static class PreloadRunner
{
    /// <summary>The services the Pre-load needs: every module, configured from <paramref name="configuration"/>.</summary>
    public static ServiceProvider BuildServices(IConfiguration configuration, Action<IServiceCollection>? configure = null)
    {
        var services = new ServiceCollection();
        services.AddSingleton(configuration);
        services.AddLogging(logging => logging.AddConsole().AddFilter("Microsoft.EntityFrameworkCore", LogLevel.Warning).AddFilter("LegalDesk", LogLevel.Warning));
        services.AddLegalDeskModules(configuration);
        configure?.Invoke(services);
        return services.BuildServiceProvider();
    }

    public static async Task<PreloadReport> RunAsync(
        IServiceProvider services, string tenant, string tenantName, string legacyConnection, string legacySchema, bool dryRun, CancellationToken cancellationToken)
    {
        await using (var scope = services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<TenantProvisioner>().ProvisionAsync(tenant, tenantName, cancellationToken);
        }

        var report = new PreloadReport();
        var source = new OracleLegacySource(legacyConnection, legacySchema);
        await using (var scope = services.CreateTenantScope(tenant))
        {
            var steps = scope.ServiceProvider.GetServices<IPreloadStep>().OrderBy(s => s.Order).ToList();
            var runs = scope.ServiceProvider.GetRequiredService<IMigrationRunLog>();
            var runId = await runs.StartAsync(dryRun ? MigrationRunKind.ReadinessScan : MigrationRunKind.PreLoad, cancellationToken);

            // The legacy tables the platform takes over (ADR-0030): what each step declares, plus every table it maps from.
            string Full(string table) => (table.Contains('.', StringComparison.Ordinal) ? table : $"{source.Schema}.{table}").ToUpperInvariant();
            var archiveTables = steps.SelectMany(s => s.ArchivedTables.Select(Full)
                    .Concat(s.MappedColumns.Select(c => Full(c[..c.LastIndexOf('.')]))))
                .Distinct(StringComparer.Ordinal).ToList();
            foreach (var step in steps)
            {
                Console.WriteLine($"{(dryRun ? "Checking" : "Loading")} {step.Name}…");
                await step.RunAsync(new PreloadContext(source, dryRun, report, archiveTables, Console.WriteLine, runId), cancellationToken);
            }

            // Coverage (ADR-0029): which legacy columns some step maps; every other column is archived only.
            foreach (var table in steps.SelectMany(s => s.MappedColumns)
                .Select(c => $"{source.Schema}.{c}".ToUpperInvariant())
                .GroupBy(c => c[..c.LastIndexOf('.')], StringComparer.Ordinal))
            {
                if (report.LegacyTables.TryGetValue(table.Key, out var stats))
                {
                    stats.MappedColumns = table.Select(c => c[(c.LastIndexOf('.') + 1)..]).Intersect(stats.Columns, StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList();
                }
            }

            // A run that stops before here stays in the history as unfinished.
            await runs.FinishAsync(runId, report, steps.SelectMany(s => s.Divergences).ToList(), cancellationToken);
        }
        return report;
    }
}
