namespace LegalDesk.Modules.TimeExpense.Contracts;

/// <summary>
/// How far Time &amp; Expense got applying a Pre-bill's item-status generation (docs/specs/invoices.md §3.4.1), for the screens that
/// wait on it: one row by key.
/// </summary>
public interface IPrebillItemProgress
{
    /// <summary>The generation being (or last) applied to the Pre-bill's entries, or null before the first.</summary>
    Task<PrebillItemApplied?> GetAsync(Guid prebillId, CancellationToken cancellationToken);
}

/// <summary>
/// <paramref name="Applied"/> of the Pre-bill's <paramref name="Total"/> time lines went through generation <paramref name="Generation"/>;
/// <paramref name="Finished"/> once every one did.
/// </summary>
public sealed record PrebillItemApplied(int Generation, string Target, int Applied, int Total, bool Finished);
