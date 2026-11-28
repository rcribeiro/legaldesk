using LegalDesk.Platform.Tenancy.Contracts;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Platform.Configuration.Infrastructure;

/// <summary>
/// The Configuration module's tables inside one Tenant schema (ADR-0002).
/// Never call HasDefaultSchema here: the Tenant schema comes from the connection's search_path.
/// </summary>
public sealed class ConfigurationDbContext(DbContextOptions<ConfigurationDbContext> options) : DbContext(options)
{
}

/// <summary>Lets `dotnet ef` create the context at design time.</summary>
public sealed class ConfigurationDbContextDesignTimeFactory()
    : TenantDbContextDesignTimeFactory<ConfigurationDbContext>(ConfigurationModule.Name);
