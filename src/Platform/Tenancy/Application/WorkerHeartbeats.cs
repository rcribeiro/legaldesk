using LegalDesk.Platform.Tenancy.Contracts;
using LegalDesk.Platform.Tenancy.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Platform.Tenancy.Application;

/// <summary>
/// The workers' heartbeats in the platform schema (<see cref="IWorkerHeartbeat"/>): one row per worker instance, stamped and read with
/// the database's clock, each in one statement (PostgreSQL <c>ON CONFLICT</c>, Oracle <c>MERGE</c>).
/// </summary>
internal sealed class WorkerHeartbeats(TenancyDbContext catalog) : IWorkerHeartbeat
{
    public Task StampAsync(string worker, CancellationToken cancellationToken)
    {
        var id = worker.Length <= WorkerHeartbeat.WorkerMaxLength ? worker : worker[..WorkerHeartbeat.WorkerMaxLength];
        return catalog.IsOracle()
            ? catalog.Database.ExecuteSqlRawAsync(
                "MERGE INTO PLATFORM.WORKER_HEARTBEAT h USING (SELECT {0} AS W FROM DUAL) s ON (h.WORKER_ID = s.W) "
                + "WHEN MATCHED THEN UPDATE SET h.SEEN_AT = SYSTIMESTAMP WHEN NOT MATCHED THEN INSERT (WORKER_ID, SEEN_AT) VALUES (s.W, SYSTIMESTAMP)",
                [id], cancellationToken)
            : catalog.Database.ExecuteSqlRawAsync(
                "INSERT INTO platform.worker_heartbeat (worker_id, seen_at) VALUES ({0}, now()) ON CONFLICT (worker_id) DO UPDATE SET seen_at = now()",
                [id], cancellationToken);
    }

    public Task ForgetGoneAsync(CancellationToken cancellationToken) => catalog.IsOracle()
        ? catalog.Database.ExecuteSqlRawAsync("DELETE FROM PLATFORM.WORKER_HEARTBEAT WHERE SEEN_AT < SYSTIMESTAMP - INTERVAL '1' DAY", cancellationToken)
        : catalog.Database.ExecuteSqlRawAsync("DELETE FROM platform.worker_heartbeat WHERE seen_at < now() - interval '1 day'", cancellationToken);

    public async Task<WorkerSeen> ReadAsync(CancellationToken cancellationToken)
    {
        var row = await catalog.Database.SqlQueryRaw<Seen>(catalog.IsOracle()
            ? "SELECT SYSTIMESTAMP AS \"NOW\", (SELECT MAX(SEEN_AT) FROM PLATFORM.WORKER_HEARTBEAT) AS \"SEEN_AT\" FROM DUAL"
            : "SELECT now() AS \"now\", (SELECT max(seen_at) FROM platform.worker_heartbeat) AS \"seen_at\"").SingleAsync(cancellationToken);
        return new WorkerSeen(row.Now, row.SeenAt);
    }

    /// <summary>The row, named by the catalog's naming convention (snake case; upper on Oracle).</summary>
    private sealed record Seen(DateTimeOffset Now, DateTimeOffset? SeenAt);
}
