namespace LegalDesk.Modules.Billing.Contracts;

/// <summary>How an Invoice is being cancelled (docs/specs/invoices.md §3.7.5), as an <see cref="IInvoiceCancelGuard"/> is asked.</summary>
public static class InvoiceCancelWays
{
    /// <summary><i>Reemitir</i>: replaced by a new Invoice with the same amounts.</summary>
    public const string Reissued = "reissued";

    /// <summary><i>Cancelar e corrigir</i>: its Pre-bill goes back for adjustment.</summary>
    public const string Corrected = "corrected";

    /// <summary><i>Cancelar e liberar lançamentos</i>: its Pre-bill is cancelled and its items released.</summary>
    public const string Released = "released";
}

/// <summary>
/// A module that must refuse an Invoice cancel registers one (docs/specs/invoices.md §3.7, §3.11, §3.12, §3.7.5): Receivables when a payment
/// is recorded (<c>invoice-has-receipts</c>), the NFS-e module when a valid NFS-e exists (<c>invoice-has-service-tax-invoice</c>). Billing
/// asks every registered guard inside the act's transaction, <b>holding the Invoices' rows</b> (level 2a of prebill-review §3.8.8), for
/// <i>Reemitir</i> and both cancels. The contract for the guard's owner: whatever makes it refuse (a receipt, an NFS-e) is recorded holding
/// the same Invoice row (<c>SELECT … FOR UPDATE</c> on <c>invoice</c>), so it can never commit between the guard and the cancel. None is
/// registered in M5.
/// </summary>
public interface IInvoiceCancelGuard
{
    /// <summary>The refusal code (a 409 the screens word), or null to allow. <paramref name="way"/> is one of <see cref="InvoiceCancelWays"/>.</summary>
    Task<string?> RefuseAsync(IReadOnlyList<Guid> invoiceIds, string way, CancellationToken cancellationToken);
}
