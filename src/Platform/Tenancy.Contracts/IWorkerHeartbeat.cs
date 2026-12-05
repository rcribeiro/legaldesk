namespace LegalDesk.Platform.Tenancy.Contracts;

/// <summary>
/// Whether a worker is claiming jobs (ADR-0047 §4, notifications-and-jobs.md §1): each worker instance stamps its own row in the
/// platform schema from its job loop, at most every <see cref="WorkerHeartbeat.Interval"/>, by the database's clock, whatever the number
/// of Tenants. A screen that shows a queued job reads the newest stamp to say truthfully that nobody is picking it up (eyeball test of
/// 2026-12-05: the worker sat on a failed rebuild and issues stayed queued for an hour while the screen said they were being issued).
/// </summary>
public interface IWorkerHeartbeat
{
    /// <summary>Stamps <paramref name="worker"/>'s row now (one statement; an insert the first time).</summary>
    Task StampAsync(string worker, CancellationToken cancellationToken);

    /// <summary>Deletes the rows of workers gone for over a day (each restart is a new instance).</summary>
    Task ForgetGoneAsync(CancellationToken cancellationToken);

    /// <summary>The database's clock and the newest stamp of any worker, in one statement.</summary>
    Task<WorkerSeen> ReadAsync(CancellationToken cancellationToken);
}

/// <summary>When a worker last stamped its heartbeat (null: never), against the database's clock <paramref name="Now"/>.</summary>
public sealed record WorkerSeen(DateTimeOffset Now, DateTimeOffset? SeenAt)
{
    /// <summary>A worker stamped its heartbeat within <see cref="WorkerHeartbeat.RespondingWithin"/>.</summary>
    public bool Responding => SeenAt is { } seen && Now - seen <= WorkerHeartbeat.RespondingWithin;
}

public static class WorkerHeartbeat
{
    /// <summary>How often a worker stamps its row, at most (once per pass of its job loop, which polls every 2 s).</summary>
    public static readonly TimeSpan Interval = TimeSpan.FromSeconds(15);

    /// <summary>A newest stamp older than this means no worker is claiming jobs: eight stamps missed.</summary>
    public static readonly TimeSpan RespondingWithin = TimeSpan.FromMinutes(2);

    public const int WorkerMaxLength = 200;
}
