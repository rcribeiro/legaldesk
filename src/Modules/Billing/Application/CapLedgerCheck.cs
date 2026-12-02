using System.Text.Json;
using LegalDesk.Modules.Billing.Contracts;
using LegalDesk.Modules.Billing.Domain;
using LegalDesk.Modules.Billing.Infrastructure;
using LegalDesk.Modules.Legal.Contracts;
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
internal sealed class CapLedgerCheck(BillingDbContext db, BillingClock clock, IMatterDirectory matterDirectory)
{
    public const string Mismatch = "cap-ledger-mismatch";
    public const string SystemUser = "system";
    public const int PageSize = 1000;

    /// <summary>The Billing counter row that holds the check's lease: its value is when the running check's lease ends (Unix seconds), else in the past.</summary>
    public const string LeaseKey = "cap-ledger-check-lease";

    /// <summary>How long a check may hold the lease; a Worker that dies mid-check frees the Tenant after it (a check takes seconds).</summary>
    public static readonly TimeSpan Lease = TimeSpan.FromMinutes(30);

    /// <summary>
    /// One check of the Tenant at a time, by a lease: a single conditional update claims it (the counter row <see cref="LeaseKey"/> from a
    /// past instant to now + <see cref="Lease"/>, the same statement on PostgreSQL and Oracle); a second Worker that finds it held skips the
    /// Tenant this night (<see cref="CapLedgerCheckResult.Skipped"/>), so two never raise one issue twice. The check itself runs in short
    /// statements (one per page, then one save), never in one long transaction; the lease is released at the end, or lapses.
    /// </summary>
    public async Task<CapLedgerCheckResult> CheckAsync(CancellationToken ct)
    {
        var now = clock.Now.ToUnixTimeSeconds();
        var until = now + (long)Lease.TotalSeconds;
        if (!await ClaimAsync(now, until, ct))
        {
            if (await db.Counters.AnyAsync(c => c.Key == LeaseKey, ct))
            {
                return new CapLedgerCheckResult(0, 0, Skipped: true); // another check holds the lease
            }

            await db.NextAsync(LeaseKey, ct); // the Tenant's first check: the row, at 1 (long past)
            if (!await ClaimAsync(now, until, ct))
            {
                return new CapLedgerCheckResult(0, 0, Skipped: true);
            }
        }

        try
        {
            return await CheckLockedAsync(ct);
        }
        finally
        {
            // Released only if still ours (a check that outlived its lease leaves the next one's alone).
            await db.Counters.Where(c => c.Key == LeaseKey && c.Value == until).ExecuteUpdateAsync(u => u.SetProperty(c => c.Value, 0L), CancellationToken.None);
        }
    }

    private async Task<bool> ClaimAsync(long now, long until, CancellationToken ct) =>
        await db.Counters.Where(c => c.Key == LeaseKey && c.Value < now).ExecuteUpdateAsync(u => u.SetProperty(c => c.Value, until), ct) == 1;

    private async Task<CapLedgerCheckResult> CheckLockedAsync(CancellationToken ct)
    {
        var now = clock.Now;
        var today = clock.Today;
        var (checkedCount, mismatches) = (0, 0);

        // Pass 1: the arrangements that differ from their ledger, each with the Matter its issue is shown on (mismatches are rare: kept).
        var found = new List<(Guid Arrangement, Guid Client, Guid Matter, object Detail)>();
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
            mismatches += differ.Count;
            if (differ.Count > 0)
            {
                var matters = await MattersForAsync([.. differ.Select(a => a.Id)], ct);
                foreach (var a in differ.Where(a => matters.ContainsKey(a.Id)))
                {
                    found.Add((a.Id, a.ClientId, matters[a.Id],
                        new { arrangementId = a.Id, storedReserved = a.CapReserved, ledgerReserved = a.Reserved, storedCarried = a.CarriedBalance, ledgerCarried = a.Carried }));
                }
            }

            if (page.Count < PageSize)
            {
                break;
            }

            after = page[^1].Id;
        }

