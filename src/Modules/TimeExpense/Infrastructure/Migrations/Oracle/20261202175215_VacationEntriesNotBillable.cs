using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.TimeExpense.Infrastructure.Migrations.Oracle;

/// <summary>
/// Data fix: Scheduled Vacation entries were created billable, against docs/specs/timesheet-productivity.md §3.9 ("Effect": not
/// billable). Those not yet in billing (unbilled, not on a Pre-bill, not reviewed) become not billable; the rest keep their state.
/// Down does nothing: which entries were billable before is not kept.
/// </summary>
public partial class VacationEntriesNotBillable : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder) =>
        migrationBuilder.Sql("UPDATE TIME_ENTRY SET BILLABLE = 0, VERSION = VERSION + 1 WHERE SCHEDULED_VACATION_ID IS NOT NULL AND BILLABLE = 1 AND BILLING_STATUS = 'Unbilled' AND ON_PRE_BILL = 0 AND REVIEWED = 0 AND BILLING_REVIEW_STATUS = 'Pending'");

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
    }
}
