using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.TimeExpense.Infrastructure.Migrations.Oracle;

/// <inheritdoc />
public partial class UnbilledTimeIndex : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateIndex(
            name: "IX_TIME_ENTRY_BILLING_STATUS_BILLABLE_ON_PRE_BILL_MATTER_ID_MINUTES",
            table: "TIME_ENTRY",
            columns: new[] { "BILLING_STATUS", "BILLABLE", "ON_PRE_BILL", "MATTER_ID", "DURATION_MINUTES" });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "IX_TIME_ENTRY_BILLING_STATUS_BILLABLE_ON_PRE_BILL_MATTER_ID_MINUTES",
            table: "TIME_ENTRY");
    }
}
