using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.TimeExpense.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class ApprovalResponseFlag : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Time Approval's "Com resposta" filter (docs/specs/timesheet-policies.md): whether a Pending entry carries the
            // worker's response, set by the domain with it; existing Pending rows take it from the response once (only a Pending entry carries one).
            migrationBuilder.AddColumn<bool>(
                name: "has_approval_response",
                table: "time_entry",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.Sql("UPDATE time_entry SET has_approval_response = TRUE WHERE approval_status = 'Pending' AND approval_response IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_time_entry_has_approval_response_worked_on_created_at_id",
                table: "time_entry",
                columns: new[] { "has_approval_response", "worked_on", "created_at", "id" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_time_entry_has_approval_response_worked_on_created_at_id",
                table: "time_entry");

            migrationBuilder.DropColumn(
                name: "has_approval_response",
                table: "time_entry");
        }
    }
}
