namespace LegalDesk.Modules.Billing.Application.Invoices;

/// <summary>
/// The issue date a commit may write (invoices.md §3.4.3 item ii, §3.4.4, §3.7.5 (vi)), evaluated holding every series row it numbers in,
/// with the database clock read after the take: one rule for the issue commit and for <i>Reemitir</i>, so the two cannot drift.
/// <list type="bullet">
/// <item><c>required</c> = the latest of the series' last issue dates, today by this host and today by the database: a higher number
/// never has an earlier date, and a host whose clock runs behind never dates into the previous day or month.</item>
/// <item>A date past the database's day five minutes from now is refused <see cref="DraftInvoiceIssuer.ClockAhead"/> (a host running
/// ahead never pushes a series into tomorrow).</item>
/// <item>A date below <c>required</c> is refused <see cref="DraftInvoiceIssuer.IssueDateChanged"/> with <c>required</c>: the caller may date
/// forward only when <see cref="Domain.IssueDateRule.MayRedate"/> allows it (an Invoice never into another month, §7 Q1 (b)).</item>
/// </list>
/// </summary>
internal static class IssueDating
{
    /// <param name="dated">The date fixed before the locks.</param>
    /// <param name="seriesDates">The last issue date of every series row the commit holds.</param>
    /// <param name="hostToday">Today in the Tenant's time zone by this host's clock.</param>
    /// <param name="databaseToday">Today by the database's clock, read after the take.</param>
    /// <param name="databaseLimit">The database's day five minutes from now (<see cref="DraftInvoiceIssuer.ClockAheadTolerance"/>).</param>
    public static (string? Refusal, DateOnly Required) Check(
        DateOnly dated, IEnumerable<DateOnly?> seriesDates, DateOnly hostToday, DateOnly databaseToday, DateOnly databaseLimit)
    {
        var required = seriesDates.OfType<DateOnly>().Append(hostToday).Append(databaseToday).Max();
        var date = dated > required ? dated : required;
        return date > databaseLimit ? (DraftInvoiceIssuer.ClockAhead, required)
            : dated < required ? (DraftInvoiceIssuer.IssueDateChanged, required)
            : (null, required);
    }
}
