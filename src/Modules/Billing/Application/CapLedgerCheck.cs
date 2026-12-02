using System.Text.Json;
using LegalDesk.Modules.Billing.Contracts;
using LegalDesk.Modules.Billing.Domain;
using LegalDesk.Modules.Billing.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Modules.Billing.Application;

/// <summary>
/// The nightly check of the running cap amounts (billing-methods-m3.md §4 "Nightly recompute"): each arrangement's <c>cap_reserved</c> and
/// <c>carried_balance</c> against the sums of its Cap Ledger. A difference is never fixed silently: it raises the Billing Issue
/// <see cref="Mismatch"/> on the arrangement (both values in its detail) for support to look into, and an arrangement that adds up again
/// resolves it. Keyset pages of <see cref="PageSize"/> arrangements that have ledger rows or non-zero amounts; per page one statement reads
/// the stored amounts and the ledger sums together (correlated sums by the ledger's index <c>(arrangement_id, at, id)</c>), so a Pre-bill
/// committing meanwhile is seen whole or not at all; memory one page. Writes only on a difference or a resolution.
/// </summary>
internal sealed class CapLedgerCheck(BillingDbContext db, BillingClock clock)
{
    public const string Mismatch = "cap-ledger-mismatch";
    public const string SystemUser = "system";
    public const int PageSize = 1000;

    public async Task<CapLedgerCheckResult> CheckAsync(CancellationToken ct)
    {
        var now = clock.Now;
        var today = clock.Today;
        // The open mismatches (a handful at most): resolved when their arrangement adds up again.
        var open = await db.Issues.Where(i => i.Code == Mismatch && i.State == BillingIssueState.Open).ToListAsync(ct);
        var openBy = open.Where(i => i.ArrangementId is not null).GroupBy(i => i.ArrangementId!.Value).ToDictionary(g => g.Key, g => g.First());
        var (checkedCount, mismatches) = (0, 0);
        Guid? after = null;
        while (true)
        {
            var query = db.Arrangements.AsNoTracking().IgnoreAutoIncludes()
                .Where(a => a.CapReserved != 0m || a.CarriedBalance != 0m || db.CapLedger.Any(e => e.ArrangementId == a.Id));
            if (after is { } last)
            {
                query = query.Where(a => a.Id.CompareTo(last) > 0);
            }

            var page = await query.OrderBy(a => a.Id).Take(PageSize).Select(a => new
            {
                a.Id,
                a.ClientId,
                a.CapReserved,
                a.CarriedBalance,
                Reserved = db.CapLedger.Where(e => e.ArrangementId == a.Id && (e.Kind == CapLedgerKind.Reserve || e.Kind == CapLedgerKind.Release))
                    .Sum(e => (decimal?)e.Amount) ?? 0m,
                Carried = db.CapLedger.Where(e => e.ArrangementId == a.Id && (e.Kind == CapLedgerKind.Carry || e.Kind == CapLedgerKind.Draw))
                    .Sum(e => (decimal?)e.Amount) ?? 0m,
            }).ToListAsync(ct);
            checkedCount += page.Count;
            var differ = page.Where(a => a.CapReserved != a.Reserved || a.CarriedBalance != a.Carried).ToList();
            foreach (var a in page.Where(a => !differ.Contains(a)))
            {
                if (openBy.Remove(a.Id, out var issue))
                {
                    issue.Resolve(SystemUser, now);
                    db.IssueEvents.Add(BillingIssueEvent.Record(issue.Id, BillingIssueEventKind.Resolved, SystemUser, now, reason: "cap ledger adds up"));
                }
            }

            if (differ.Count > 0)
            {
                // The Matter the issue is shown on: the arrangement's fees Matter of lowest id (an arrangement with a ledger bills fees).
                var ids = differ.Select(a => a.Id).ToList();
                var matters = (await db.Coverage.AsNoTracking().Where(c => ids.Contains(c.ArrangementId) && c.ItemKind == ItemKind.Fees)
                        .Select(c => new { c.ArrangementId, c.MatterId }).ToListAsync(ct))
                    .GroupBy(c => c.ArrangementId).ToDictionary(g => g.Key, g => g.Min(c => c.MatterId));
                foreach (var a in differ)
                {
                    mismatches++;
                    var detail = JsonSerializer.Serialize(new { storedReserved = a.CapReserved, ledgerReserved = a.Reserved, storedCarried = a.CarriedBalance, ledgerCarried = a.Carried });
                    if (openBy.Remove(a.Id, out var issue)) // still differs: kept open (the rest of openBy is resolved at the end)
                    {
                        issue.Rechecked(detail, now);
                    }
                    else if (matters.TryGetValue(a.Id, out var matter))
                    {
                        issue = BillingIssue.RaiseForArrangement(Mismatch, a.Id, a.ClientId, matter, today, detail, SystemUser, now, today);
                        db.Issues.Add(issue);
                        db.IssueEvents.Add(BillingIssueEvent.Record(issue.Id, BillingIssueEventKind.Raised, SystemUser, now));
                    }
                }
            }

            if (page.Count < PageSize)
            {
                break;
            }

            after = page[^1].Id;
        }

        // An open mismatch whose arrangement no longer has a ledger or amounts adds up (to zero).
        foreach (var issue in openBy.Values)
        {
            issue.Resolve(SystemUser, now);
            db.IssueEvents.Add(BillingIssueEvent.Record(issue.Id, BillingIssueEventKind.Resolved, SystemUser, now, reason: "cap ledger adds up"));
        }

        if (db.ChangeTracker.HasChanges())
        {
            await db.SaveChangesAsync(ct);
        }

        return new CapLedgerCheckResult(checkedCount, mismatches);
    }
}

/// <param name="Arrangements">How many arrangements with a Cap Ledger or running amounts were checked.</param>
/// <param name="Mismatches">How many differ from their ledger (each an open Billing Issue).</param>
public sealed record CapLedgerCheckResult(int Arrangements, int Mismatches);
