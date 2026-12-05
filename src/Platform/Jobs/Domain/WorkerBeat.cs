namespace LegalDesk.Platform.Jobs.Domain;

/// <summary>
/// The Tenant's worker heartbeat (<c>worker_heartbeat</c>): one row, stamped by every worker that visits the Tenant's queue
/// (<see cref="Contracts.IWorkerHeartbeat"/>). Diagnostics only; no job depends on it.
/// </summary>
public sealed class WorkerBeat
{
    /// <summary>The single row's key.</summary>
    public const int Row = 1;

    public const int WorkerMaxLength = 200;

    private WorkerBeat()
    {
        Worker = "";
    }

    public int Id { get; private set; }

    /// <summary>The database's clock when a worker last stamped it.</summary>
    public DateTimeOffset SeenAt { get; private set; }

    /// <summary>The worker that stamped it (host and process).</summary>
    public string Worker { get; private set; }

    public static WorkerBeat Stamp(DateTimeOffset now, string worker) => new() { Id = Row, SeenAt = now, Worker = Truncate(worker) };

    public static string Truncate(string worker) => worker.Length <= WorkerMaxLength ? worker : worker[..WorkerMaxLength];
}
