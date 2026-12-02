using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.Billing.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class CurrencyCheck : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "currency_check",
                table: "rate_table",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "None");

            migrationBuilder.AddColumn<string>(
                name: "cap_currency_check",
                table: "billing_arrangement",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "None");

            migrationBuilder.AddColumn<string>(
                name: "currency_check",
                table: "billing_arrangement",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "None");

            migrationBuilder.AddCheckConstraint(
                name: "CK_RATE_TABLE_CURRENCY_CHECK",
                table: "rate_table",
                sql: "currency_check IN ('None', 'Unconfirmed', 'Confirmed')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_BILLING_ARRANGEMENT_CAP_CURRENCY_CHECK",
                table: "billing_arrangement",
                sql: "cap_currency_check IN ('None', 'Unconfirmed', 'Confirmed')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_BILLING_ARRANGEMENT_CURRENCY_CHECK",
                table: "billing_arrangement",
                sql: "currency_check IN ('None', 'Unconfirmed', 'Confirmed')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_RATE_TABLE_CURRENCY_CHECK",
                table: "rate_table");

            migrationBuilder.DropCheckConstraint(
                name: "CK_BILLING_ARRANGEMENT_CAP_CURRENCY_CHECK",
                table: "billing_arrangement");

            migrationBuilder.DropCheckConstraint(
                name: "CK_BILLING_ARRANGEMENT_CURRENCY_CHECK",
                table: "billing_arrangement");

            migrationBuilder.DropColumn(
                name: "currency_check",
                table: "rate_table");

            migrationBuilder.DropColumn(
                name: "cap_currency_check",
                table: "billing_arrangement");

            migrationBuilder.DropColumn(
                name: "currency_check",
                table: "billing_arrangement");
        }
    }
}
