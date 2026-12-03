using Microsoft.EntityFrameworkCore.Migrations;

namespace LegalDesk.Modules.Billing.Infrastructure.Migrations;

/// <summary>
/// The <c>PrebillReadAtScale</c> migration's data, on both databases (docs/specs/prebill-review.md §3.1, §3.8.9, §3.15, §8 step 3).
/// <b>Frozen:</b> never edit once released. Every existing Pre-bill gets one <c>prebill_payor_total</c> row per Payor, the sums of its
/// <c>prebill_payor_amount</c> rows, marked <c>split_stored</c> (pages read those rows until they are retired). The Payor's Person,
/// share and own discount stay empty here: <see cref="PrebillPayorAmountRetirement"/> takes them from each Pre-bill's snapshot, never
/// from the arrangement as it is now.
/// </summary>
internal static class PrebillReadAtScaleSql
{
    /// <summary>
    /// Every existing line's place in its section, from 1, by day and then item, as generation numbers new ones; run before the
    /// unique index on (prebill_id, matter_position, line_ordinal) is created.
    /// </summary>
    public static void LineOrdinals(MigrationBuilder migrationBuilder, bool oracle) =>
        migrationBuilder.Sql(oracle
            ? "MERGE INTO PREBILL_LINE l USING (SELECT ID, ROW_NUMBER() OVER (PARTITION BY PREBILL_ID, MATTER_POSITION ORDER BY \"DAY\", SOURCE_ID) N FROM PREBILL_LINE) x " +
              "ON (l.ID = x.ID) WHEN MATCHED THEN UPDATE SET l.LINE_ORDINAL = x.N"
            : "UPDATE prebill_line l SET line_ordinal = x.n FROM (SELECT id, ROW_NUMBER() OVER (PARTITION BY prebill_id, matter_position ORDER BY \"day\", source_id) AS n " +
              "FROM prebill_line) x WHERE l.id = x.id");

    public static void Up(MigrationBuilder migrationBuilder, bool oracle) =>
        migrationBuilder.Sql(
            "INSERT INTO prebill_payor_total (id, prebill_id, payor_id, payor_position, split_stored, gross, discounts, net) " +
            $"SELECT {(oracle ? "SYS_GUID()" : "gen_random_uuid()")}, a.prebill_id, a.payor_id, a.payor_position, {(oracle ? "1" : "TRUE")}, " +
            "SUM(a.gross), SUM(a.discounts), SUM(a.net) FROM prebill_payor_amount a GROUP BY a.prebill_id, a.payor_id, a.payor_position");
}
