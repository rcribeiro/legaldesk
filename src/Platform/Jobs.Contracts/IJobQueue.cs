namespace LegalDesk.Platform.Jobs.Contracts;

/// <summary>
/// The current Tenant's queue of background jobs (ADR-0047 §4). A job is one unit of work of one kind (an Export, an e-mail, later a
/// Pre-bill Batch's unit) about one subject (the record that holds the work's own state, e.g. the Export). The worker claims queued
/// jobs with a lease, runs them through the kind's <see cref="IJobHandler"/>, retries technical failures and lets the requester cancel.
/// </summary>
public interface IJobQueue
{
    /// <summary>Queues a job; the worker picks it up within seconds. Returns the job's id.</summary>
    Task<Guid> EnqueueAsync(string kind, Guid subjectId, string requestedBy, CancellationToken cancellationToken);

    /// <summary>Queues a job that no worker claims for <paramref name="delay"/> from the database's time (a backoff). Returns the job's id.</summary>
    Task<Guid> EnqueueAsync(string kind, Guid subjectId, string requestedBy, TimeSpan delay, CancellationToken cancellationToken);

    /// <summary>
    /// Queues one job per subject in the caller's <paramref name="transaction"/> (one save): they exist only if it commits, so a
    /// request and its job are written together. The transaction must be on the current Tenant's schema (a connection of one of its
    /// module contexts): the jobs go in that schema's queue. Returns the jobs' ids in the subjects' order.
    /// </summary>
    Task<IReadOnlyList<Guid>> EnqueueManyAsync(
        string kind, IReadOnlyList<Guid> subjectIds, string requestedBy, System.Data.Common.DbTransaction transaction, CancellationToken cancellationToken);

    /// <summary>Whether a job of <paramref name="kind"/> about <paramref name="subjectId"/> is queued or running.</summary>
    Task<bool> ActiveForSubjectAsync(string kind, Guid subjectId, CancellationToken cancellationToken);

    /// <summary>
    /// Cancels a job: a queued one at once (<see cref="JobCancel.Canceled"/>), a running one when its handler next checks its
    /// cancellation token (<see cref="JobCancel.Requested"/>; the handler's <see cref="IJobHandler.EndedAsync"/> then runs).
    /// </summary>
    Task<JobCancel> CancelAsync(Guid jobId, CancellationToken cancellationToken);

    /// <summary>How many jobs of <paramref name="kind"/> are queued or running for <paramref name="requestedBy"/> (per-User limits).</summary>
    Task<int> ActiveCountAsync(string kind, string requestedBy, CancellationToken cancellationToken);
}

public enum JobCancel
{
    /// <summary>The job was queued and will never run.</summary>
    Canceled,

    /// <summary>The job is running; it stops at its next check.</summary>
    Requested,

    /// <summary>The job had already ended (or doesn't exist).</summary>
    Ended,
}

/// <summary>
/// Runs the jobs of one kind. Registered with <c>AddJobHandler&lt;T&gt;()</c>; resolved in a scope acting for the job's Tenant.
/// A handler is idempotent: a job may run again from the start after a worker died (its lease expired) or after a technical failure.
/// </summary>
public interface IJobHandler
{
    /// <summary>The kind it runs, e.g. <c>export</c>.</summary>
    string Kind { get; }

    JobLimits Limits { get; }

    /// <summary>
    /// Does the work. Returning means success. Throw <see cref="JobFailedException"/> for a failure that a retry can't fix; any
    /// other exception is a technical failure, retried up to <see cref="JobLimits.MaxAttempts"/> with backoff. The token is canceled
    /// when the requester cancels, the job times out, the lease is lost or the worker stops: stop promptly and leave nothing half-done.
    /// </summary>
    Task RunAsync(JobRun run, CancellationToken cancellationToken);

    /// <summary>
    /// The job ended without success (failed after its retries, failed for good, timed out or canceled): record it on the subject.
    /// Not called on success (the handler did that in <see cref="RunAsync"/>) nor when the worker stops (the job runs again later).
    /// </summary>
    Task EndedAsync(JobEnd end, CancellationToken cancellationToken);
}

/// <summary>
/// The limits of a job kind. <paramref name="PerTenant"/>: how many may run at once for one Tenant, across all workers (a soft cap: two
/// workers claiming at the same instant may pass it by one). <paramref name="Timeout"/>: a run longer than this fails with
/// <c>timeout</c>. <paramref name="MaxAttempts"/>: runs before a technical failure is final. <paramref name="Light"/>: short jobs
/// (e-mails) that may also use the worker's reserved slots, so long jobs never hold them up.
/// </summary>
public sealed record JobLimits(int PerTenant, TimeSpan Timeout, int MaxAttempts = 3, bool Light = false);

/// <summary>One run of a job: its <paramref name="Attempt"/> counts from 1.</summary>
public sealed record JobRun(Guid JobId, Guid SubjectId, int Attempt, string RequestedBy);

/// <summary>How a job ended without success, with the error code stored on the job (e.g. <c>timeout</c>, <c>permission-lost</c>).</summary>
public sealed record JobEnd(Guid JobId, Guid SubjectId, JobOutcome Outcome, string ErrorCode);

public enum JobOutcome
{
    Failed,
    TimedOut,
    Canceled,
}

/// <summary>A failure a retry can't fix (e.g. the requester lost the Permission); the job fails at once with <see cref="Code"/>.</summary>
public sealed class JobFailedException(string code, string? message = null) : Exception(message ?? code)
{
    public string Code { get; } = code;
}

/// <summary>
/// Work the worker runs for every Tenant at an interval (clean-up of expired files and old notifications). It runs at most once per
/// interval per worker, in a scope acting for the Tenant; with several workers it may run more often, so it must be idempotent.
/// </summary>
public interface IPeriodicJob
{
    string Name { get; }

    TimeSpan Interval { get; }

    Task RunAsync(CancellationToken cancellationToken);
}
