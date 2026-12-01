using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.Billing.Infrastructure.Migrations.Oracle;

/// <inheritdoc />
public partial class PayorDiscountOverride : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<decimal>(
            name: "DISCOUNT_OVERRIDE_PERCENT",
            table: "BILLING_ARRANGEMENT_PAYOR",
            type: "DECIMAL(5,2)",
            precision: 5,
            scale: 2,
            nullable: true);

        migrationBuilder.AddCheckConstraint(
            name: "CK_BILLING_ARRANGEMENT_PAYOR_DISCOUNT_OVERRIDE_PERCENT",
            table: "BILLING_ARRANGEMENT_PAYOR",
            sql: "DISCOUNT_OVERRIDE_PERCENT BETWEEN -99.99 AND 100");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropCheckConstraint(
            name: "CK_BILLING_ARRANGEMENT_PAYOR_DISCOUNT_OVERRIDE_PERCENT",
            table: "BILLING_ARRANGEMENT_PAYOR");

        migrationBuilder.DropColumn(
            name: "DISCOUNT_OVERRIDE_PERCENT",
            table: "BILLING_ARRANGEMENT_PAYOR");
    }
}
