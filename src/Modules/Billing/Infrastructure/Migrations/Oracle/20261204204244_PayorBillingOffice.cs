using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.Billing.Infrastructure.Migrations.Oracle;

/// <inheritdoc />
public partial class PayorBillingOffice : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<Guid>(
            name: "BILLING_OFFICE_ID",
            table: "PREBILL_PAYOR_TOTAL",
            type: "RAW(16)",
            nullable: true);

        migrationBuilder.AddColumn<Guid>(
            name: "BILLING_OFFICE_OVERRIDE_ID",
            table: "BILLING_ARRANGEMENT_PAYOR",
            type: "RAW(16)",
            nullable: true);

        PayorBillingOfficeSql.Up(migrationBuilder, oracle: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        PayorBillingOfficeSql.Down(migrationBuilder);

        migrationBuilder.DropColumn(
            name: "BILLING_OFFICE_ID",
            table: "PREBILL_PAYOR_TOTAL");

        migrationBuilder.DropColumn(
            name: "BILLING_OFFICE_OVERRIDE_ID",
            table: "BILLING_ARRANGEMENT_PAYOR");
    }
}
