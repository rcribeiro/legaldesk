using LegalDesk.Platform.Tenancy.Contracts;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Platform.Audit.Infrastructure;

/// <summary>
/// The Audit module's tables inside one Tenant schema (ADR-0002).
/// Never call HasDefaultSchema here: the Tenant schema comes from the connection's search_path.
/// </summary>
public sealed class AuditDbContext(DbContextOptions<AuditDbContext> options) : DbContext(options)
{
}

/// <summary>Lets `dotnet ef` create the context at design time.</summary>
public sealed class AuditDbContextDesignTimeFactory()
    : TenantDbContextDesignTimeFactory<AuditDbContext>(AuditModule.Name);
