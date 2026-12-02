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
                var ids = differ.Select(a => a.Id).ToList();
                var matters = await MattersForAsync(ids, ct);
                // This month's closed mismatches on those Matters (one issue per code, Matter, Item Kind and month): met again, not duplicated.
                var month = Months.Start(today);
                var shownOn = matters.Values.Distinct().ToList();
                var closed = (await db.Issues.Where(i => i.Code == Mismatch && i.Month == month && i.State != BillingIssueState.Open && shownOn.Contains(i.MatterId))
                    .ToListAsync(ct)).GroupBy(i => i.MatterId).ToDictionary(g => g.Key, g => g.First());
                foreach (var a in differ)
                {
                    mismatches++;
                    var detail = JsonSerializer.Serialize(new { storedReserved = a.CapReserved, ledgerReserved = a.Reserved, storedCarried = a.CarriedBalance, ledgerCarried = a.Carried });
                    if (openBy.Remove(a.Id, out var issue)) // still differs: kept open (the rest of openBy is resolved at the end)
                    {
                        issue.Rechecked(detail, now);
                    }
                    else if (matters.TryGetValue(a.Id, out var matter) && closed.TryGetValue(matter, out var earlier))
                    {
                        // Resolved earlier this month: reopened. Dismissed by a User: kept dismissed, its detail as found now.
                        if (earlier.ReopenedByCheck(a.Id, detail, now))
                        {
                            db.IssueEvents.Add(BillingIssueEvent.Record(earlier.Id, BillingIssueEventKind.Recurred, SystemUser, now));
                        }
                    }
                    else if (matters.TryGetValue(a.Id, out matter))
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

    /// <summary>
    /// The Matter each mismatched arrangement's issue is shown on (a few arrangements, read only on a difference): its fees Matter of
    /// lowest id; else any Matter it covers or covered (an arrangement whose coverage moved away keeps its ledger); else a Matter of a
    /// Pre-bill its ledger rows came from. Only an arrangement with none of these (a Pre-load balance and no coverage ever) has no Matter
    /// to show the issue on: the Worker logs it with the count.
    /// </summary>
    private async Task<Dictionary<Guid, Guid>> MattersForAsync(List<Guid> ids, CancellationToken ct)
    {
        var covered = await db.Coverage.AsNoTracking().Where(c => ids.Contains(c.ArrangementId))
            .Select(c => new { c.ArrangementId, c.MatterId, Fees = c.ItemKind == ItemKind.Fees }).ToListAsync(ct);
        var result = covered.GroupBy(c => c.ArrangementId).ToDictionary(g => g.Key,
            g => g.Any(c => c.Fees) ? g.Where(c => c.Fees).Min(c => c.MatterId) : g.Min(c => c.MatterId));
        var missing = ids.Where(id => !result.ContainsKey(id)).ToList();
        if (missing.Count > 0)
        {
            var billed = await (
                from e in db.CapLedger.AsNoTracking()
                join m in db.PrebillMatters.AsNoTracking() on e.PrebillId equals (Guid?)m.PrebillId
                where missing.Contains(e.ArrangementId)
                select new { e.ArrangementId, m.MatterId }).Distinct().ToListAsync(ct);
            foreach (var group in billed.GroupBy(b => b.ArrangementId))
            {
                result[group.Key] = group.Min(b => b.MatterId);
            }
        }

        return result;
    }
}

/// <param name="Arrangements">How many arrangements with a Cap Ledger or running amounts were checked.</param>
/// <param name="Mismatches">How many differ from their ledger (each an open Billing Issue).</param>
public sealed record CapLedgerCheckResult(int Arrangements, int Mismatches);
