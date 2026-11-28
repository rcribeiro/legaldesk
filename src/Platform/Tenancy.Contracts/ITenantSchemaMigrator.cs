namespace LegalDesk.Platform.Tenancy.Contracts;

/// <summary>Applies one module's migrations to one Tenant schema. Registered by AddTenantDbContext.</summary>
public interface ITenantSchemaMigrator
{
    string Module { get; }

    Task MigrateAsync(string schemaName, CancellationToken cancellationToken);
}
