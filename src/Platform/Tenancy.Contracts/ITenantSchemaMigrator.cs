namespace LegalDesk.Platform.Tenancy.Contracts;

/// <summary>Applies one module's migrations to one Tenant schema. Registered by AddTenantDbContext.</summary>
public interface ITenantSchemaMigrator
{
    string Module { get; }

    /// <summary>The module's DbContext; its Oracle subclass derives from it. Lets tests find each module's migrations.</summary>
    Type ContextType { get; }

    Task MigrateAsync(string schemaName, CancellationToken cancellationToken);

    /// <summary>
    /// Runs after every module's migrations reached the schema: lets a module whose DbContext implements
    /// <see cref="IAfterTenantMigration"/> react to data any module's migration changed.
    /// </summary>
    Task AfterAllModulesAsync(string schemaName, CancellationToken cancellationToken);
}

/// <summary>
/// A module DbContext that must act after a Tenant schema was migrated, e.g. Identity, which increments the Tenant's access
/// generation because migrations may grant Permissions to built-in Profiles (cached access must not outlive them).
/// </summary>
public interface IAfterTenantMigration
{
    Task AfterTenantMigrationAsync(CancellationToken cancellationToken);
}
