using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.Billing.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class FixedCorrectionAndExchangeRateDate : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "exchange_rate_date",
                table: "billing_arrangement",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "issue-date");

            migrationBuilder.AddColumn<string>(
                name: "fixed_correction_rate_from",
                table: "billing_arrangement",
                type: "character varying(10)",
                maxLength: 10,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "fixed_correction_rate_to",
                table: "billing_arrangement",
                type: "character varying(10)",
                maxLength: 10,
                nullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "CK_BILLING_ARRANGEMENT_EXCHANGE_RATE_DATE",
                table: "billing_arrangement",
                sql: "exchange_rate_date IN ('prebill-date', 'issue-date')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_BILLING_ARRANGEMENT_EXCHANGE_RATE_DATE",
                table: "billing_arrangement");

            migrationBuilder.DropColumn(
                name: "exchange_rate_date",
                table: "billing_arrangement");

            migrationBuilder.DropColumn(
                name: "fixed_correction_rate_from",
                table: "billing_arrangement");

            migrationBuilder.DropColumn(
                name: "fixed_correction_rate_to",
                table: "billing_arrangement");
        }
    }
}
