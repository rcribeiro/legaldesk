using LegalDesk.Modules.Billing.Domain;
using LegalDesk.Modules.Billing.Infrastructure;
using LegalDesk.Platform.Tenancy.Contracts;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Modules.Billing.Application;

/// <summary>Why numbers could not be taken: <c>no-series</c> (none fits, or it is inactive) or <c>series-exhausted</c> (ceiling reached).</summary>
public sealed record NumberingRefusal(string Code, Guid? SeriesId);

/// <summary>
/// Gapless allocation (docs/specs/invoices.md §3.3): called inside the transaction that also writes the documents (the Issuance's
/// last one, §3.4 step 6), so a rollback undoes the counter and no number is lost. The series row is locked first, by a no-op
/// update (portable, as <c>PrebillLocks.ArrangementAsync</c>), and held only until that transaction ends. Several series are locked
/// in (office, document, kind) order: level 9 of the lock order (prebill-review §3.8.8 as amended by invoices.md §1).
/// </summary>
internal static class InvoiceNumbering
{
    /// <summary>
    /// Takes <paramref name="count"/> consecutive numbers of the office's series for <paramref name="choice"/>. The caller owns the
    /// transaction and calls <c>SaveChangesAsync</c> with its documents; nothing is saved here.
    /// </summary>
    public static async Task<(IReadOnlyList<long> Numbers, InvoiceNumberingSeries? Series, NumberingRefusal? Refusal)> TakeAsync(
        BillingDbContext db, Guid officeId, SeriesChoiceInput choice, int count, string user, DateTimeOffset now, CancellationToken ct)
    {
        if (db.Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException("Invoice numbers are taken only inside the transaction that writes the documents.");
        }

        var kinds = await db.InvoiceSeries.AsNoTracking()
            .Where(s => s.OfficeId == officeId && s.Document == choice.Document && s.Active)
            .Select(s => s.Kind).ToListAsync(ct);
        if (InvoiceSeries.Choose(choice with { ActiveKinds = kinds }) is not { } kind)
        {
            return ([], null, new("no-series", null));
        }

        // Lock the row, waiting at most 5 s (PostgreSQL: the transaction's lock_timeout; Oracle: FOR UPDATE WAIT 5, as PrebillLocks),
        // then read it fresh (the tracked copy, if any, is replaced by the locked values). A wait that times out throws; the Issuance
        // step that calls this maps it to "busy" (PrebillLocks.IsLockTimeout).
        if (db.IsOracle())
        {
            var id = await db.InvoiceSeries.AsNoTracking()
                .Where(s => s.OfficeId == officeId && s.Document == choice.Document && s.Kind == kind).Select(s => s.Id).FirstAsync(ct);
            await db.Database.ExecuteSqlAsync($"SELECT ID FROM INVOICE_SERIES WHERE ID = {id} FOR UPDATE WAIT 5", ct);
        }
        else
        {
            await db.Database.ExecuteSqlRawAsync("SET LOCAL lock_timeout = '5s'", ct);
            await db.InvoiceSeries.Where(s => s.OfficeId == officeId && s.Document == choice.Document && s.Kind == kind)
                .ExecuteUpdateAsync(u => u.SetProperty(s => s.UpdatedAt, s => s.UpdatedAt), ct);
        }

        var series = await db.InvoiceSeries.Include(s => s.Reserved)
            .FirstAsync(s => s.OfficeId == officeId && s.Document == choice.Document && s.Kind == kind, ct);
        // ReloadAsync refreshes the series' own columns, not a tracked Reserved collection: callers pass a fresh context (the
        // Issuance's last transaction), so the Include above is the only read of the ranges.
        await db.Entry(series).ReloadAsync(ct);
        if (!series.Active)
        {
            return ([], series, new("no-series", series.Id));
        }

        var allocation = series.Take(count, user, now);
        if (allocation.Exhausted(count))
        {
            return ([], series, new("series-exhausted", series.Id));
        }

        return (allocation.Numbers, series, null);
    }
}
