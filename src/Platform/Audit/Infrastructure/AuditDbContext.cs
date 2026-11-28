using LegalDesk.Platform.Tenancy.Contracts;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Platform.Audit.Infrastructure;

/// <summary>
/// The Audit module's tables inside one Tenant schema (ADR-0002).
/// Never call HasDefaultSchema here: the Tenant schema comes from the session (search_path / CURRENT_SCHEMA, ADR-0026).
/// </summary>
public class AuditDbContext(DbContextOptions options) : DbContext(options)
{
}

/// <summary>The same model on Oracle; it exists so EF keeps the Oracle migrations apart (Infrastructure/Migrations/Oracle).</summary>
public sealed class OracleAuditDbContext(DbContextOptions options) : AuditDbContext(options);

/// <summary>Lets `dotnet ef` create the PostgreSQL context at design time.</summary>
public sealed class AuditDbContextDesignTimeFactory()
    : TenantDbContextDesignTimeFactory<AuditDbContext>(AuditModule.Name);

/// <summary>Lets `dotnet ef` create the Oracle context at design time.</summary>
public sealed class OracleAuditDbContextDesignTimeFactory()
    : TenantDbContextDesignTimeFactory<OracleAuditDbContext>(AuditModule.Name, DatabaseProvider.Oracle);
