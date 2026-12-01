using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.TimeExpense.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class BillingReview : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "changes",
                table: "time_entry_approval_history",
                type: "jsonb",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "kind",
                table: "time_entry_approval_history",
                type: "character varying(10)",
                maxLength: 10,
                nullable: false,
                defaultValue: "Quality");

            migrationBuilder.AddColumn<string>(
                name: "billing_review_status",
                table: "time_entry",
                type: "character varying(10)",
                maxLength: 10,
                nullable: false,
                defaultValue: "Pending");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "billing_reviewed_at",
                table: "time_entry",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "billing_reviewed_by",
                table: "time_entry",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "CK_TIME_ENTRY_APPROVAL_HISTORY_KIND",
                table: "time_entry_approval_history",
                sql: "kind IN ('Quality', 'Billing')");

            // Revisão por caso's level 2 (docs/specs/time-review-by-matter.md §4): built without blocking saves; a failed concurrent
            // build leaves an INVALID index, dropped first so a rerun builds it again.
            migrationBuilder.Sql("""
                DO $$ BEGIN
                  IF EXISTS (SELECT 1 FROM pg_index i JOIN pg_class c ON c.oid = i.indexrelid
                             WHERE c.relname = 'ix_time_entry_matter_id_billing_review_status_worked_on_create'
                               AND c.relnamespace = current_schema()::regnamespace AND NOT i.indisvalid) THEN
                    EXECUTE 'DROP INDEX ix_time_entry_matter_id_billing_review_status_worked_on_create';
                  END IF;
                END $$;
                """, suppressTransaction: true);
            migrationBuilder.Sql(
                "CREATE INDEX CONCURRENTLY IF NOT EXISTS ix_time_entry_matter_id_billing_review_status_worked_on_create ON time_entry (matter_id, billing_review_status, worked_on, created_at, id)",
                suppressTransaction: true);

            migrationBuilder.AddCheckConstraint(
                name: "CK_TIME_ENTRY_BILLING_REVIEW_STATUS",
                table: "time_entry",
                sql: "billing_review_status IN ('Pending', 'Reviewed')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_TIME_ENTRY_APPROVAL_HISTORY_KIND",
                table: "time_entry_approval_history");

            migrationBuilder.Sql("DROP INDEX IF EXISTS ix_time_entry_matter_id_billing_review_status_worked_on_create");

            migrationBuilder.DropCheckConstraint(
                name: "CK_TIME_ENTRY_BILLING_REVIEW_STATUS",
                table: "time_entry");

            migrationBuilder.DropColumn(
                name: "changes",
                table: "time_entry_approval_history");

            migrationBuilder.DropColumn(
                name: "kind",
                table: "time_entry_approval_history");

            migrationBuilder.DropColumn(
                name: "billing_review_status",
                table: "time_entry");

            migrationBuilder.DropColumn(
                name: "billing_reviewed_at",
                table: "time_entry");

            migrationBuilder.DropColumn(
                name: "billing_reviewed_by",
                table: "time_entry");
        }
    }
}
