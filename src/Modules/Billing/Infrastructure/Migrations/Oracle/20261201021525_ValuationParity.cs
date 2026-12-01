using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.Billing.Infrastructure.Migrations.Oracle;

/// <inheritdoc />
public partial class ValuationParity : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "VALUATION_PARITY",
            columns: table => new
            {
                ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                RUN_ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                RUN_AT = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: false),
                TIME_ENTRY_ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                LEGACY_ID = table.Column<string>(type: "NVARCHAR2(100)", maxLength: 100, nullable: true),
                MATTER_ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                PROFESSIONAL_ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                ENTRY_MONTH = table.Column<string>(type: "NVARCHAR2(10)", nullable: false),
                MINUTES = table.Column<int>(type: "NUMBER(10)", nullable: false),
                BILLING_STATUS = table.Column<string>(type: "NVARCHAR2(20)", maxLength: 20, nullable: false),
                OUTCOME = table.Column<string>(type: "NVARCHAR2(60)", maxLength: 60, nullable: false),
                LEGACY_RATE = table.Column<decimal>(type: "DECIMAL(24,10)", precision: 24, scale: 10, nullable: true),
                LEGACY_VALUE = table.Column<decimal>(type: "DECIMAL(24,10)", precision: 24, scale: 10, nullable: true),
                LEGACY_CURRENCY = table.Column<string>(type: "NVARCHAR2(10)", maxLength: 10, nullable: true),
                RATE_VALUE = table.Column<decimal>(type: "DECIMAL(24,10)", precision: 24, scale: 10, nullable: false),
                ENTRY_VALUE = table.Column<decimal>(type: "DECIMAL(24,10)", precision: 24, scale: 10, nullable: false),
                CURRENCY = table.Column<string>(type: "NVARCHAR2(10)", maxLength: 10, nullable: true),
                PROBLEM = table.Column<string>(type: "NVARCHAR2(60)", maxLength: 60, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_VALUATION_PARITY", x => x.ID);
            });

        migrationBuilder.CreateIndex(
            name: "IX_VALUATION_PARITY_RUN_AT",
            table: "VALUATION_PARITY",
            column: "RUN_AT");

        migrationBuilder.CreateIndex(
            name: "IX_VALUATION_PARITY_RUN_ID_OUTCOME",
            table: "VALUATION_PARITY",
            columns: new[] { "RUN_ID", "OUTCOME" });

        migrationBuilder.CreateIndex(
            name: "IX_VALUATION_PARITY_TIME_ENTRY_ID",
            table: "VALUATION_PARITY",
            column: "TIME_ENTRY_ID");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "VALUATION_PARITY");
    }
}
