namespace LegalDesk.Platform.Tenancy.Domain;

/// <summary>
/// One worker instance's heartbeat in the platform schema (<c>worker_heartbeat</c>, <see cref="Contracts.IWorkerHeartbeat"/>): written by
/// SQL only (the database's clock); mapped so the migrations create it. Diagnostics only; no job depends on it.
/// </summary>
public sealed class WorkerBeat
{
    private WorkerBeat()
    {
        WorkerId = "";
    }

    /// <summary>The worker instance: host and process.</summary>
    public string WorkerId { get; private set; }

    /// <summary>The database's clock at its last stamp.</summary>
    public DateTimeOffset SeenAt { get; private set; }
}
