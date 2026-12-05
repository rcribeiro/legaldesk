namespace LegalDesk.Platform.Jobs.Contracts;

/// <summary>
/// Whether the worker is visiting this Tenant's queue (ADR-0047 §4): the worker stamps the Tenant's heartbeat every
/// <see cref="WorkerHeartbeat.Interval"/>, so a screen that shows a queued job can say truthfully that nobody is picking it up
/// (eyeball test of 2026-12-05: the worker sat on a failed rebuild and issues stayed queued for an hour while the screen waited).
/// </summary>
public interface IWorkerHeartbeat
{
    /// <summary>The database's clock now and when a worker last visited the Tenant's queue (null: never).</summary>
    Task<WorkerSeen> ReadAsync(CancellationToken cancellationToken);
}

/// <summary>When a worker last stamped the Tenant's heartbeat, against the database's clock <paramref name="Now"/>.</summary>
public sealed record WorkerSeen(DateTimeOffset Now, DateTimeOffset? SeenAt)
{
    /// <summary>A worker stamped the heartbeat within <see cref="WorkerHeartbeat.RespondingWithin"/>.</summary>
    public bool Responding => SeenAt is { } seen && Now - seen <= WorkerHeartbeat.RespondingWithin;
}

public static class WorkerHeartbeat
{
    /// <summary>How often a worker stamps each Tenant's heartbeat.</summary>
    public static readonly TimeSpan Interval = TimeSpan.FromSeconds(15);

    /// <summary>
    /// A heartbeat older than this means no worker is visiting the queue: eight stamps missed, room for a slow periodic job before it
    /// in the same loop.
    /// </summary>
    public static readonly TimeSpan RespondingWithin = TimeSpan.FromMinutes(2);
}
