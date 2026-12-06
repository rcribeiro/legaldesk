using System.Diagnostics;
using System.Diagnostics.Metrics;
using LegalDesk.Platform.Tenancy.Contracts;
using LegalDesk.Platform.Tenancy.Domain;
using LegalDesk.Platform.Tenancy.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace LegalDesk.Platform.Tenancy.Application;

/// <summary>Creates Tenants and applies every module's migrations to every Tenant schema, in module registration order.</summary>
public sealed class TenantProvisioner(
    TenancyDbContext catalog,
    IEnumerable<ITenantSchemaMigrator> migrators,
    ILogger<TenantProvisioner> logger)
{
    // Provisioning and migrations run one at a time per process. Production runs them from one job; this keeps
    // parallel callers (tests, a second request) from racing on DDL, which Oracle does not lock the way PostgreSQL does.
    private static readonly SemaphoreSlim OneAtATime = new(1, 1);

    /// <summary>The meter of provisioning times (seconds): waiting for <see cref="OneAtATime"/>, provisioning, each module.</summary>
    public const string MeterName = "LegalDesk.Tenancy";

    private static readonly Meter Meter = new(MeterName);
    private static readonly Histogram<double> WaitSeconds =
        Meter.CreateHistogram<double>("tenant.provisioning.wait", "s", "Time a provisioning waited for the one running before it");
    private static readonly Histogram<double> ProvisionSeconds =
        Meter.CreateHistogram<double>("tenant.provisioning.duration", "s", "Time to create a Tenant and migrate its schema, without the wait");
    private static readonly Histogram<double> ModuleSeconds =
        Meter.CreateHistogram<double>("tenant.migration.module.duration", "s", "Time to migrate one module in one Tenant schema");

    /// <summary>Creates the Tenant if it does not exist, then brings its schema up to date. Idempotent.</summary>
    public async Task<Tenant> ProvisionAsync(string slug, string name, CancellationToken cancellationToken)
    {
        var started = Stopwatch.GetTimestamp();
        await OneAtATime.WaitAsync(cancellationToken);
        var waited = Stopwatch.GetElapsedTime(started);
        WaitSeconds.Record(waited.TotalSeconds);
        try
        {
            var tenant = await ProvisionOneAsync(slug, name, cancellationToken);
            var took = Stopwatch.GetElapsedTime(started) - waited;
            ProvisionSeconds.Record(took.TotalSeconds);
            logger.LogInformation("Provisioned Tenant {Slug} in {Seconds:F1} s after waiting {Waited:F1} s", slug, took.TotalSeconds, waited.TotalSeconds);
            return tenant;
        }
        finally
        {
            OneAtATime.Release();
        }
    }

    private async Task<Tenant> ProvisionOneAsync(string slug, string name, CancellationToken cancellationToken)
    {
        await EnsureCatalogSchemaAsync(cancellationToken);
        await catalog.Database.MigrateAsync(cancellationToken);
        var tenant = await catalog.Tenants.SingleOrDefaultAsync(t => t.Slug == slug, cancellationToken);
        if (tenant is null)
        {
            tenant = new Tenant(slug, name);
            catalog.Tenants.Add(tenant);
            await catalog.SaveChangesAsync(cancellationToken);
            logger.LogInformation("Created Tenant {Slug}", slug);
        }

        await MigrateTenantSchemaAsync(tenant.SchemaName, cancellationToken);
        return tenant;
    }

    /// <summary>Migrates the catalog, then every Tenant schema in it.</summary>
    public async Task MigrateAllAsync(CancellationToken cancellationToken)
    {
        await OneAtATime.WaitAsync(cancellationToken);
        try
        {
            await MigrateEverythingAsync(cancellationToken);
        }
        finally
        {
            OneAtATime.Release();
        }
    }

    private async Task MigrateEverythingAsync(CancellationToken cancellationToken)
    {
        await EnsureCatalogSchemaAsync(cancellationToken);
        await catalog.Database.MigrateAsync(cancellationToken);
        var schemas = await catalog.Tenants.OrderBy(t => t.Slug).Select(t => t.SchemaName).ToListAsync(cancellationToken);
        foreach (var schema in schemas)
        {
            await MigrateTenantSchemaAsync(schema, cancellationToken);
        }
    }

    /// <summary>On Oracle the catalog schema (PLATFORM) is a user that must exist before its migrations run.</summary>
    private async Task EnsureCatalogSchemaAsync(CancellationToken cancellationToken)
    {
        if (!catalog.IsOracle())
        {
            return;
        }

        var schema = TenancyDbContext.Schema.ToUpperInvariant();
        // A constant schema name: no user input reaches this DDL (names cannot be bound as parameters).
        var sql = $"""
            BEGIN
              EXECUTE IMMEDIATE 'CREATE USER {schema} NO AUTHENTICATION QUOTA UNLIMITED ON USERS';
            EXCEPTION WHEN OTHERS THEN
              IF SQLCODE != -1920 THEN RAISE; END IF; -- ORA-01920: the user (schema) already exists
            END;
            """;
        await catalog.Database.ExecuteSqlRawAsync(sql, cancellationToken);
    }

    private async Task MigrateTenantSchemaAsync(string schemaName, CancellationToken cancellationToken)
    {
        // The schema name comes from TenantSchema.ForSlug, which only allows [a-z0-9_].
        // On Oracle a schema is a user: a schema-only account (no password, no login), available since 18c (ADR-0026).
        var createSchema = catalog.IsOracle()
            ? $"""
              BEGIN
                EXECUTE IMMEDIATE 'CREATE USER {schemaName.ToUpperInvariant()} NO AUTHENTICATION QUOTA UNLIMITED ON USERS';
              EXCEPTION WHEN OTHERS THEN
                IF SQLCODE != -1920 THEN RAISE; END IF; -- ORA-01920: the user (schema) already exists
              END;
              """
            : "CREATE SCHEMA IF NOT EXISTS \"" + schemaName + "\"";
        await catalog.Database.ExecuteSqlRawAsync(createSchema, cancellationToken);
        // In registration order, which is dependency order (ModuleRegistration; ADR-0031): a module whose migration references
        // another module's table is registered, and so migrated, after it.
        try
        {
            foreach (var migrator in migrators)
            {
                logger.LogInformation("Migrating module {Module} in {Schema}", migrator.Module, schemaName);
                var started = Stopwatch.GetTimestamp();
                await migrator.MigrateAsync(schemaName, cancellationToken);
                ModuleSeconds.Record(Stopwatch.GetElapsedTime(started).TotalSeconds, new KeyValuePair<string, object?>("module", migrator.Module));
            }
        }
        finally
        {
            // Also when a module failed half-way: the modules migrated before it may have changed data (e.g. Permissions).
            foreach (var migrator in migrators)
            {
                try
                {
                    await migrator.AfterAllModulesAsync(schemaName, CancellationToken.None);
                }
                catch (Exception e) when (e is not OperationCanceledException)
                {
                    // Never hide the migration's own error; a failed hook is logged (e.g. its table isn't migrated yet).
                    logger.LogWarning(e, "After-migration step of module {Module} failed in {Schema}", migrator.Module, schemaName);
                }
            }
        }
    }
}
