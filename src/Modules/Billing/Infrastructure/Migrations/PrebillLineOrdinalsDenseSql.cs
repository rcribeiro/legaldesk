using Microsoft.EntityFrameworkCore.Migrations;

namespace LegalDesk.Modules.Billing.Infrastructure.Migrations;

/// <summary>
/// The <c>PrebillLineOrdinalsDense</c> migration's data, on both databases (docs/specs/prebill-review-ux-v2.md §11). <b>Frozen:</b>
/// never edit once released. A respread that removed arrangement lines left holes in its section's line ordinals; from now on it closes
/// them (<c>LineOrdinals.CloseGapsAsync</c>), and this renumbers the sections it already left with holes, 1..n in their order. Only those
/// sections are touched (the ones whose highest ordinal isn't their line count), each in two set-based statements: negative first, so
/// the unique index on (prebill_id, matter_position, line_ordinal) never sees two lines with one number.
/// </summary>
internal static class PrebillLineOrdinalsDenseSql
{
    public static void Up(MigrationBuilder migrationBuilder, bool oracle)
    {
        migrationBuilder.Sql(
            "UPDATE prebill_line SET line_ordinal = -line_ordinal WHERE (prebill_id, matter_position) IN "
            + "(SELECT prebill_id, matter_position FROM prebill_line GROUP BY prebill_id, matter_position HAVING MAX(line_ordinal) <> COUNT(*))");
        migrationBuilder.Sql(oracle
            ? "MERGE INTO prebill_line l USING (SELECT id, ROW_NUMBER() OVER (PARTITION BY prebill_id, matter_position ORDER BY line_ordinal DESC) n "
              + "FROM prebill_line WHERE line_ordinal < 0) r ON (l.id = r.id) WHEN MATCHED THEN UPDATE SET l.line_ordinal = r.n"
            : "UPDATE prebill_line l SET line_ordinal = r.n FROM (SELECT id, ROW_NUMBER() OVER (PARTITION BY prebill_id, matter_position "
              + "ORDER BY line_ordinal DESC) AS n FROM prebill_line WHERE line_ordinal < 0) r WHERE l.id = r.id");
    }
}
