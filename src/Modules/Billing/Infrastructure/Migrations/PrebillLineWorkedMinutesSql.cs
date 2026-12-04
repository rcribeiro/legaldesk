using Microsoft.EntityFrameworkCore.Migrations;

namespace LegalDesk.Modules.Billing.Infrastructure.Migrations;

/// <summary>
/// The <c>PrebillLineWorkedMinutes</c> migration's data, on both databases (docs/specs/prebill-review-ux-v2.md §3.1, the per-Professional
/// summary). <b>Frozen:</b> never edit once released. Every time line already on a Pre-bill takes its entry's Worked Time
/// (<c>time_entry.duration_minutes</c>, Time &amp; Expense's table, registered before Billing, as the valuations' foreign key already
/// assumes; ADR-0031). A review never changes an entry's Worked Time, so the entry's value now is the one the line joined with.
/// </summary>
internal static class PrebillLineWorkedMinutesSql
{
    public static void Up(MigrationBuilder migrationBuilder, bool oracle) =>
        migrationBuilder.Sql(oracle
            ? "UPDATE PREBILL_LINE l SET WORKED_MINUTES = (SELECT e.DURATION_MINUTES FROM TIME_ENTRY e WHERE e.ID = l.SOURCE_ID) "
              + "WHERE l.KIND IN ('Time', 'TimeInFixedFee')"
            : "UPDATE prebill_line l SET worked_minutes = e.duration_minutes FROM time_entry e "
              + "WHERE e.id = l.source_id AND l.kind IN ('Time', 'TimeInFixedFee')");
}
