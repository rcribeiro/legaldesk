using LegalDesk.Platform.Tenancy.Contracts;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Modules.AccountingExport.Infrastructure;

/// <summary>
/// The AccountingExport module's tables inside one Tenant schema (ADR-0002).
/// Never call HasDefaultSchema here: the Tenant schema comes from the session (search_path / CURRENT_SCHEMA, ADR-0026).
/// </summary>
public class AccountingExportDbContext(DbContextOptions options) : DbContext(options)
{
}

/// <summary>The same model on Oracle; it exists so EF keeps the Oracle migrations apart (Infrastructure/Migrations/Oracle).</summary>
public sealed class OracleAccountingExportDbContext(DbContextOptions options) : AccountingExportDbContext(options);

/// <summary>Lets `dotnet ef` create the PostgreSQL context at design time.</summary>
public sealed class AccountingExportDbContextDesignTimeFactory()
    : TenantDbContextDesignTimeFactory<AccountingExportDbContext>(AccountingExportModule.Name);

/// <summary>Lets `dotnet ef` create the Oracle context at design time.</summary>
public sealed class OracleAccountingExportDbContextDesignTimeFactory()
    : TenantDbContextDesignTimeFactory<OracleAccountingExportDbContext>(AccountingExportModule.Name, DatabaseProvider.Oracle);
