using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.TimeExpense.Infrastructure.Migrations.Oracle;

/// <inheritdoc />
public partial class DashboardIndexes : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateIndex(
            name: "IX_TIME_ENTRY_BILLING_STATUS_BILLABLE_WORKED_ON",
            table: "TIME_ENTRY",
            columns: new[] { "BILLING_STATUS", "BILLABLE", "WORKED_ON" });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "IX_TIME_ENTRY_BILLING_STATUS_BILLABLE_WORKED_ON",
            table: "TIME_ENTRY");
    }
}