        // Pass 2: one issue per Matter (the index is one per code, Matter, Item Kind and month), listing every arrangement shown on it, its
        // own id the lowest of them. An open one, of any month, is kept; else this month's (resolved: reopened; dismissed by a User: kept
        // dismissed); else a new one. Every open mismatch whose Matter has none any more is resolved. Deterministic, and never two rows for a key.
        var month = Months.Start(today);
        var open = await db.Issues.Where(i => i.Code == Mismatch && i.State == BillingIssueState.Open).ToListAsync(ct); // a handful at most
        var byMatter = found.GroupBy(f => f.Matter).ToDictionary(g => g.Key, g => g.OrderBy(f => f.Arrangement).ToList());
        var shownOn = byMatter.Keys.ToList();
        var thisMonth = new Dictionary<Guid, BillingIssue>();
        foreach (var chunk in shownOn.Chunk(500))
        {
            var ids = chunk.ToList();
            foreach (var issue in await db.Issues.Where(i => i.Code == Mismatch && i.Month == month && i.ItemKind == ItemKind.Fees && i.State != BillingIssueState.Open
                && ids.Contains(i.MatterId)).ToListAsync(ct))
            {
                thisMonth[issue.MatterId] = issue;
            }
        }

        foreach (var (matter, arrangements) in byMatter)
        {
            var lead = arrangements[0];
            var detail = JsonSerializer.Serialize(new { arrangements = arrangements.Select(a => a.Detail) });
            if (open.Where(i => i.MatterId == matter).OrderBy(i => i.Month).FirstOrDefault() is { } current)
            {
                current.ReopenedByCheck(lead.Arrangement, detail, now); // open: stays open, its detail as found now
            }
            else if (thisMonth.TryGetValue(matter, out var earlier))
            {
                if (earlier.ReopenedByCheck(lead.Arrangement, detail, now))
                {
                    db.IssueEvents.Add(BillingIssueEvent.Record(earlier.Id, BillingIssueEventKind.Recurred, SystemUser, now));
                }
            }
            else
            {
                var issue = BillingIssue.RaiseForArrangement(Mismatch, lead.Arrangement, lead.Client, matter, today, detail, SystemUser, now, today);
                db.Issues.Add(issue);
                db.IssueEvents.Add(BillingIssueEvent.Record(issue.Id, BillingIssueEventKind.Raised, SystemUser, now));
            }
        }

        // An open issue whose Matter has no mismatch any more: its arrangements add up, or (still differing) they are shown on another
        // Matter now (their coverage moved), which the reason names.
        var stillDiffering = found.ToDictionary(f => f.Arrangement, f => f.Matter);
        var closing = open.Where(i => !byMatter.ContainsKey(i.MatterId)).ToList();
        var movedTo = closing.Select(i => i.ArrangementId is { } id && stillDiffering.TryGetValue(id, out var m) ? m : (Guid?)null).OfType<Guid>().Distinct().ToList();
        var codes = movedTo.Count == 0 ? new Dictionary<Guid, string>()
            : (await matterDirectory.GetAsync(movedTo, ct)).ToDictionary(x => x.Key, x => x.Value.Code);
        foreach (var issue in closing)
        {
            var reason = issue.ArrangementId is { } id && stillDiffering.TryGetValue(id, out var matter)
                ? $"moved to Matter {codes.GetValueOrDefault(matter) ?? matter.ToString()}"
                : "cap ledger adds up";
            issue.Resolve(SystemUser, now);
            db.IssueEvents.Add(BillingIssueEvent.Record(issue.Id, BillingIssueEventKind.Resolved, SystemUser, now, reason: reason));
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
/// <param name="Skipped">Another check of the Tenant held the lease: this one did nothing.</param>
public sealed record CapLedgerCheckResult(int Arrangements, int Mismatches, bool Skipped = false);
