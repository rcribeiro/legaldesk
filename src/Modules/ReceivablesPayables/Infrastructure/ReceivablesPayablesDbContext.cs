using LegalDesk.Platform.Tenancy.Contracts;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Modules.ReceivablesPayables.Infrastructure;

/// <summary>
/// The ReceivablesPayables module's tables inside one Tenant schema (ADR-0002).
/// Never call HasDefaultSchema here: the Tenant schema comes from the connection's search_path.
/// </summary>
public sealed class ReceivablesPayablesDbContext(DbContextOptions<ReceivablesPayablesDbContext> options) : DbContext(options)
{
}

/// <summary>Lets `dotnet ef` create the context at design time.</summary>
public sealed class ReceivablesPayablesDbContextDesignTimeFactory()
    : TenantDbContextDesignTimeFactory<ReceivablesPayablesDbContext>(ReceivablesPayablesModule.Name);
