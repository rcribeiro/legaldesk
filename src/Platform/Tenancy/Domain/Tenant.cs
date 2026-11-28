using LegalDesk.Platform.Tenancy.Contracts;

namespace LegalDesk.Platform.Tenancy.Domain;

/// <summary>A law firm that subscribes to the platform; the unit of data isolation (GLOSSARY: Tenant).</summary>
public sealed class Tenant
{
    private Tenant()
    {
    }

    public Tenant(string slug, string name)
    {
        Id = Guid.CreateVersion7();
        Slug = slug;
        SchemaName = TenantSchema.ForSlug(slug);
        Name = name;
        CreatedAt = DateTimeOffset.UtcNow;
    }

    public Guid Id { get; private set; }

    public string Slug { get; private set; } = string.Empty;

    public string Name { get; private set; } = string.Empty;

    public string SchemaName { get; private set; } = string.Empty;

    public DateTimeOffset CreatedAt { get; private set; }
}
