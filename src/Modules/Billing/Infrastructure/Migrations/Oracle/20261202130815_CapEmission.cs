using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.Billing.Infrastructure.Migrations.Oracle;

/// <inheritdoc />
public partial class CapEmission : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropCheckConstraint(
            name: "CK_PREBILL_LINE_KIND",
            table: "PREBILL_LINE");

        migrationBuilder.AddCheckConstraint(
            name: "CK_PREBILL_LINE_KIND",
            table: "PREBILL_LINE",
            sql: "KIND IN ('Time', 'Instalment', 'TimeInFixedFee', 'MinimumAdjustment', 'ExcessAllowance', 'InvoiceCapExcess', 'CarriedBalanceDraw', 'OverallCapExcess')");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropCheckConstraint(
            name: "CK_PREBILL_LINE_KIND",
            table: "PREBILL_LINE");

        migrationBuilder.AddCheckConstraint(
            name: "CK_PREBILL_LINE_KIND",
            table: "PREBILL_LINE",
            sql: "KIND IN ('Time', 'Instalment', 'TimeInFixedFee', 'MinimumAdjustment', 'ExcessAllowance')");
    }
}
