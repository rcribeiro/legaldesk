using Microsoft.EntityFrameworkCore.Migrations;

namespace LegalDesk.Modules.Billing.Infrastructure.Migrations;

/// <summary>
/// The <c>PrebillProfessionalTotals</c> migration's data, on both databases (docs/specs/prebill-review-ux-v2.md §3.1, §11). <b>Frozen:</b>
/// never edit once released. Two statements, each over every Pre-bill line once (no production Pre-bills yet; ≈ 1,000,000 lines on the
/// volume demo, which PostgreSQL rewrites once):
/// <list type="bullet">
/// <item>every time line takes its entry's Worked Time (<c>time_entry.duration_minutes</c>, Time &amp; Expense's table, registered before
/// Billing, as the valuations' foreign key already assumes; ADR-0031). A review never changes an entry's Worked Time, so the entry's value
/// now is the one the line joined with;</item>
/// <item>the per-Professional totals of every Pre-bill, from its billable time lines with a billed-as Professional, per section,
/// Professional, Category, rate and exchange rate (the same rows generation writes).</item>
/// </list>
/// </summary>
internal static class PrebillProfessionalTotalsSql
{
    public static void Up(MigrationBuilder migrationBuilder, bool oracle)
    {
        migrationBuilder.Sql(oracle
            ? "UPDATE PREBILL_LINE l SET WORKED_MINUTES = (SELECT e.DURATION_MINUTES FROM TIME_ENTRY e WHERE e.ID = l.SOURCE_ID) "
              + "WHERE l.KIND IN ('Time', 'TimeInFixedFee')"
            : "UPDATE prebill_line l SET worked_minutes = e.duration_minutes FROM time_entry e "
              + "WHERE e.id = l.source_id AND l.kind IN ('Time', 'TimeInFixedFee')");
        migrationBuilder.Sql(oracle
            ? "INSERT INTO PREBILL_PROFESSIONAL_TOTAL (ID, PREBILL_ID, MATTER_POSITION, BILLED_AS_ID, CATEGORY_ID, RATE, RATE_CURRENCY, FACTOR, "
              + "LINE_COUNT, MINUTES, WORKED_MINUTES, PRICED_WORKED_MINUTES, VALUE_SUM) "
              + "SELECT SYS_GUID(), l.PREBILL_ID, l.MATTER_POSITION, l.BILLED_AS_ID, l.CATEGORY_ID, l.RATE, l.RATE_CURRENCY, l.FACTOR, COUNT(*), "
              + "SUM(COALESCE(l.MINUTES, 0)), SUM(COALESCE(l.WORKED_MINUTES, 0)), SUM(CASE WHEN l.KIND = 'Time' THEN COALESCE(l.WORKED_MINUTES, 0) ELSE 0 END), "
              + "SUM(l.LINE_VALUE) FROM PREBILL_LINE l "
              + "WHERE l.BILLED_AS_ID IS NOT NULL AND l.STATE = 'Billable' AND l.KIND IN ('Time', 'TimeInFixedFee') "
              + "GROUP BY l.PREBILL_ID, l.MATTER_POSITION, l.BILLED_AS_ID, l.CATEGORY_ID, l.RATE, l.RATE_CURRENCY, l.FACTOR"
            : "INSERT INTO prebill_professional_total (id, prebill_id, matter_position, billed_as_id, category_id, rate, rate_currency, factor, "
              + "line_count, minutes, worked_minutes, priced_worked_minutes, value_sum) "
              + "SELECT gen_random_uuid(), l.prebill_id, l.matter_position, l.billed_as_id, l.category_id, l.rate, l.rate_currency, l.factor, COUNT(*), "
              + "SUM(COALESCE(l.minutes, 0)), SUM(COALESCE(l.worked_minutes, 0)), SUM(CASE WHEN l.kind = 'Time' THEN COALESCE(l.worked_minutes, 0) ELSE 0 END), "
              + "SUM(l.line_value) FROM prebill_line l "
              + "WHERE l.billed_as_id IS NOT NULL AND l.state = 'Billable' AND l.kind IN ('Time', 'TimeInFixedFee') "
              + "GROUP BY l.prebill_id, l.matter_position, l.billed_as_id, l.category_id, l.rate, l.rate_currency, l.factor");
    }
}
