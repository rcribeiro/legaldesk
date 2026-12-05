namespace LegalDesk.Modules.Billing.Domain;

/// <summary>
/// Whether an issue unit may be dated forward at its commit or resume (invoices.md §3.4.3 item ii, §3.4.4). A Draft Invoice always may:
/// it has no fiscal effect. An Invoice may only within the month it was dated in; into a new month it is refused
/// <c>issue-date-changed</c> and issued again by a User. <b>Provisional</b> (owner and Domain Expert to confirm, §7): answer (b). If the
/// answer is (a), re-date across months too, this method returns true for every document; nothing else changes.
/// </summary>
public static class IssueDateRule
{
    public static bool MayRedate(SeriesDocument document, DateOnly from, DateOnly to) =>
        document == SeriesDocument.Draft || (from.Year == to.Year && from.Month == to.Month);
}
