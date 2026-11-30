namespace LegalDesk.Platform.Jobs.Application;

/// <summary>Operations settings of the worker's job runner (configuration section <c>Jobs</c>).</summary>
public sealed class JobsOptions
{
    public const string Section = "Jobs";

    /// <summary>Jobs one worker runs at once, across all Tenants and kinds (ADR-0048 §6: 8).</summary>
    public int WorkerConcurrency { get; set; } = 8;

    /// <summary>
    /// Further slots only for light kinds (<see cref="Contracts.JobLimits.Light"/>, e.g. notification e-mails), so a worker busy with
    /// long Exports still sends e-mails.
    /// </summary>
    public int ReservedConcurrency { get; set; } = 2;

    /// <summary>How often an idle worker looks for queued jobs.</summary>
    public TimeSpan PollInterval { get; set; } = TimeSpan.FromSeconds(2);

    /// <summary>A running job's lease; renewed every <see cref="LeaseRenewal"/>. A worker that dies lets it expire (ADR-0047 §4).</summary>
    public TimeSpan LeaseDuration { get; set; } = TimeSpan.FromSeconds(60);

    public TimeSpan LeaseRenewal { get; set; } = TimeSpan.FromSeconds(15);

    /// <summary>How often a running job's worker checks whether someone asked to cancel it.</summary>
    public TimeSpan CancelCheck { get; set; } = TimeSpan.FromSeconds(3);

    /// <summary>Waits before the second, third... run of a job that failed for a technical reason (ADR-0047 §5).</summary>
    public IReadOnlyList<TimeSpan> Backoff { get; set; } = [TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(30), TimeSpan.FromMinutes(2)];

    /// <summary>How long the Tenant list is kept before it is read again from the catalog.</summary>
    public TimeSpan TenantListFor { get; set; } = TimeSpan.FromSeconds(30);
}
