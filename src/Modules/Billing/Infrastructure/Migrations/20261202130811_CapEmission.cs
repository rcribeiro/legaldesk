using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.Billing.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class CapEmission : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_PREBILL_LINE_KIND",
                table: "prebill_line");

            migrationBuilder.AddCheckConstraint(
                name: "CK_PREBILL_LINE_KIND",
                table: "prebill_line",
                sql: "kind IN ('Time', 'Instalment', 'TimeInFixedFee', 'MinimumAdjustment', 'ExcessAllowance', 'InvoiceCapExcess', 'CarriedBalanceDraw', 'OverallCapExcess')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_PREBILL_LINE_KIND",
                table: "prebill_line");

            migrationBuilder.AddCheckConstraint(
                name: "CK_PREBILL_LINE_KIND",
                table: "prebill_line",
                sql: "kind IN ('Time', 'Instalment', 'TimeInFixedFee', 'MinimumAdjustment', 'ExcessAllowance')");
        }
    }
}
