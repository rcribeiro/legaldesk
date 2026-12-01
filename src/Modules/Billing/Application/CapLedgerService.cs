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
            .Select(a => new { a.CapCurrency, a.Currency, a.CapOverallAmount, a.CapOpeningConsumed, a.CapReserved, a.CarriedBalance })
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
        decimal? remaining = state.CapOverallAmount is { } cap ? Math.Max(cap - (state.CapOpeningConsumed ?? 0m) - state.CapReserved, 0m) : null;
        return new CapLedgerPage(
            state.CapCurrency ?? state.Currency, new CapStateView(state.CapReserved, remaining, state.CarriedBalance),
            page.Select(e => new CapLedgerView(e.Id, e.Kind, e.Amount, e.Currency, e.PrebillId, e.At, e.CreatedBy, e.LegacyId)).ToList(),
            rows.Count > size ? new CapLedgerCursor(page[^1].At, page[^1].Id) : null);
    }
}

public sealed record CapLedgerView(Guid Id, CapLedgerKind Kind, decimal Amount, string Currency, Guid? PrebillId, DateTimeOffset At, string CreatedBy, string? LegacyId);

public sealed record CapLedgerCursor(DateTimeOffset BeforeAt, Guid BeforeId);

public sealed record CapLedgerPage(string Currency, CapStateView State, IReadOnlyList<CapLedgerView> Items, CapLedgerCursor? Next);
