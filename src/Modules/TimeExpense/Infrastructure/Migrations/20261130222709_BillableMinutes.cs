using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.TimeExpense.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class BillableMinutes : Migration
    {
        private const string OldIndex = "ix_time_entry_billing_status_billable_on_pre_bill_matter_id_mi";
        private const string NewIndex = "ix_time_entry_billing_status_billable_on_pre_bill_matter_id_wo";

        /// <summary>
        /// Billable Time (ADR-0053 §1). The nullable column and its CHECK are metadata-only. The unbilled-time index is rebuilt
        /// without blocking saves (docs/specs/time-review-by-matter.md §4): the new one is built CONCURRENTLY under its own name,
        /// then the old one is dropped CONCURRENTLY; both outside the migration's transaction, and safe to run again (IF [NOT] EXISTS)
        /// should a concurrent build leave an invalid index behind after a failure.
        /// </summary>
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "billable_minutes",
                table: "time_entry",
                type: "integer",
                nullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "CK_TIME_ENTRY_BILLABLE_MINUTES",
                table: "time_entry",
                sql: "billable_minutes BETWEEN 0 AND 1440");

            migrationBuilder.Sql(
                $"CREATE INDEX CONCURRENTLY IF NOT EXISTS {NewIndex} ON time_entry (billing_status, billable, on_pre_bill, matter_id, duration_minutes, billable_minutes)",
                suppressTransaction: true);
            migrationBuilder.Sql($"DROP INDEX CONCURRENTLY IF EXISTS {OldIndex}", suppressTransaction: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                $"CREATE INDEX CONCURRENTLY IF NOT EXISTS {OldIndex} ON time_entry (billing_status, billable, on_pre_bill, matter_id, duration_minutes)",
                suppressTransaction: true);
            migrationBuilder.Sql($"DROP INDEX CONCURRENTLY IF EXISTS {NewIndex}", suppressTransaction: true);

            migrationBuilder.DropCheckConstraint(
                name: "CK_TIME_ENTRY_BILLABLE_MINUTES",
                table: "time_entry");

            migrationBuilder.DropColumn(
                name: "billable_minutes",
                table: "time_entry");
        }
    }
}
