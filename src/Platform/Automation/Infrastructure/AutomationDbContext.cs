using LegalDesk.Platform.Tenancy.Contracts;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Platform.Automation.Infrastructure;

/// <summary>
/// The Automation module's tables inside one Tenant schema (ADR-0002).
/// Never call HasDefaultSchema here: the Tenant schema comes from the session (search_path / CURRENT_SCHEMA, ADR-0026).
/// </summary>
public class AutomationDbContext(DbContextOptions options) : DbContext(options)
{
}

/// <summary>The same model on Oracle; it exists so EF keeps the Oracle migrations apart (Infrastructure/Migrations/Oracle).</summary>
public sealed class OracleAutomationDbContext(DbContextOptions options) : AutomationDbContext(options);

/// <summary>Lets `dotnet ef` create the PostgreSQL context at design time.</summary>
public sealed class AutomationDbContextDesignTimeFactory()
    : TenantDbContextDesignTimeFactory<AutomationDbContext>(AutomationModule.Name);

/// <summary>Lets `dotnet ef` create the Oracle context at design time.</summary>
public sealed class OracleAutomationDbContextDesignTimeFactory()
    : TenantDbContextDesignTimeFactory<OracleAutomationDbContext>(AutomationModule.Name, DatabaseProvider.Oracle);
