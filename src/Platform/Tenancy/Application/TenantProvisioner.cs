using LegalDesk.Platform.Tenancy.Contracts;
using LegalDesk.Platform.Tenancy.Domain;
using LegalDesk.Platform.Tenancy.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace LegalDesk.Platform.Tenancy.Application;

/// <summary>Creates Tenants and applies every module's migrations to every Tenant schema.</summary>
public sealed class TenantProvisioner(
    TenancyDbContext catalog,
    IEnumerable<ITenantSchemaMigrator> migrators,
    ILogger<TenantProvisioner> logger)
{
    /// <summary>Creates the Tenant if it does not exist, then brings its schema up to date. Idempotent.</summary>
    public async Task<Tenant> ProvisionAsync(string slug, string name, CancellationToken cancellationToken)
    {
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
        await catalog.Database.MigrateAsync(cancellationToken);
        var schemas = await catalog.Tenants.OrderBy(t => t.Slug).Select(t => t.SchemaName).ToListAsync(cancellationToken);
        foreach (var schema in schemas)
        {
            await MigrateTenantSchemaAsync(schema, cancellationToken);
        }
    }

    private async Task MigrateTenantSchemaAsync(string schemaName, CancellationToken cancellationToken)
    {
        // The schema name comes from TenantSchema.ForSlug, which only allows [a-z0-9_].
        var createSchema = "CREATE SCHEMA IF NOT EXISTS \"" + schemaName + "\"";
        await catalog.Database.ExecuteSqlRawAsync(createSchema, cancellationToken);
        foreach (var migrator in migrators.OrderBy(m => m.Module, StringComparer.Ordinal))
        {
            logger.LogInformation("Migrating module {Module} in {Schema}", migrator.Module, schemaName);
            await migrator.MigrateAsync(schemaName, cancellationToken);
        }
    }
}
