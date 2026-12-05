using LegalDesk.Platform.Jobs.Contracts;
using LegalDesk.Platform.Jobs.Domain;
using LegalDesk.Platform.Jobs.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Platform.Jobs.Application;

/// <summary>
/// Stamps the Tenant's worker heartbeat (<see cref="IWorkerHeartbeat"/>) each <see cref="WorkerHeartbeat.Interval"/>: one update by
/// primary key, an insert the first time (a concurrent first insert by another worker is fine: its stamp is as good).
/// </summary>
internal sealed class WorkerHeartbeatJob(JobsDbContext db) : IPeriodicJob
{
    private static readonly string Worker = $"{Environment.MachineName}:{Environment.ProcessId}";

    public string Name => "worker-heartbeat";

    public TimeSpan Interval => WorkerHeartbeat.Interval;

    public async Task RunAsync(CancellationToken cancellationToken)
    {
        var now = await DatabaseTime.NowAsync(db, cancellationToken);
        var worker = WorkerBeat.Truncate(Worker);
        var updated = await db.WorkerBeats.Where(b => b.Id == WorkerBeat.Row)
            .ExecuteUpdateAsync(s => s.SetProperty(b => b.SeenAt, now).SetProperty(b => b.Worker, worker), cancellationToken);
        if (updated > 0)
        {
            return;
        }

        db.WorkerBeats.Add(WorkerBeat.Stamp(now, worker));
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            // Another worker inserted the row first; the next stamp updates it.
        }
    }
}

/// <summary>Reads the Tenant's worker heartbeat with the database's clock (one primary-key read and the clock).</summary>
internal sealed class WorkerHeartbeatReader(JobsDbContext db) : IWorkerHeartbeat
{
    public async Task<WorkerSeen> ReadAsync(CancellationToken cancellationToken)
    {
        var now = await DatabaseTime.NowAsync(db, cancellationToken);
        var seen = await db.WorkerBeats.AsNoTracking().Where(b => b.Id == WorkerBeat.Row).Select(b => (DateTimeOffset?)b.SeenAt).FirstOrDefaultAsync(cancellationToken);
        return new WorkerSeen(now, seen);
    }
}
