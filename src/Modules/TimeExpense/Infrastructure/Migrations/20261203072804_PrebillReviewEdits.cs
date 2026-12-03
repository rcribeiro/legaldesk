using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.TimeExpense.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class PrebillReviewEdits : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_TIME_ENTRY_APPROVAL_HISTORY_KIND",
                table: "time_entry_approval_history");

            migrationBuilder.AddColumn<string>(
                name: "request_key",
                table: "time_entry_approval_history",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "zeroes_billable_time",
                table: "activity_type",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateIndex(
                name: "ix_time_entry_approval_history_request_key",
                table: "time_entry_approval_history",
                column: "request_key",
                filter: "request_key IS NOT NULL");

            migrationBuilder.AddCheckConstraint(
                name: "CK_TIME_ENTRY_APPROVAL_HISTORY_KIND",
                table: "time_entry_approval_history",
                sql: "kind IN ('Quality', 'Billing', 'Prebill')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_time_entry_approval_history_request_key",
                table: "time_entry_approval_history");

            migrationBuilder.DropCheckConstraint(
                name: "CK_TIME_ENTRY_APPROVAL_HISTORY_KIND",
                table: "time_entry_approval_history");

            migrationBuilder.DropColumn(
                name: "request_key",
                table: "time_entry_approval_history");

            migrationBuilder.DropColumn(
                name: "zeroes_billable_time",
                table: "activity_type");

            migrationBuilder.AddCheckConstraint(
                name: "CK_TIME_ENTRY_APPROVAL_HISTORY_KIND",
                table: "time_entry_approval_history",
                sql: "kind IN ('Quality', 'Billing')");
        }
    }
}
