using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.TimeExpense.Infrastructure.Migrations
{
    /// <summary>
    /// Data fix: Scheduled Vacation entries were created billable, against docs/specs/timesheet-productivity.md §3.9 ("Effect": not
    /// billable). Those not yet in billing (unbilled, not on a Pre-bill, not reviewed) become not billable; the rest keep their state.
    /// Down does nothing: which entries were billable before is not kept.
    /// </summary>
    public partial class VacationEntriesNotBillable : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder) =>
            migrationBuilder.Sql("UPDATE time_entry SET billable = false, version = version + 1 WHERE scheduled_vacation_id IS NOT NULL AND billable AND billing_status = 'Unbilled' AND NOT on_pre_bill AND NOT reviewed AND billing_review_status = 'Pending'");

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
        }
    }
}
