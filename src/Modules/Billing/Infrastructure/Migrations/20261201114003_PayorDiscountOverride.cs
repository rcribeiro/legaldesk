using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.Billing.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class PayorDiscountOverride : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "discount_override_percent",
                table: "billing_arrangement_payor",
                type: "numeric(5,2)",
                precision: 5,
                scale: 2,
                nullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "CK_BILLING_ARRANGEMENT_PAYOR_DISCOUNT_OVERRIDE_PERCENT",
                table: "billing_arrangement_payor",
                sql: "discount_override_percent BETWEEN -99.99 AND 100");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_BILLING_ARRANGEMENT_PAYOR_DISCOUNT_OVERRIDE_PERCENT",
                table: "billing_arrangement_payor");

            migrationBuilder.DropColumn(
                name: "discount_override_percent",
                table: "billing_arrangement_payor");
        }
    }
}
