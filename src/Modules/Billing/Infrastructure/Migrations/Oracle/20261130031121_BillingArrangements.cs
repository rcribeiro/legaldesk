using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.Billing.Infrastructure.Migrations.Oracle;

/// <inheritdoc />
public partial class BillingArrangements : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        // The same schema as EF generated it, each statement guarded so a failed run can run again (Oracle commits DDL).
        OracleBillingArrangementsDdl.Up(migrationBuilder);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "BILLING_ARRANGEMENT_CHANGE");

        migrationBuilder.DropTable(
            name: "BILLING_ARRANGEMENT_PAYOR");

        migrationBuilder.DropTable(
            name: "BILLING_COUNTER");

        migrationBuilder.DropTable(
            name: "BILLING_COVERAGE");

        migrationBuilder.DropTable(
            name: "BILLING_COVERAGE_CHECK_REQUEST");

        migrationBuilder.DropTable(
            name: "BILLING_ISSUE");

        migrationBuilder.DropTable(
            name: "BILLING_ARRANGEMENT");
    }
}
