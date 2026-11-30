using LegalDesk.Platform.Tenancy.Contracts;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Platform.Jobs.Infrastructure;

/// <summary>
/// The database server's clock. Leases are compared with it, never with a worker's own clock, so workers whose clocks drift
/// apart still agree on when a lease expired (ADR-0047 §4).
/// </summary>
internal static class DatabaseTime
{
    public static async Task<DateTimeOffset> NowAsync(DbContext db, CancellationToken ct) =>
        await db.Database.SqlQueryRaw<DateTimeOffset>(db.IsOracle()
            ? "SELECT SYSTIMESTAMP AS \"Value\" FROM DUAL"
            : "SELECT now() AS \"Value\"").SingleAsync(ct);
}
