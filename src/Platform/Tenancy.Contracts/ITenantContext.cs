namespace LegalDesk.Platform.Tenancy.Contracts;

/// <summary>The Tenant the current request or job acts for.</summary>
public interface ITenantContext
{
    /// <summary>The Tenant's slug, or null when there is no Tenant (anonymous request, platform job).</summary>
    string? Slug { get; }

    string SchemaName =>
        Slug is null
            ? throw new InvalidOperationException("No Tenant is set for this request or job.")
            : TenantSchema.ForSlug(Slug);
}

/// <summary>
/// Creates a DI scope that acts for one Tenant, for work a request splits into parallel units (each with its own DbContext,
/// e.g. the Home Dashboard's Widgets). Dispose the scope when the work is done.
/// </summary>
public interface ITenantScopeFactory
{
    Microsoft.Extensions.DependencyInjection.AsyncServiceScope CreateTenantScope(string slug);
}

/// <summary>The Tenants in the catalog, for work that runs for each of them (the worker's job runner).</summary>
public interface ITenantCatalog
{
    /// <summary>Every Tenant's slug, in a stable order.</summary>
    Task<IReadOnlyList<string>> SlugsAsync(CancellationToken cancellationToken);
}
