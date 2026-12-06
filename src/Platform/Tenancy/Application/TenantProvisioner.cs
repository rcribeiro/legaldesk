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
    // Production provisions and migrates from one job; these locks keep parallel callers in one process (tests, a second
    // request, or concurrent calls on one provisioner) from racing on the same objects. The catalog is shared: its schema,
    // its migrations, the Tenant rows, creating a Tenant's schema, and the catalog context every call on one provisioner
    // uses; one caller at a time, for the short catalog step only. A Tenant schema is its caller's alone: every module's migrations
    // create and change objects in that schema only (no extensions, grants, synonyms or other schemas; the cross-module
    // foreign keys of ADR-0031 stay inside it), so different Tenant schemas migrate at the same time, and one schema is
    // migrated by one caller at a time (DDL on the same objects is what races, and Oracle does not lock it the way
    // PostgreSQL does). Schemas share a fixed set of locks by hash, so the locks stay bounded however many Tenants exist; a
    // job that provisions many Tenants sets its own bounded parallelism (each migration holds database sessions).
    private static readonly SemaphoreSlim CatalogLock = new(1, 1);
    private static readonly SemaphoreSlim[] SchemaLocks = [.. Enumerable.Range(0, 64).Select(_ => new SemaphoreSlim(1, 1))];

    /// <summary>The meter of provisioning times (seconds): waiting for the locks, provisioning, each module.</summary>
    public const string MeterName = "LegalDesk.Tenancy";

    private static readonly Meter Meter = new(MeterName);
    private static readonly Histogram<double> WaitSeconds =
        Meter.CreateHistogram<double>("tenant.provisioning.wait", "s", "Time a provisioning waited for the catalog or its schema, held by another caller");
    private static readonly Histogram<double> ProvisionSeconds =
        Meter.CreateHistogram<double>("tenant.provisioning.duration", "s", "Time to create a Tenant and migrate its schema, without the waits");
    private static readonly Histogram<double> ModuleSeconds =
        Meter.CreateHistogram<double>("tenant.migration.module.duration", "s", "Time to migrate one module in one Tenant schema");

    /// <summary>Creates the Tenant if it does not exist, then brings its schema up to date. Idempotent.</summary>
    public async Task<Tenant> ProvisionAsync(string slug, string name, CancellationToken cancellationToken)
    {
        var started = Stopwatch.GetTimestamp();
        var waited = TimeSpan.Zero;
        Tenant tenant;
        waited += await WaitAsync(CatalogLock, cancellationToken);
        try
        {
            tenant = await CatalogStepAsync(slug, name, cancellationToken);
        }
        finally
        {
            CatalogLock.Release();
        }

        var schemaLock = SchemaLock(tenant.SchemaName);
        waited += await WaitAsync(schemaLock, cancellationToken);
        try
        {
            await MigrateTenantSchemaAsync(tenant.SchemaName, cancellationToken);
        }
        finally
        {
            schemaLock.Release();
        }

        var took = Stopwatch.GetElapsedTime(started) - waited;
        WaitSeconds.Record(waited.TotalSeconds);
        ProvisionSeconds.Record(took.TotalSeconds);
        logger.LogInformation("Provisioned Tenant {Slug} in {Seconds:F1} s after waiting {Waited:F1} s", slug, took.TotalSeconds, waited.TotalSeconds);
        return tenant;
    }

    /// <summary>
    /// The catalog schema and its migrations, the Tenant's row if it does not exist yet, and its schema (a user on Oracle):
    /// every use of the catalog context, which concurrent calls on one provisioner share, runs here under the catalog lock.
    /// </summary>
    private async Task<Tenant> CatalogStepAsync(string slug, string name, CancellationToken cancellationToken)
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

        await CreateTenantSchemaAsync(tenant.SchemaName, cancellationToken);
        return tenant;
    }

    /// <summary>Migrates the catalog, then every Tenant schema in it, each under its schema's lock.</summary>
    public async Task MigrateAllAsync(CancellationToken cancellationToken)
    {
        List<string> schemas;
        await CatalogLock.WaitAsync(cancellationToken);
        try
        {
            await EnsureCatalogSchemaAsync(cancellationToken);
            await catalog.Database.MigrateAsync(cancellationToken);
            schemas = await catalog.Tenants.OrderBy(t => t.Slug).Select(t => t.SchemaName).ToListAsync(cancellationToken);
            foreach (var schema in schemas)
            {
                await CreateTenantSchemaAsync(schema, cancellationToken);
            }
        }
        finally
        {
            CatalogLock.Release();
        }

        foreach (var schema in schemas)
        {
            var schemaLock = SchemaLock(schema);
            await schemaLock.WaitAsync(cancellationToken);
            try
            {
                await MigrateTenantSchemaAsync(schema, cancellationToken);
            }
            finally
            {
                schemaLock.Release();
            }
        }
    }

    private static SemaphoreSlim SchemaLock(string schemaName) => SchemaLocks[SchemaLockOf(schemaName)];

    /// <summary>
    /// Which of the schema locks a Tenant schema takes: the same in every process (FNV-1a of the name), so a test that needs two
    /// Tenants to migrate at the same time can check they never share one.
    /// </summary>
    public static int SchemaLockOf(string schemaName)
    {
        var hash = 2166136261u;
        foreach (var c in schemaName)
        {
            hash = (hash ^ c) * 16777619u;
        }

        return (int)(hash % (uint)SchemaLocks.Length);
    }

    private static async Task<TimeSpan> WaitAsync(SemaphoreSlim gate, CancellationToken cancellationToken)
    {
        var started = Stopwatch.GetTimestamp();
        await gate.WaitAsync(cancellationToken);
        return Stopwatch.GetElapsedTime(started);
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

    /// <summary>Creates the Tenant's schema if it does not exist. Under the catalog lock: it runs on the catalog context.</summary>
    private async Task CreateTenantSchemaAsync(string schemaName, CancellationToken cancellationToken)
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
    }

    /// <summary>Every module's migrations, under the schema's lock; uses no catalog context (each migrator opens its own).</summary>
    private async Task MigrateTenantSchemaAsync(string schemaName, CancellationToken cancellationToken)
    {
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
