using System.Globalization;
using LegalDesk.Modules.Billing.Domain;
using LegalDesk.Modules.Billing.Infrastructure;
using LegalDesk.Platform.Tenancy.Contracts;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Modules.Billing.Application.Prebills;

/// <summary>
/// A Pre-bill's time lines inserted from the Item Stage (docs/specs/prebill-review.md §4 "Set-based emission" step 4): one
/// <c>INSERT INTO prebill_line … SELECT … FROM item_stage JOIN time_entry_valuation</c>, each staged entry with its stored valuation, its
/// section's position read from the section just written. The same columns the item-by-item path writes (ADR-0055 §2): the value, rate,
/// currency, Categories and fingerprint of the valuation; the entry's minutes (billable and worked), billed-as and day; its approval and Billing Review states.
/// A fixed fee's consumed entries go in at 0,00 with the valuation they had (when they have one).
/// </summary>
internal static class StagedLines
{
    /// <summary>The staged lines; each numbered in its section (day, then entry), above every other line's number in a section that has others.</summary>
    /// <param name="mixed">Sections that also have lines written from the draft (instalments, adjustments, caps): numbered again by <see cref="NumberAsync"/>.</param>
    /// <param name="factors">Time valued in another currency: each Rate Table currency's frozen rate, the line's factor (billing-methods-m3b.md §3.4).</param>
    public static Task<int> InsertAsync(BillingDbContext db, Guid prebillId, PrebillLineKind kind, IReadOnlyCollection<int> mixed, CancellationToken ct,
        IReadOnlyDictionary<string, decimal>? factors = null)
    {
        var oracle = db.IsOracle();
        string N(string name) => oracle ? name.ToUpperInvariant() : name;
        var time = kind == PrebillLineKind.Time;
        // A section with other lines takes temporary numbers far above theirs, so renumbering never meets a number still in use.
        var offset = mixed.Count == 0 ? "0"
            : $"CASE WHEN {N("pm.position")} IN ({string.Join(",", mixed.Select(p => p.ToString(CultureInfo.InvariantCulture)))}) THEN {TemporaryOffset} ELSE 0 END";
        // The factor: 1, or the frozen rate of the valuation's currency (a handful of pairs, bound as parameters in the order they appear).
        var parameters = new List<object> { prebillId, kind.ToString() };
        var factor = "1";
        if (time && factors is { Count: > 0 })
        {
            var cases = new System.Text.StringBuilder("CASE");
            foreach (var (currency, rate) in factors.OrderBy(f => f.Key, StringComparer.Ordinal))
            {
                cases.Append(CultureInfo.InvariantCulture, $" WHEN {N("v.currency")} = {{{parameters.Count}}} THEN {{{parameters.Count + 1}}}");
                parameters.Add(currency);
                parameters.Add(rate);
            }

            factor = cases.Append(" ELSE 1 END").ToString();
        }

        var last = parameters.Count;
        parameters.Add(prebillId);
        var sql =
            $"INSERT INTO {N("prebill_line")} ({N("id, prebill_id, kind, source_id, matter_id, matter_position, line_ordinal, day, billed_as_id, category_id, invoice_category_id, minutes, worked_minutes, rate, rate_currency, line_value, factor, fingerprint, review_state, worked_by_id, activity_type_id, productive_minutes")}) "
            + $"SELECT {ItemStage.NewId(db)}, {{0}}, {{1}}, {N("s.id, s.matter_id, pm.position")}, "
            + $"{offset} + ROW_NUMBER() OVER (PARTITION BY {N("s.matter_id")} ORDER BY {ItemStage.LineOrder(db, N("s.worked_on"), N("s.id"))}), "
            + $"{N("s.worked_on, s.billed_as_id, v.category_id, v.invoice_category_id, s.billable_minutes, s.worked_minutes, v.rate_value, v.currency")}, "
            + (time ? N("v.entry_value") : "0") + $", {factor}, {N("v.fingerprint")}, {N("s.approval_status")} || '/' || {N("s.review_status")}, "
            + $"{N("s.professional_id, s.activity_type_id, s.productive_minutes")} "
            + $"FROM {N("item_stage")} s JOIN {N("prebill_matter")} pm ON {N("pm.prebill_id")} = {{{last}}} AND {N("pm.matter_id")} = {N("s.matter_id")} "
            + (time ? "" : "LEFT ") + $"JOIN {N("time_entry_valuation")} v ON {N("v.time_entry_id")} = {N("s.id")}";
        return db.Database.ExecuteSqlRawAsync(sql, parameters, ct); // each placeholder once: Oracle binds by position
    }

    /// <summary>
    /// Numbers every line of the <paramref name="mixed"/> sections in their default order (day, then item), from 1 (#249's line ordinal):
    /// one statement over those sections only. Their old numbers are negative or above <see cref="TemporaryOffset"/>, so none is in use.
    /// </summary>
    public static Task NumberAsync(BillingDbContext db, Guid prebillId, IReadOnlyCollection<int> mixed, CancellationToken ct)
    {
        if (mixed.Count == 0)
        {
            return Task.CompletedTask;
        }

        var positions = string.Join(",", mixed.Select(p => p.ToString(CultureInfo.InvariantCulture)));
        var oracle = db.IsOracle();
        var order = ItemStage.LineOrder(db, oracle ? "DAY" : "day", oracle ? "SOURCE_ID" : "source_id", oracle ? "KIND" : "kind", ItemKinds);
        var sql = db.IsOracle()
            ? $"MERGE INTO PREBILL_LINE l USING (SELECT ID, ROW_NUMBER() OVER (PARTITION BY MATTER_POSITION ORDER BY {order}) N FROM PREBILL_LINE "
              + $"WHERE PREBILL_ID = {{0}} AND MATTER_POSITION IN ({positions})) r ON (l.ID = r.ID) WHEN MATCHED THEN UPDATE SET l.LINE_ORDINAL = r.N"
            : $"UPDATE prebill_line l SET line_ordinal = r.n FROM (SELECT id, ROW_NUMBER() OVER (PARTITION BY matter_position ORDER BY {order}) AS n "
              + $"FROM prebill_line WHERE prebill_id = {{0}} AND matter_position IN ({positions})) r WHERE l.id = r.id";
        return db.Database.ExecuteSqlRawAsync(sql, [prebillId], ct);
    }

    /// <summary>The kinds whose source is an item (its id is the same on every run); every other line is made by the unit.</summary>
    private static readonly string[] ItemKinds = [nameof(PrebillLineKind.Time), nameof(PrebillLineKind.TimeInFixedFee), nameof(PrebillLineKind.Instalment)];

    /// <summary>Above any section's line count.</summary>
    private const long TemporaryOffset = 1_000_000_000;
}
