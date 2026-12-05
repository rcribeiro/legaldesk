namespace LegalDesk.Modules.Billing.Domain;

/// <summary>
/// Whether an issue unit may be dated forward at its commit or resume (invoices.md §3.4.3 item ii, §3.4.4). A Draft Invoice always may:
/// it has no fiscal effect. An Invoice may only within the month it was dated in; into a new month it is refused
/// <c>issue-date-changed</c> and issued again by a User. Decided by the owner on 2026-12-05 (§7 Q1 (b)): SISJURI dates an invoice today
/// when the firm does not use its month closing (<c>UTILFECHAMENTOFAT = 'N'</c>), so the month it is issued in is the month it carries.
/// </summary>
public static class IssueDateRule
{
    public static bool MayRedate(SeriesDocument document, DateOnly from, DateOnly to) =>
        document == SeriesDocument.Draft || (from.Year == to.Year && from.Month == to.Month);
}
