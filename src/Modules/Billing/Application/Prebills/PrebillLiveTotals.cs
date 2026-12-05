using LegalDesk.Modules.Billing.Domain;
using LegalDesk.Modules.Billing.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Modules.Billing.Application.Prebills;

/// <summary>
/// A Pre-bill's amounts, lines and minutes as they are now (docs/specs/prebill-review.md §3.1, §3.8.2): read only from its
/// <c>prebill_totals</c> row, which every edit changes by difference (review edits, Edit Total, set-billable, set-billed-as, cuts) and
/// the re-spread sets from the whole Pre-bill. The <c>prebill</c> header has no amounts: edits never lock it (§3.8.8). Every reader of a
/// Pre-bill's totals goes through here, so the summary, the list, the export and the integrity check agree.
/// </summary>
internal sealed class PrebillLiveTotals(BillingDbContext db)
{
    /// <summary>
    /// These Pre-bills, each with its totals row joined by key (a left join in the same query, so it adds no round trip). A Pre-bill
    /// without one (emission always writes it with the header) has <see cref="PrebillWithTotals.Totals"/> null and reads as zero.
    /// Order after the join: the join keeps no order.
    /// </summary>
    public static IQueryable<PrebillWithTotals> Join(BillingDbContext context, IQueryable<Prebill> prebills) =>
        from p in prebills
        join t0 in context.PrebillTotals.AsNoTracking() on p.Id equals t0.PrebillId into ts
        from t in ts.DefaultIfEmpty()
        select new PrebillWithTotals { Prebill = p, Totals = t };

    /// <inheritdoc cref="Join(BillingDbContext, IQueryable{Prebill})"/>
    public IQueryable<PrebillWithTotals> Join(IQueryable<Prebill> prebills) => Join(db, prebills);

    /// <summary>One Pre-bill's totals row now, by key (one query, not tracked); null when it has none. <see cref="Amounts"/> gives what the summary shows.</summary>
    public Task<PrebillTotalsRow?> GetAsync(Guid prebillId, CancellationToken ct) =>
        db.PrebillTotals.AsNoTracking().FirstOrDefaultAsync(t => t.PrebillId == prebillId, ct);

    /// <summary>The summary's and the export's amounts from a totals row (zeros without one).</summary>
    public static PrebillTotals Amounts(PrebillTotalsRow? t) =>
        t is null ? new PrebillTotals(0m, 0m, 0m, 0m, 0m) : new PrebillTotals(t.FeesGross, t.Discounts, t.FeesNet, t.Expenses, t.Total);
}

/// <summary>A Pre-bill and its live totals row (<see cref="PrebillLiveTotals"/>); a class with settable members, so EF composes it.</summary>
internal sealed class PrebillWithTotals
{
    public required Prebill Prebill { get; init; }
    public PrebillTotalsRow? Totals { get; init; }
}
