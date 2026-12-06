using System.Data.Common;
using System.Globalization;
using LegalDesk.Modules.Billing.Infrastructure;
using LegalDesk.Platform.Tenancy.Contracts;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Modules.Billing.Application.Prebills;

/// <summary>
/// The row locks of a Pre-bill's write paths, in the one global order of docs/specs/prebill-review.md §3.8.8: (1) the Billing Arrangement,
/// (2) the header, (3) sections in position order, (4) Time Entries in id order, (5) rows owned by the locked sections, (6) Payor totals
/// in Payor-position order, (7) this Pre-bill's Cap Ledger rows, (8) the totals row. Each path takes an increasing sequence of levels,
/// so the wait-for graph has no cycle. A lock that waits longer than <see cref="Timeout"/> answers <see cref="PrebillBusyException"/>
/// (409 <c>busy</c>), and nothing is saved.
/// </summary>
internal static class PrebillLocks
{
    /// <summary>The safety net for long jobs (§3.8.8 "Timeouts"); not part of the design.</summary>
    public static readonly TimeSpan Timeout = TimeSpan.FromSeconds(5);

    /// <summary>
    /// Level 3: the sections at <paramref name="positions"/>, in position order, with <c>FOR UPDATE</c>. On PostgreSQL the rows are
    /// locked as they come out of the ORDER BY (the lock step runs above the sort) and the transaction's <c>lock_timeout</c> is 5 s; on
    /// Oracle a statement's rows are locked in no guaranteed order, each statement waits at most 5 s (<c>WAIT 5</c>), and a deadlock
    /// between two multi-section writes ends as <c>busy</c> like a timeout (§3.8.8). Positions are integers, written into the statement.
    /// </summary>
    public static async Task SectionsAsync(BillingDbContext db, Guid prebillId, IEnumerable<int> positions, CancellationToken ct)
    {
        var list = positions.Distinct().Order().ToList();
        if (list.Count == 0)
        {
            return;
        }

        await LockTimeoutAsync(db, ct);
        foreach (var chunk in list.Chunk(500)) // Oracle allows at most 1,000 values in an IN list
        {
            var inList = string.Join(",", chunk.Select(p => p.ToString(CultureInfo.InvariantCulture)));
            var sql = db.IsOracle()
                ? $"SELECT ID FROM PREBILL_MATTER WHERE PREBILL_ID = {{0}} AND POSITION IN ({inList}) ORDER BY POSITION FOR UPDATE WAIT 5"
                : $"SELECT id FROM prebill_matter WHERE prebill_id = {{0}} AND position IN ({inList}) ORDER BY position FOR UPDATE";
            await GuardAsync(() => db.Database.ExecuteSqlRawAsync(sql, [prebillId], ct));
        }
    }

    /// <summary>Level 1: the arrangement's row, by a no-op update (portable; the same lock emission and the valuation writer take).</summary>
    public static Task ArrangementAsync(BillingDbContext db, Guid arrangementId, CancellationToken ct) =>
        GuardAsync(async () =>
        {
            await LockTimeoutAsync(db, ct);
            return await db.Arrangements.Where(a => a.Id == arrangementId).ExecuteUpdateAsync(u => u.SetProperty(a => a.UpdatedAt, a => a.UpdatedAt), ct);
        });

    /// <summary>
    /// Level 2 (invoices.md §3.4.3 item v): the Pre-bill's header, by a no-op update; returns 0 when it doesn't exist. The issue job
    /// takes it first, and so does a single issue's request (<c>POST /api/prebills/{id}/issue</c>, or <c>issue-invoices</c> for one
    /// Pre-bill) before it reads whether the Pre-bill is already issuing. Every caller waits at most 5 s and then gets <c>busy</c>:
    /// PostgreSQL by <c>lock_timeout</c>; Oracle by first taking the row with <c>FOR UPDATE WAIT 5</c>, since an <c>UPDATE</c> there
    /// waits for a lock until the command timeout (5 minutes in the job).
    /// </summary>
    public static Task<int> HeaderAsync(BillingDbContext db, Guid prebillId, CancellationToken ct) =>
        GuardAsync(async () =>
        {
            await LockTimeoutAsync(db, ct);
            await OracleWaitAsync(db, "PREBILL", prebillId, ct);
            return await db.Prebills.Where(p => p.Id == prebillId).ExecuteUpdateAsync(u => u.SetProperty(p => p.Version, p => p.Version), ct);
        });

