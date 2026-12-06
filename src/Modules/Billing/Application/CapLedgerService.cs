using LegalDesk.Modules.Billing.Domain;
using LegalDesk.Modules.Billing.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Modules.Billing.Application;

/// <summary>
/// An arrangement's Cap Ledger, newest first, keyset after (at, id) (billing-methods-m3.md §3.6, §4: 50 a page, budget
/// <c>billing-arrangements.cap-ledger</c>). Emission and the Pre-load write it; nothing here changes it.
/// </summary>
internal sealed class CapLedgerService(BillingDbContext db)
{
    public const int MaxPageSize = 200;

    /// <summary>Null when the arrangement doesn't exist.</summary>
    public async Task<CapLedgerPage?> ListAsync(Guid arrangementId, DateTimeOffset? beforeAt, Guid? beforeId, int pageSize, CancellationToken ct)
    {
        var state = await db.Arrangements.AsNoTracking().IgnoreAutoIncludes().Where(a => a.Id == arrangementId)
            .Select(a => new { a.CapCurrency, a.Currency, a.CapOverallAmount, a.CapOpeningConsumed, a.CapLegacyConsumed, a.CapsFromPreload, a.CapReserved, a.CarriedBalance })
            .FirstOrDefaultAsync(ct);
        if (state is null)
        {
            return null;
        }

        var size = Math.Clamp(pageSize, 1, MaxPageSize);
        var query = db.CapLedger.AsNoTracking().Where(e => e.ArrangementId == arrangementId);
        if (beforeAt is { } at && beforeId is { } id)
        {
            query = query.Where(e => e.At < at || (e.At == at && e.Id.CompareTo(id) < 0));
        }

        var rows = await query.OrderByDescending(e => e.At).ThenByDescending(e => e.Id).Take(size + 1).ToListAsync(ct);
        var page = rows.Take(size).ToList();
        return new CapLedgerPage(
            state.CapCurrency ?? state.Currency,
            CapStateView.Of(state.CapOverallAmount, state.CapOpeningConsumed, state.CapLegacyConsumed, state.CapsFromPreload, state.CapReserved, state.CarriedBalance),
            page.Select(e => new CapLedgerView(e.Id, e.Kind, e.Amount, e.Currency, e.PrebillId, e.At, e.CreatedBy, e.LegacyId)).ToList(),
            rows.Count > size ? new CapLedgerCursor(page[^1].At, page[^1].Id) : null);
    }
}

public sealed record CapLedgerView(Guid Id, CapLedgerKind Kind, decimal Amount, string Currency, Guid? PrebillId, DateTimeOffset At, string CreatedBy, string? LegacyId);

public sealed record CapLedgerCursor(DateTimeOffset BeforeAt, Guid BeforeId);

public sealed record CapLedgerPage(string Currency, CapStateView State, IReadOnlyList<CapLedgerView> Items, CapLedgerCursor? Next);

/// <summary>
/// Emission's and cancellation's writes to the Cap Ledger (billing-methods-m3.md §3.4-3.6): the rows, and the arrangement's running sums
/// moved by the same amounts in one set-based statement, in the caller's transaction. Relative updates (<c>cap_reserved + x</c>) under the
/// arrangement's row lock, so a cancellation and a unit never lose each other's change; the arrangement's <c>Version</c> is the Users' and
/// isn't touched (an edit open on the arrangement form doesn't conflict with a Pre-bill).
/// </summary>
internal static class CapLedgerWrites
{
    public static async Task ApplyAsync(BillingDbContext db, Guid arrangementId, IReadOnlyList<CapLedgerEntry> entries, CancellationToken ct)
    {
        if (entries.Count == 0)
        {
            return;
        }

        db.CapLedger.AddRange(entries);
        var reserved = entries.Where(e => e.Kind is CapLedgerKind.Reserve or CapLedgerKind.Release).Sum(e => e.Amount);
        var carried = entries.Where(e => e.Kind is CapLedgerKind.Carry or CapLedgerKind.Draw).Sum(e => e.Amount);
        await db.Arrangements.Where(a => a.Id == arrangementId).ExecuteUpdateAsync(s => s
            .SetProperty(a => a.CapReserved, a => a.CapReserved + reserved)
            .SetProperty(a => a.CarriedBalance, a => a.CarriedBalance + carried), ct);
    }

    /// <summary>
    /// The rows that undo what a cancelled Pre-bill moved: its net reservation given back as a Release, its net carry and draw each written
    /// again with the opposite sign (the ledger is append-only; billing-methods-m3.md §3.5, SISJURI <c>pdatualiza_lanc_fatura</c>, ATU:7663-7708).
    /// </summary>
    public static IReadOnlyList<CapLedgerEntry> Reversal(Guid prebillId, IReadOnlyList<CapLedgerEntry> moved, string user, DateTimeOffset now)
    {
        var rows = new List<CapLedgerEntry>();
        // Consume and Unconsume rows moved nothing (the reservation they record is already counted): the reversal of an invoiced or
        // corrected Pre-bill (invoices.md §3.7.5) gives back the reservation itself.
        foreach (var group in moved.Where(e => e.Kind is not (CapLedgerKind.Consume or CapLedgerKind.Unconsume))
                     .GroupBy(e => (e.ArrangementId, e.Currency, Kind: e.Kind == CapLedgerKind.Release ? CapLedgerKind.Reserve : e.Kind)))
        {
            var net = group.Sum(e => e.Amount);
            if (net != 0m)
            {
                var kind = group.Key.Kind == CapLedgerKind.Reserve ? CapLedgerKind.Release : group.Key.Kind;
                rows.Add(CapLedgerEntry.Create(group.Key.ArrangementId, prebillId, kind, -net, group.Key.Currency, user, now));
            }
        }

        return rows;
    }
}
