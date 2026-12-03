using System.Text.Json;
using LegalDesk.Modules.Billing.Application;
using LegalDesk.Modules.Billing.Contracts;
using LegalDesk.Modules.Billing.Domain;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Modules.Billing.Infrastructure;

/// <summary>
/// After the <c>PrebillReadAtScale</c> migration (docs/specs/prebill-review.md §3.1, §3.8.9, §8 step 3), in two passes, each Pre-bill
/// on its own:
/// <list type="number">
/// <item>Every Pre-bill's <c>prebill_payor_total</c> rows the migration backfilled take the Payor's Person, share and own discount
/// from that Pre-bill's snapshot, whatever its state: never from the arrangement as it is now.</item>
/// <item>An open Pre-bill's stored Payor × Matter rows are deleted only once the split computed on read
/// (<see cref="PrebillPayorSplit"/>) reproduces each of them to the cent. A Pre-bill that differs keeps its rows, which its pages go on
/// reading (so a page never shows a split other than the one generated), and raises the Billing Issue <see cref="Mismatch"/> on its
/// arrangement for support; the others are still checked. Pre-bills out of review keep their rows.</item>
/// </list>
/// Runs after every migration of the Tenant schema; once done, both passes find nothing.
/// </summary>
internal static class PrebillPayorAmountRetirement
{
    /// <summary>
    /// A Billing Issue rather than a Data Issue: it is about a Billing record the platform wrote, not a legacy row the Pre-load brought, and
    /// the billing team follows it in Pendências de faturamento with the arrangement's other issues.
    /// </summary>
    public const string Mismatch = "payor-split-mismatch";

    private const string SystemUser = "system";

    public static async Task RunAsync(BillingDbContext db, CancellationToken ct)
    {
        var backfilled = await db.PrebillPayorTotals.AsNoTracking().Where(t => t.Share == null).Select(t => t.PrebillId).Distinct().ToListAsync(ct);
        foreach (var id in backfilled)
        {
            var payors = PrebillSnapshot.Payors(await db.Prebills.AsNoTracking().Where(p => p.Id == id).Select(p => p.Snapshot).FirstAsync(ct));
            foreach (var total in await db.PrebillPayorTotals.Where(t => t.PrebillId == id).ToListAsync(ct))
            {
                total.TakeFromSnapshot(payors.GetValueOrDefault(total.PayorId));
            }

            await db.SaveChangesAsync(ct);
            db.ChangeTracker.Clear();
        }

        var open = await db.Prebills.AsNoTracking()
            .Where(p => PrebillStates.Open.Contains(p.State) && db.PrebillPayorTotals.Any(t => t.PrebillId == p.Id && t.SplitStored))
            .Select(p => new { p.Id, p.Number, p.ArrangementId, p.ClientId }).ToListAsync(ct);
        foreach (var prebill in open)
        {
            var totals = await db.PrebillPayorTotals.Where(t => t.PrebillId == prebill.Id).OrderBy(t => t.PayorPosition).ToListAsync(ct);
            var differs = await FirstDifferenceAsync(db, prebill.Id, totals, ct);
            if (differs is null)
            {
                await using var transaction = await db.Database.BeginTransactionAsync(ct);
                foreach (var total in totals)
                {
                    total.SplitRetired();
                }

                await db.SaveChangesAsync(ct);
                await db.PrebillPayorAmounts.Where(a => a.PrebillId == prebill.Id).ExecuteDeleteAsync(ct);
                await transaction.CommitAsync(ct);
            }
            else
            {
                await RaiseAsync(db, prebill.Number, prebill.ArrangementId, prebill.ClientId, differs.Value, ct);
            }

            db.ChangeTracker.Clear();
        }
    }

    /// <summary>The first section and Payor whose stored row the split on read doesn't reproduce, or null when all match.</summary>
    private static async Task<(Guid MatterId, int Position, int Payor)?> FirstDifferenceAsync(
        BillingDbContext db, Guid prebillId, IReadOnlyList<PrebillPayorTotal> totals, CancellationToken ct)
    {
        var stored = (await db.PrebillPayorAmounts.AsNoTracking().Where(a => a.PrebillId == prebillId).ToListAsync(ct)).ToLookup(a => a.MatterId);
        var lines = (await db.PrebillDiscounts.AsNoTracking().Where(d => d.PrebillId == prebillId).ToListAsync(ct)).ToLookup(d => d.MatterId);
        foreach (var section in await db.PrebillMatters.AsNoTracking().Where(s => s.PrebillId == prebillId).OrderBy(s => s.Position).ToListAsync(ct))
        {
            var split = PrebillPayorSplit.Of(section.FeesGross, [.. lines[section.MatterId]], totals);
            var rows = stored[section.MatterId].GroupBy(a => a.PayorPosition).ToDictionary(g => g.Key, g => (Gross: g.Sum(a => a.Gross), Discounts: g.Sum(a => a.Discounts)));
            for (var p = 0; p < totals.Count; p++)
            {
                if (rows.GetValueOrDefault(totals[p].PayorPosition) != split[p])
                {
                    return (section.MatterId, section.Position, totals[p].PayorPosition);
                }
            }
        }

        return null;
    }

    /// <summary>One issue per Pre-bill, on the Matter where it first differs: an existing one gets the detail as found now; else a new one.</summary>
    private static async Task RaiseAsync(BillingDbContext db, long number, Guid arrangementId, Guid clientId, (Guid MatterId, int Position, int Payor) at, CancellationToken ct)
    {
        var now = DateTimeOffset.UtcNow;
        var today = BillingClock.TodayIn(TimeProvider.System);
        var detail = JsonSerializer.Serialize(new { prebill = number, matterPosition = at.Position, payorPosition = at.Payor });
        // The open one, or this month's (resolved: reopened; dismissed by a User: kept dismissed): never two rows for one key.
        var month = Months.Start(today);
        var current = await db.Issues.Where(i => i.Code == Mismatch && i.MatterId == at.MatterId && i.ItemKind == ItemKind.Fees
            && (i.State == BillingIssueState.Open || i.Month == month)).OrderByDescending(i => i.State == BillingIssueState.Open).FirstOrDefaultAsync(ct);
        if (current is not null)
        {
            current.ReopenedByCheck(arrangementId, detail, now);
        }
        else
        {
            var issue = BillingIssue.RaiseForArrangement(Mismatch, arrangementId, clientId, at.MatterId, today, detail, SystemUser, now, today);
            db.Issues.Add(issue);
            db.IssueEvents.Add(BillingIssueEvent.Record(issue.Id, BillingIssueEventKind.Raised, SystemUser, now));
        }

        await db.SaveChangesAsync(ct);
    }
}
