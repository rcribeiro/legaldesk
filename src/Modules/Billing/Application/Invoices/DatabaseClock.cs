using LegalDesk.Modules.Billing.Infrastructure;
using LegalDesk.Platform.Tenancy.Contracts;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Modules.Billing.Application.Invoices;

/// <summary>
/// The database server's clock, one clock for every worker: it bounds the issue date a worker's own clock gives a unit (invoices.md
/// §3.4.4). Injected so tests that fix the application's clock in the future can bound against that clock instead.
/// </summary>
public interface IDatabaseClock
{
    Task<DateTimeOffset> NowAsync(BillingDbContext db, CancellationToken ct);
}

/// <summary>PostgreSQL <c>clock_timestamp()</c> (the moment of the call, not the transaction's start), Oracle <c>SYSTIMESTAMP</c>.</summary>
internal sealed class DatabaseClock : IDatabaseClock
{
    public async Task<DateTimeOffset> NowAsync(BillingDbContext db, CancellationToken ct) =>
        await db.Database.SqlQueryRaw<DateTimeOffset>(db.IsOracle()
            ? "SELECT SYSTIMESTAMP AS \"Value\" FROM DUAL"
            : "SELECT clock_timestamp() AS \"Value\"").SingleAsync(ct);
}
