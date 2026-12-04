using LegalDesk.Modules.Billing.Domain;
using LegalDesk.Modules.Billing.Infrastructure;
using LegalDesk.Platform.Tenancy.Contracts;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Modules.Billing.Application.Prebills;

/// <summary>
/// The stored per-Professional totals (<c>prebill_professional_total</c>, prebill-review-ux-v2.md §3.1): written from the lines in one
/// <c>INSERT … SELECT … GROUP BY</c> when a Pre-bill is generated or the layer check repairs it, and changed by difference by every review
/// edit under its sections' locks, in the edit's own save.
/// </summary>
internal static class ProfessionalTotalWrites
{
    /// <summary>
    /// The Pre-bill's rows from its lines, replacing any: one DELETE and one INSERT … SELECT (no line enters memory). The caller holds the
    /// sections' locks or is the unit writing the Pre-bill.
    /// </summary>
    public static async Task RebuildAsync(BillingDbContext db, Guid prebillId, CancellationToken ct)
    {
        await db.PrebillProfessionalTotals.Where(t => t.PrebillId == prebillId).ExecuteDeleteAsync(ct);
        await InsertAsync(db, prebillId, ct);
    }

    /// <summary>The rows of a Pre-bill that has none yet (the unit that writes it): the INSERT … SELECT alone.</summary>
    public static Task InsertAsync(BillingDbContext db, Guid prebillId, CancellationToken ct) =>
        db.Database.ExecuteSqlRawAsync(InsertSql(db.IsOracle(), ItemStage.NewId(db), "WHERE l.prebill_id = {0} AND "), [prebillId], ct);

    /// <summary>
    /// The insert from the lines, for one Pre-bill (<paramref name="where"/> binds it) or for all (the migration's backfill: <c>"WHERE "</c>).
    /// Billable time lines with a billed-as Professional; the Worked Time of Time lines is the priced one.
    /// </summary>
    internal static string InsertSql(bool oracle, string newId, string where)
    {
        var sql =
            "INSERT INTO prebill_professional_total (id, prebill_id, matter_position, billed_as_id, category_id, rate, rate_currency, factor, "
            + "line_count, minutes, worked_minutes, priced_worked_minutes, value_sum) "
            + $"SELECT {newId}, l.prebill_id, l.matter_position, l.billed_as_id, l.category_id, l.rate, l.rate_currency, l.factor, COUNT(*), "
            + "SUM(COALESCE(l.minutes, 0)), SUM(COALESCE(l.worked_minutes, 0)), SUM(CASE WHEN l.kind = 'Time' THEN COALESCE(l.worked_minutes, 0) ELSE 0 END), "
            + "SUM(l.line_value) FROM prebill_line l "
            + where + "l.billed_as_id IS NOT NULL AND l.state = 'Billable' AND l.kind IN ('Time', 'TimeInFixedFee') "
            + "GROUP BY l.prebill_id, l.matter_position, l.billed_as_id, l.category_id, l.rate, l.rate_currency, l.factor";
        // Oracle: the same names in capitals, the stored enum texts kept as they are.
        return oracle
            ? sql.ToUpperInvariant().Replace("'TIME'", "'Time'", StringComparison.Ordinal).Replace("'TIMEINFIXEDFEE'", "'TimeInFixedFee'", StringComparison.Ordinal)
                .Replace("'BILLABLE'", "'Billable'", StringComparison.Ordinal)
            : sql;
    }

    /// <summary>
    /// An edit's line changes to the rows of its sections (tracked, saved with the edit): one read of the touched sections' rows. A row
    /// left with no line is removed. The caller holds those sections' locks.
    /// </summary>
    public static async Task ApplyAsync(BillingDbContext db, Guid prebillId, IReadOnlyList<(ProfessionalLine? Before, ProfessionalLine? After)> changes, DateTimeOffset now, CancellationToken ct)
    {
        var deltas = ProfessionalTotals.Deltas(changes);
        if (deltas.Count == 0)
        {
            return;
        }

        var positions = deltas.Select(d => d.Key.MatterPosition).Distinct().ToList();
        var rows = await db.PrebillProfessionalTotals.Where(t => t.PrebillId == prebillId && positions.Contains(t.MatterPosition)).ToListAsync(ct);
        var byKey = rows.ToDictionary(r => r.Key);
        foreach (var delta in deltas)
        {
            if (!byKey.TryGetValue(delta.Key, out var row))
            {
                if (delta.Lines <= 0)
                {
                    throw new InvalidOperationException("An act took a line off a per-Professional total that isn't stored.");
                }

                row = PrebillProfessionalTotal.Create(prebillId, delta.Key, Guid.CreateVersion7(now));
                byKey[delta.Key] = row;
                db.PrebillProfessionalTotals.Add(row);
            }

            row.Add(delta);
            if (row.Lines < 0)
            {
                throw new InvalidOperationException("A per-Professional total would have fewer than no lines: the act's 'before' doesn't match the stored lines.");
            }

            if (row.Lines == 0)
            {
                db.PrebillProfessionalTotals.Remove(row);
            }
        }
    }

    /// <summary>The rows the lines give now (the layer check's comparison), aggregated by the database.</summary>
    public static async Task<Dictionary<ProfessionalTotalKey, (int Lines, int Minutes, int Worked, int Priced, decimal Value)>> FromLinesAsync(
        BillingDbContext db, Guid prebillId, CancellationToken ct) =>
        (await db.PrebillLines.AsNoTracking()
            .Where(l => l.PrebillId == prebillId && l.BilledAsId != null && l.State == PrebillLineState.Billable
                && (l.Kind == PrebillLineKind.Time || l.Kind == PrebillLineKind.TimeInFixedFee))
            .GroupBy(l => new { l.MatterPosition, l.BilledAsId, l.CategoryId, l.Rate, l.RateCurrency, l.Factor })
            .Select(g => new
            {
                g.Key,
                Lines = g.Count(),
                Minutes = g.Sum(l => l.Minutes ?? 0),
                Worked = g.Sum(l => l.WorkedMinutes ?? 0),
                Priced = g.Sum(l => l.Kind == PrebillLineKind.Time ? l.WorkedMinutes ?? 0 : 0),
                Value = g.Sum(l => l.Value),
            })
            .ToListAsync(ct))
        .ToDictionary(
            g => new ProfessionalTotalKey(g.Key.MatterPosition, g.Key.BilledAsId!.Value, g.Key.CategoryId, g.Key.Rate, g.Key.RateCurrency, g.Key.Factor),
            g => (g.Lines, g.Minutes, g.Worked, g.Priced, g.Value));

    /// <summary>The stored rows, as <see cref="FromLinesAsync"/> gives them.</summary>
    public static async Task<Dictionary<ProfessionalTotalKey, (int Lines, int Minutes, int Worked, int Priced, decimal Value)>> StoredAsync(
        BillingDbContext db, Guid prebillId, CancellationToken ct) =>
        (await db.PrebillProfessionalTotals.AsNoTracking().Where(t => t.PrebillId == prebillId).ToListAsync(ct))
        .ToDictionary(t => t.Key, t => (t.Lines, t.Minutes, t.WorkedMinutes, t.PricedWorkedMinutes, t.ValueSum));
}
