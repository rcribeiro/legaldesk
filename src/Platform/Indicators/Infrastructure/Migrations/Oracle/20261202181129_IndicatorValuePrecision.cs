using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Platform.Indicators.Infrastructure.Migrations.Oracle
{
    /// <inheritdoc />
    public partial class IndicatorValuePrecision : Microsoft.EntityFrameworkCore.Migrations.Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<decimal>(
                name: "RATE",
                table: "EXCHANGE_RATE",
                type: "DECIMAL(28,10)",
                precision: 28,
                scale: 10,
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "DECIMAL(18,10)",
                oldPrecision: 18,
                oldScale: 10);

            migrationBuilder.AlterColumn<decimal>(
                name: "INDEX_VALUE",
                table: "CORRECTION_INDEX_VALUE",
                type: "DECIMAL(28,10)",
                precision: 28,
                scale: 10,
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "DECIMAL(18,10)",
                oldPrecision: 18,
                oldScale: 10);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<decimal>(
                name: "RATE",
                table: "EXCHANGE_RATE",
                type: "DECIMAL(18,10)",
                precision: 18,
                scale: 10,
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "DECIMAL(28,10)",
                oldPrecision: 28,
                oldScale: 10);

            migrationBuilder.AlterColumn<decimal>(
                name: "INDEX_VALUE",
                table: "CORRECTION_INDEX_VALUE",
                type: "DECIMAL(18,10)",
                precision: 18,
                scale: 10,
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "DECIMAL(28,10)",
                oldPrecision: 28,
                oldScale: 10);
        }
    }
}
