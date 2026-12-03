namespace LegalDesk.Platform.Jobs.Domain;

/// <summary>
/// One background job in the Tenant's queue (<c>worker_job</c>, ADR-0047 §4). The worker changes its state only with conditional
/// updates (claim, renew, finish) that test the state and the lease owner, the same SQL on PostgreSQL and Oracle (ADR-0026), so two
/// workers never run the same job and a worker that lost its lease can't overwrite the new owner's state.
/// </summary>
public sealed class Job
{
    public const int KindMaxLength = 60;
    public const int CodeMaxLength = 60;

    private Job()
    {
        Kind = RequestedBy = "";
    }

    public Guid Id { get; private set; }

    /// <summary>Which <see cref="Contracts.IJobHandler"/> runs it, e.g. <c>export</c>.</summary>
    public string Kind { get; private set; }

    /// <summary>The record the work is about (the Export, the notification), which keeps the work's own state.</summary>
    public Guid SubjectId { get; private set; }

    public string RequestedBy { get; private set; }

    public JobState State { get; private set; }

    /// <summary>Runs started so far (a lease that expired counts as one).</summary>
    public int Attempts { get; private set; }

    public DateTimeOffset QueuedAt { get; private set; }

    /// <summary>A queued job is not claimed before this moment (retry backoff).</summary>
    public DateTimeOffset NextAttemptAt { get; private set; }

    public DateTimeOffset? StartedAt { get; private set; }

    public DateTimeOffset? FinishedAt { get; private set; }

    /// <summary>The worker running it (host and process), while Running; for diagnostics.</summary>
    public string? LeaseOwner { get; private set; }

    /// <summary>
    /// The run that holds the lease, new at each claim. Renewing and finishing test it, so a run whose lease expired (and was
    /// claimed again) can never change the new run's job, even in the same process.
    /// </summary>
    public Guid? LeaseToken { get; private set; }

    /// <summary>A Running job whose lease expired is claimed again by any worker: its worker died.</summary>
    public DateTimeOffset? LeaseExpiresAt { get; private set; }

    /// <summary>Someone asked to cancel the running job; its worker stops it at the next renewal.</summary>
    public bool CancelRequested { get; private set; }

    public string? ErrorCode { get; private set; }

    /// <param name="notBefore">No worker claims it before then (a backoff); earlier than <paramref name="now"/> means at once.</param>
    public static Job Queue(string kind, Guid subjectId, string requestedBy, DateTimeOffset now, DateTimeOffset notBefore = default) => new()
    {
        Id = Guid.CreateVersion7(now),
        Kind = kind,
        SubjectId = subjectId,
        RequestedBy = requestedBy,
        State = JobState.Queued,
        QueuedAt = now,
        NextAttemptAt = notBefore > now ? notBefore : now,
    };
}

/// <summary>Stored as text, with a CHECK constraint (integrity only, ADR-0003).</summary>
public enum JobState
{
    Queued,
    Running,
    Succeeded,
    Failed,
    Canceled,
}
