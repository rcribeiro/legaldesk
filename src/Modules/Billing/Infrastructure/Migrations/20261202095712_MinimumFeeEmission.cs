using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.Billing.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class MinimumFeeEmission : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_PREBILL_LINE_KIND",
                table: "prebill_line");

            migrationBuilder.AddColumn<bool>(
                name: "method_terms_from_preload",
                table: "billing_arrangement",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddCheckConstraint(
                name: "CK_PREBILL_LINE_KIND",
                table: "prebill_line",
                sql: "kind IN ('Time', 'Instalment', 'TimeInFixedFee', 'MinimumAdjustment')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_PREBILL_LINE_KIND",
                table: "prebill_line");

            migrationBuilder.DropColumn(
                name: "method_terms_from_preload",
                table: "billing_arrangement");

            migrationBuilder.AddCheckConstraint(
                name: "CK_PREBILL_LINE_KIND",
                table: "prebill_line",
                sql: "kind IN ('Time', 'Instalment', 'TimeInFixedFee')");
        }
    }
}