    /// <summary>
    /// Level 2a (invoices.md §3.4 step 6, plan step 4d): the Pre-bill's live Draft Invoices, in number order, so an issue from them and a
    /// <i>Desfazer aprovação</i> never interleave. At most 5 s (<c>busy</c>), as every Pre-bill lock.
    /// </summary>
    public static Task<int> DraftsAsync(BillingDbContext db, Guid prebillId, CancellationToken ct) =>
        GuardAsync(async () =>
        {
            await LockTimeoutAsync(db, ct);
            return db.IsOracle()
                ? await db.Database.ExecuteSqlRawAsync(
                    "SELECT ID FROM DRAFT_INVOICE WHERE PREBILL_ID = {0} AND STATE IN ('AwaitingApproval', 'Approved') ORDER BY DRAFT_NUMBER FOR UPDATE WAIT 5", [prebillId], ct)
                : await db.Database.ExecuteSqlRawAsync(
                    "SELECT id FROM draft_invoice WHERE prebill_id = {0} AND state IN ('AwaitingApproval', 'Approved') ORDER BY draft_number FOR UPDATE", [prebillId], ct);
        });

    /// <summary>Level 8: the Pre-bill's totals row, by a no-op update (Oracle: <c>FOR UPDATE WAIT 5</c> first, as <see cref="HeaderAsync"/>).</summary>
    public static Task<int> TotalsAsync(BillingDbContext db, Guid prebillId, CancellationToken ct) =>
        GuardAsync(async () =>
        {
            await LockTimeoutAsync(db, ct);
            if (db.IsOracle())
            {
                await db.Database.ExecuteSqlRawAsync("SELECT PREBILL_ID FROM PREBILL_TOTALS WHERE PREBILL_ID = {0} FOR UPDATE WAIT 5", [prebillId], ct);
            }

            return await db.PrebillTotals.Where(t => t.PrebillId == prebillId).ExecuteUpdateAsync(u => u.SetProperty(t => t.CleanGeneration, t => t.CleanGeneration), ct);
        });

    /// <summary>
    /// Oracle only: takes one row of <paramref name="table"/> (<c>PREBILL</c>, <c>ISSUANCE</c> or <c>ISSUE_REQUEST</c>) by its id, waiting at most 5 s. A wait
    /// that times out throws the provider's ORA-30006; callers inside <see cref="GuardAsync"/> get <see cref="PrebillBusyException"/>,
    /// others (the issue job's resume stamp) let it be a technical failure on purpose.
    /// </summary>
    public static async Task OracleWaitAsync(BillingDbContext db, string table, Guid id, CancellationToken ct)
    {
        if (!db.IsOracle())
        {
            return;
        }

        var sql = table switch
        {
            "PREBILL" => "SELECT ID FROM PREBILL WHERE ID = {0} FOR UPDATE WAIT 5",
            "ISSUANCE" => "SELECT ID FROM ISSUANCE WHERE ID = {0} FOR UPDATE WAIT 5",
            "ISSUE_REQUEST" => "SELECT ID FROM ISSUE_REQUEST WHERE ID = {0} FOR UPDATE WAIT 5",
            _ => throw new ArgumentOutOfRangeException(nameof(table), table, "No row lock is defined for this table."),
        };
        await db.Database.ExecuteSqlRawAsync(sql, [id], ct);
    }

    /// <summary>PostgreSQL: this transaction waits at most 5 s for any row lock (Oracle says it per statement).</summary>
    public static async Task LockTimeoutAsync(BillingDbContext db, CancellationToken ct)
    {
        if (!db.IsOracle())
        {
            await db.Database.ExecuteSqlRawAsync("SET LOCAL lock_timeout = '5s'", ct);
        }
    }

    /// <summary>Runs a statement that takes locks: a lock wait that timed out becomes <see cref="PrebillBusyException"/>.</summary>
    public static async Task<T> GuardAsync<T>(Func<Task<T>> statement)
    {
        try
        {
            return await statement();
        }
        catch (Exception e) when (IsLockTimeout(e))
        {
            throw new PrebillBusyException(e);
        }
    }

    /// <summary>
    /// PostgreSQL 55P03 <c>lock_not_available</c> or 40P01 <c>deadlock_detected</c> (an issue of Payors in several offices holds
    /// several series rows, and a writer that touches several series in one save, such as a Pre-load re-run, may meet them in another
    /// order: the transaction is rolled back and the unit refused <c>busy</c>, invoices.md §3.3); Oracle ORA-30006 (WAIT timed out), ORA-00054 (NOWAIT) or ORA-00060 (deadlock: Oracle
    /// locks the rows of one <c>FOR UPDATE</c> in no guaranteed order, so two multi-section writes can meet out of order; §3.8.8).
    /// </summary>
    public static bool IsLockTimeout(Exception e)
    {
        for (var x = e; x is not null; x = x.InnerException)
        {
            if (x is DbException db && (db.SqlState is "55P03" or "40P01" || db.Message.Contains("ORA-30006", StringComparison.Ordinal) || db.Message.Contains("ORA-00054", StringComparison.Ordinal) || db.Message.Contains("ORA-00060", StringComparison.Ordinal)))
            {
                return true;
            }
        }

        return false;
    }
}

/// <summary>Another write held a lock this one needed for longer than 5 s (409 <c>busy</c>: "outro revisor está salvando; tente de novo").</summary>
internal sealed class PrebillBusyException(Exception inner) : Exception("A Pre-bill row stayed locked for longer than the lock timeout.", inner)
{
    public const string Code = "busy";
}
