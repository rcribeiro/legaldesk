using LegalDesk.Platform.Tenancy.Contracts;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Modules.TimeExpense.Infrastructure;

/// <summary>
/// The TimeExpense module's tables inside one Tenant schema (ADR-0002).
/// Never call HasDefaultSchema here: the Tenant schema comes from the connection's search_path.
/// </summary>
public sealed class TimeExpenseDbContext(DbContextOptions<TimeExpenseDbContext> options) : DbContext(options)
{
}

/// <summary>Lets `dotnet ef` create the context at design time.</summary>
public sealed class TimeExpenseDbContextDesignTimeFactory()
    : TenantDbContextDesignTimeFactory<TimeExpenseDbContext>(TimeExpenseModule.Name);
