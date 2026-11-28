using LegalDesk.Platform.Tenancy.Contracts;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Modules.Billing.Infrastructure;

/// <summary>
/// The Billing module's tables inside one Tenant schema (ADR-0002).
/// Never call HasDefaultSchema here: the Tenant schema comes from the connection's search_path.
/// </summary>
public sealed class BillingDbContext(DbContextOptions<BillingDbContext> options) : DbContext(options)
{
}

/// <summary>Lets `dotnet ef` create the context at design time.</summary>
public sealed class BillingDbContextDesignTimeFactory()
    : TenantDbContextDesignTimeFactory<BillingDbContext>(BillingModule.Name);
