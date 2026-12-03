namespace LegalDesk.Modules.Billing.Application.Prebills;

/// <summary>
/// The section review's limits and test seams, one instance per host (a singleton): a test registers its own and sets it, so no test
/// changes another's behaviour through a static.
/// </summary>
public sealed class PrebillReviewOptions
{
    /// <summary>
    /// The most lines one bulk conclusion marks Reviewed in the request (prebill-review §4: about 30,000 lines take a few seconds);
    /// more waits for the background bulk of plan step 11.
    /// </summary>
    public int MaxBulkConcludeLines { get; set; } = 30_000;

    /// <summary>Tests only: runs inside a section act's transaction, after its section's lock and writes, before the totals row (level 8).</summary>
    public Func<Guid, bool, Task>? BeforeTotals { get; set; }

    /// <summary>Tests only: runs when an instruction write has passed its unlocked check, before it locks its sections.</summary>
    public Func<Guid, Task>? BeforeInstructionLock { get; set; }
}
