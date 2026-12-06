namespace LegalDesk.Modules.Billing.Application.Invoices;

/// <summary>
/// The points of an issue unit's commit where a test may hold or fail it (invoices.md §3.4.3 item iv). Injected, one per host, so a
/// test's hook reaches only its own host's jobs; production registers <see cref="NoIssueCheckpoints"/>, which does nothing.
/// </summary>
internal interface IIssueCheckpoints
{
    /// <summary>Called at <paramref name="point"/> (<see cref="IssueCheckpoint"/>) for the Pre-bill <paramref name="prebillId"/>.</summary>
    Task AtAsync(string point, Guid prebillId);
}

/// <summary>The checkpoints of <see cref="IIssueCheckpoints"/>.</summary>
internal static class IssueCheckpoint
{
    /// <summary>The unit's rows written, before the commit's transaction and its first lock (the Pre-bill's header).</summary>
    public const string BeforeCommit = "before-commit";

    /// <summary>In the commit transaction, under the Pre-bill's locks, before the series is locked.</summary>
    public const string BeforeTake = "before-take";

    /// <summary>The numbers taken: the series row is locked until the transaction ends.</summary>
    public const string AfterTake = "after-take";

    /// <summary>The counter, the documents and the unit's outcome written, not yet committed (a failure here must keep no number).</summary>
    public const string AfterSave = "after-save";

    /// <summary>Committed (a failure here is a run that died after the commit: the retry must report the unit issued).</summary>
    public const string AfterCommit = "after-commit";

    /// <summary>A chunk of Issuance rows about to be written (step 3), outside any Pre-bill lock.</summary>
    public const string BeforeRows = "before-rows";

    /// <summary>A chunk of Issuance rows written under its fence, not yet committed: the Issuance's row is held.</summary>
    public const string InRows = "in-rows";

    /// <summary><i>Reemitir</i>: the new number taken, its series row held, nothing saved (invoices.md §3.7.5).</summary>
    public const string ReissueAfterTake = "reissue-after-take";

    /// <summary><i>Reemitir</i>: both Invoices and their events saved, not yet committed (a failure here must keep no number).</summary>
    public const string ReissueAfterSave = "reissue-after-save";

    /// <summary>A cancel holds levels 1, 2, 2a, 3 and 8 of the Pre-bill, before it reads the Cap Ledger.</summary>
    public const string CancelLocked = "cancel-locked";

    /// <summary>A failing unit holds the Pre-bill's header and the Issuance's row, before its rows are deleted.</summary>
    public const string FailLocked = "fail-locked";
}

internal sealed class NoIssueCheckpoints : IIssueCheckpoints
{
    public Task AtAsync(string point, Guid prebillId) => Task.CompletedTask;
}

/// <summary>
/// A run of the <c>invoice-issue</c> job that outlived its lease met an Issuance a newer run owns (invoices.md §3.4.3 item i). It stops
/// at once, writing nothing; the job's outcome is the newer run's (the runner ignores a run whose lease was lost).
/// </summary>
internal sealed class IssueFencedException(Guid issuanceId, int attempt) : Exception($"Issuance {issuanceId} belongs to a newer run than attempt {attempt}.");
