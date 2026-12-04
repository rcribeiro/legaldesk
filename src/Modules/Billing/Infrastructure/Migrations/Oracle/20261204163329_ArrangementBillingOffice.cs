using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.Billing.Infrastructure.Migrations.Oracle;

/// <inheritdoc />
public partial class ArrangementBillingOffice : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<Guid>(
            name: "BILLING_OFFICE_ID",
            table: "BILLING_ARRANGEMENT",
            type: "RAW(16)",
            nullable: true);

        // The data first, then the keys and the index: no index or key on the new column is maintained row by row while the
        // backfill writes every arrangement (docs/specs/billing-arrangements.md §12a).
        BillingOfficeSql.Up(migrationBuilder, oracle: true);

        migrationBuilder.CreateIndex(
            name: "IX_BILLING_ARRANGEMENT_BILLING_OFFICE_ID",
            table: "BILLING_ARRANGEMENT",
            column: "BILLING_OFFICE_ID");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        BillingOfficeSql.Down(migrationBuilder);

        migrationBuilder.DropIndex(
            name: "IX_BILLING_ARRANGEMENT_BILLING_OFFICE_ID",
            table: "BILLING_ARRANGEMENT");

        migrationBuilder.DropColumn(
            name: "BILLING_OFFICE_ID",
            table: "BILLING_ARRANGEMENT");
    }
}
