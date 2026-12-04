using LegalDesk.Modules.Billing.Infrastructure;
using LegalDesk.Platform.Tenancy.Contracts;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Modules.Billing.Application.Prebills;

/// <summary>
/// A section's line ordinals run 1..n with no gap (docs/specs/prebill-review-ux-v2.md §11): the review grid reads page p of a section
/// as the lines after ordinal p × 100 and "Ir para a linha" N as ordinal N, so a removed line must not leave a hole.
/// </summary>
internal static class LineOrdinals
{
    /// <summary>
    /// Renumbers the section's lines from <paramref name="from"/> on, after lines were removed, keeping their order: two statements over
    /// those lines only. The first makes their numbers negative (the unique index on (prebill_id, matter_position, line_ordinal) is
    /// checked row by row on PostgreSQL, so no line may take a number another still holds); the second numbers them from
    /// <paramref name="from"/>. The caller holds the section's lock (PrebillLocks) inside its transaction.
    /// </summary>
    public static async Task CloseGapsAsync(BillingDbContext db, Guid prebillId, int position, int from, CancellationToken ct)
    {
        var moved = await db.PrebillLines.Where(l => l.PrebillId == prebillId && l.MatterPosition == position && l.LineOrdinal > from)
            .ExecuteUpdateAsync(u => u.SetProperty(l => l.LineOrdinal, l => -l.LineOrdinal), ct);
        if (moved == 0)
        {
            return;
        }

        // ORDER BY line_ordinal DESC: the old numbers are negative now, so descending is their original order.
        var sql = db.IsOracle()
            ? "MERGE INTO prebill_line l USING (SELECT id, ROW_NUMBER() OVER (ORDER BY line_ordinal DESC) n FROM prebill_line "
              + "WHERE prebill_id = {0} AND matter_position = {1} AND line_ordinal < 0) r ON (l.id = r.id) "
              + "WHEN MATCHED THEN UPDATE SET l.line_ordinal = r.n + {2}"
            : "UPDATE prebill_line l SET line_ordinal = r.n + {2} FROM (SELECT id, ROW_NUMBER() OVER (ORDER BY line_ordinal DESC) AS n "
              + "FROM prebill_line WHERE prebill_id = {0} AND matter_position = {1} AND line_ordinal < 0) r WHERE l.id = r.id";
        await db.Database.ExecuteSqlRawAsync(sql, [prebillId, position, from - 1], ct);
    }
}
