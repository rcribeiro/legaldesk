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
