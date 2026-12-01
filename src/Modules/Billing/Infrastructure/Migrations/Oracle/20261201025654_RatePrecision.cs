using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.Billing.Infrastructure.Migrations.Oracle;

/// <inheritdoc />
public partial class RatePrecision : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AlterColumn<decimal>(
            name: "RATE",
            table: "RATE_TABLE_RATE",
            type: "DECIMAL(28,10)",
            precision: 28,
            scale: 10,
            nullable: false,
            oldClrType: typeof(decimal),
            oldType: "DECIMAL(18,4)",
            oldPrecision: 18,
            oldScale: 4);

        migrationBuilder.AlterColumn<decimal>(
            name: "PERCENT",
            table: "RATE_RULE",
            type: "DECIMAL(28,10)",
            precision: 28,
            scale: 10,
            nullable: true,
            oldClrType: typeof(decimal),
            oldType: "DECIMAL(9,4)",
            oldPrecision: 9,
            oldScale: 4,
            oldNullable: true);

        migrationBuilder.AlterColumn<decimal>(
            name: "AMOUNT",
            table: "RATE_RULE",
            type: "DECIMAL(28,10)",
            precision: 28,
            scale: 10,
            nullable: true,
            oldClrType: typeof(decimal),
            oldType: "DECIMAL(18,4)",
            oldPrecision: 18,
            oldScale: 4,
            oldNullable: true);

        migrationBuilder.AlterColumn<decimal>(
            name: "TARIFF_AMOUNT",
            table: "MATTER_RATE_TERMS",
            type: "DECIMAL(28,10)",
            precision: 28,
            scale: 10,
            nullable: true,
            oldClrType: typeof(decimal),
            oldType: "DECIMAL(18,4)",
            oldPrecision: 18,
            oldScale: 4,
            oldNullable: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AlterColumn<decimal>(
            name: "RATE",
            table: "RATE_TABLE_RATE",
            type: "DECIMAL(18,4)",
            precision: 18,
            scale: 4,
            nullable: false,
            oldClrType: typeof(decimal),
            oldType: "DECIMAL(28,10)",
            oldPrecision: 28,
            oldScale: 10);

        migrationBuilder.AlterColumn<decimal>(
            name: "PERCENT",
            table: "RATE_RULE",
            type: "DECIMAL(9,4)",
            precision: 9,
            scale: 4,
            nullable: true,
            oldClrType: typeof(decimal),
            oldType: "DECIMAL(28,10)",
            oldPrecision: 28,
            oldScale: 10,
            oldNullable: true);

        migrationBuilder.AlterColumn<decimal>(
            name: "AMOUNT",
            table: "RATE_RULE",
            type: "DECIMAL(18,4)",
            precision: 18,
            scale: 4,
            nullable: true,
            oldClrType: typeof(decimal),
            oldType: "DECIMAL(28,10)",
            oldPrecision: 28,
            oldScale: 10,
            oldNullable: true);

        migrationBuilder.AlterColumn<decimal>(
            name: "TARIFF_AMOUNT",
            table: "MATTER_RATE_TERMS",
            type: "DECIMAL(18,4)",
            precision: 18,
            scale: 4,
            nullable: true,
            oldClrType: typeof(decimal),
            oldType: "DECIMAL(28,10)",
            oldPrecision: 28,
            oldScale: 10,
            oldNullable: true);
    }
}
