namespace LegalDesk.Platform.Tenancy.Contracts;

/// <summary>Applies one module's migrations to one Tenant schema. Registered by AddTenantDbContext.</summary>
public interface ITenantSchemaMigrator
{
    string Module { get; }

    /// <summary>The module's DbContext; its Oracle subclass derives from it. Lets tests find each module's migrations.</summary>
    Type ContextType { get; }

    Task MigrateAsync(string schemaName, CancellationToken cancellationToken);
}
