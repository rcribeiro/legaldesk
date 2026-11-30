using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.TimeExpense.Infrastructure.Migrations.Oracle;

/// <inheritdoc />
public partial class ApprovalResponseFlag : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        // Time Approval's "Com resposta" filter (docs/specs/timesheet-policies.md): whether a Pending entry carries the
        // worker's response, set by the domain with it; existing Pending rows take it from the response once (only a Pending entry carries one).
        migrationBuilder.AddColumn<bool>(
            name: "HAS_APPROVAL_RESPONSE",
            table: "TIME_ENTRY",
            type: "NUMBER(1)",
            nullable: false,
            defaultValue: false);

        migrationBuilder.Sql("UPDATE TIME_ENTRY SET HAS_APPROVAL_RESPONSE = 1 WHERE APPROVAL_STATUS = 'Pending' AND APPROVAL_RESPONSE IS NOT NULL");

        migrationBuilder.CreateIndex(
            name: "IX_TIME_ENTRY_HAS_APPROVAL_RESPONSE_WORKED_ON_CREATED_AT_ID",
            table: "TIME_ENTRY",
            columns: new[] { "HAS_APPROVAL_RESPONSE", "WORKED_ON", "CREATED_AT", "ID" });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "IX_TIME_ENTRY_HAS_APPROVAL_RESPONSE_WORKED_ON_CREATED_AT_ID",
            table: "TIME_ENTRY");

        migrationBuilder.DropColumn(
            name: "HAS_APPROVAL_RESPONSE",
            table: "TIME_ENTRY");
    }
}
