using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.TimeExpense.Infrastructure.Migrations.Oracle;

/// <inheritdoc />
public partial class PrebillReviewEdits : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropCheckConstraint(
            name: "CK_TIME_ENTRY_APPROVAL_HISTORY_KIND",
            table: "TIME_ENTRY_APPROVAL_HISTORY");

        migrationBuilder.AddColumn<string>(
            name: "REQUEST_KEY",
            table: "TIME_ENTRY_APPROVAL_HISTORY",
            type: "NVARCHAR2(100)",
            maxLength: 100,
            nullable: true);

        migrationBuilder.AddColumn<bool>(
            name: "ZEROES_BILLABLE_TIME",
            table: "ACTIVITY_TYPE",
            type: "NUMBER(1)",
            nullable: false,
            defaultValue: false);

        migrationBuilder.CreateIndex(
            name: "IX_TIME_ENTRY_APPROVAL_HISTORY_REQUEST_KEY",
            table: "TIME_ENTRY_APPROVAL_HISTORY",
            column: "REQUEST_KEY");

        migrationBuilder.AddCheckConstraint(
            name: "CK_TIME_ENTRY_APPROVAL_HISTORY_KIND",
            table: "TIME_ENTRY_APPROVAL_HISTORY",
            sql: "KIND IN ('Quality', 'Billing', 'Prebill')");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "IX_TIME_ENTRY_APPROVAL_HISTORY_REQUEST_KEY",
            table: "TIME_ENTRY_APPROVAL_HISTORY");

        migrationBuilder.DropCheckConstraint(
            name: "CK_TIME_ENTRY_APPROVAL_HISTORY_KIND",
            table: "TIME_ENTRY_APPROVAL_HISTORY");

        migrationBuilder.DropColumn(
            name: "REQUEST_KEY",
            table: "TIME_ENTRY_APPROVAL_HISTORY");

        migrationBuilder.DropColumn(
            name: "ZEROES_BILLABLE_TIME",
            table: "ACTIVITY_TYPE");

        migrationBuilder.AddCheckConstraint(
            name: "CK_TIME_ENTRY_APPROVAL_HISTORY_KIND",
            table: "TIME_ENTRY_APPROVAL_HISTORY",
            sql: "KIND IN ('Quality', 'Billing')");
    }
}
