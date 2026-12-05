namespace LegalDesk.Modules.Billing.Contracts;

/// <summary>
/// Which items a platform Pre-bill holds (#331 review; ADR-0017): a Pre-load re-run never rewrites a Time Entry that one of our
/// Pre-bills holds or our Invoices billed, since the Pre-bill's line keeps a mirror of its facts and the entry is locked by it. The
/// legacy <c>OnPreBill</c> flag can't tell ours from LegalDesk 12's, so Time &amp; Expense asks Billing.
/// </summary>
public interface IPlatformPrebillItems
{
    /// <summary>
    /// Of <paramref name="itemIds"/> (Time Entry ids), those on a Pre-bill in any state but Canceled. One indexed query per 500 ids
    /// (<c>prebill_line.source_id</c>).
    /// </summary>
    Task<IReadOnlySet<Guid>> HeldAsync(IReadOnlyCollection<Guid> itemIds, CancellationToken cancellationToken);
}
