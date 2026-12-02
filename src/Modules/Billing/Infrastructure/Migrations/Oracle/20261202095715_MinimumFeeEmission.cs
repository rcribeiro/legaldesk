using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.Billing.Infrastructure.Migrations.Oracle;

/// <inheritdoc />
public partial class MinimumFeeEmission : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropCheckConstraint(
            name: "CK_PREBILL_LINE_KIND",
            table: "PREBILL_LINE");

        migrationBuilder.AddColumn<bool>(
            name: "METHOD_TERMS_FROM_PRELOAD",
            table: "BILLING_ARRANGEMENT",
            type: "NUMBER(1)",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AddCheckConstraint(
            name: "CK_PREBILL_LINE_KIND",
            table: "PREBILL_LINE",
            sql: "KIND IN ('Time', 'Instalment', 'TimeInFixedFee', 'MinimumAdjustment')");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropCheckConstraint(
            name: "CK_PREBILL_LINE_KIND",
            table: "PREBILL_LINE");

        migrationBuilder.DropColumn(
            name: "METHOD_TERMS_FROM_PRELOAD",
            table: "BILLING_ARRANGEMENT");

        migrationBuilder.AddCheckConstraint(
            name: "CK_PREBILL_LINE_KIND",
            table: "PREBILL_LINE",
            sql: "KIND IN ('Time', 'Instalment', 'TimeInFixedFee')");
    }
}
