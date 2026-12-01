using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.Billing.Infrastructure.Migrations.Oracle;

/// <inheritdoc />
public partial class PrebillParity : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "PREBILL_PARITY_AMOUNT",
            columns: table => new
            {
                ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                RUN_ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                UNIT_ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                AMOUNT_LEVEL = table.Column<string>(type: "NVARCHAR2(10)", maxLength: 10, nullable: false),
                LEGACY_KEY = table.Column<string>(type: "NVARCHAR2(100)", maxLength: 100, nullable: false),
                MATTER_ID = table.Column<Guid>(type: "RAW(16)", nullable: true),
                LEGACY_GROSS = table.Column<decimal>(type: "DECIMAL(19,2)", precision: 19, scale: 2, nullable: false),
                OUR_GROSS = table.Column<decimal>(type: "DECIMAL(19,2)", precision: 19, scale: 2, nullable: false),
                LEGACY_DISCOUNTS = table.Column<decimal>(type: "DECIMAL(19,2)", precision: 19, scale: 2, nullable: false),
                OUR_DISCOUNTS = table.Column<decimal>(type: "DECIMAL(19,2)", precision: 19, scale: 2, nullable: false),
                PREDICTED = table.Column<bool>(type: "NUMBER(1)", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_PREBILL_PARITY_AMOUNT", x => x.ID);
                table.CheckConstraint("CK_PREBILL_PARITY_AMOUNT_AMOUNT_LEVEL", "AMOUNT_LEVEL IN ('Matter', 'Payor')");
            });

        migrationBuilder.CreateTable(
            name: "PREBILL_PARITY_LINE",
            columns: table => new
            {
                ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                RUN_ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                UNIT_ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                LEGACY_ID = table.Column<string>(type: "NVARCHAR2(100)", maxLength: 100, nullable: false),
                TIME_ENTRY_ID = table.Column<Guid>(type: "RAW(16)", nullable: true),
                MATTER_ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                LEGACY_VALUE = table.Column<decimal>(type: "DECIMAL(24,10)", precision: 24, scale: 10, nullable: false),
                OUR_VALUE = table.Column<decimal>(type: "DECIMAL(24,10)", precision: 24, scale: 10, nullable: true),
                OUTCOME = table.Column<string>(type: "NVARCHAR2(60)", maxLength: 60, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_PREBILL_PARITY_LINE", x => x.ID);
            });

        migrationBuilder.CreateTable(
            name: "PREBILL_PARITY_UNIT",
            columns: table => new
            {
                ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                RUN_ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                RUN_AT = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: false),
                UNIT_KEY = table.Column<string>(type: "NVARCHAR2(100)", maxLength: 100, nullable: false),
                PREBILL_NUMBER = table.Column<long>(type: "NUMBER(19)", nullable: false),
                KIND = table.Column<string>(type: "NVARCHAR2(10)", maxLength: 10, nullable: false),
                SITUATION = table.Column<string>(type: "NVARCHAR2(10)", maxLength: 10, nullable: true),
                REFERENCE_MONTH = table.Column<string>(type: "NVARCHAR2(10)", nullable: true),
                CLIENT_CODE = table.Column<string>(type: "NVARCHAR2(50)", maxLength: 50, nullable: true),
                CURRENCY = table.Column<string>(type: "NVARCHAR2(10)", maxLength: 10, nullable: true),
                OUTCOME = table.Column<string>(type: "NVARCHAR2(60)", maxLength: 60, nullable: false),
                REASON = table.Column<string>(type: "NVARCHAR2(60)", maxLength: 60, nullable: true),
                LEGACY_TOTAL = table.Column<decimal>(type: "DECIMAL(19,2)", precision: 19, scale: 2, nullable: false),
                OUR_TOTAL = table.Column<decimal>(type: "DECIMAL(19,2)", precision: 19, scale: 2, nullable: false),
                LINES = table.Column<int>(type: "NUMBER(10)", nullable: false),
                DIFFERING_LINES = table.Column<int>(type: "NUMBER(10)", nullable: false),
                TERMS_DIFFER = table.Column<bool>(type: "NUMBER(1)", nullable: true),
                GROUPING_DIFFERS = table.Column<bool>(type: "NUMBER(1)", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_PREBILL_PARITY_UNIT", x => x.ID);
                table.CheckConstraint("CK_PREBILL_PARITY_UNIT_KIND", "KIND IN ('Open', 'Invoiced')");
            });

        migrationBuilder.CreateIndex(
            name: "IX_VALUATION_PARITY_RUN_ID_LEGACY_ID",
            table: "VALUATION_PARITY",
            columns: new[] { "RUN_ID", "LEGACY_ID" });

        migrationBuilder.CreateIndex(
            name: "IX_PREBILL_PARITY_AMOUNT_RUN_ID",
            table: "PREBILL_PARITY_AMOUNT",
            column: "RUN_ID");

        migrationBuilder.CreateIndex(
            name: "IX_PREBILL_PARITY_AMOUNT_UNIT_ID",
            table: "PREBILL_PARITY_AMOUNT",
            column: "UNIT_ID");

        migrationBuilder.CreateIndex(
            name: "IX_PREBILL_PARITY_LINE_RUN_ID",
            table: "PREBILL_PARITY_LINE",
            column: "RUN_ID");

        migrationBuilder.CreateIndex(
            name: "IX_PREBILL_PARITY_LINE_UNIT_ID",
            table: "PREBILL_PARITY_LINE",
            column: "UNIT_ID");

        migrationBuilder.CreateIndex(
            name: "IX_PREBILL_PARITY_UNIT_RUN_AT",
            table: "PREBILL_PARITY_UNIT",
            column: "RUN_AT");

        migrationBuilder.CreateIndex(
            name: "IX_PREBILL_PARITY_UNIT_RUN_ID_KIND_CURRENCY",
            table: "PREBILL_PARITY_UNIT",
            columns: new[] { "RUN_ID", "KIND", "CURRENCY" });

        migrationBuilder.CreateIndex(
            name: "IX_PREBILL_PARITY_UNIT_RUN_ID_OUTCOME_PREBILL_NUMBER",
            table: "PREBILL_PARITY_UNIT",
            columns: new[] { "RUN_ID", "OUTCOME", "PREBILL_NUMBER" });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "PREBILL_PARITY_AMOUNT");

        migrationBuilder.DropTable(
            name: "PREBILL_PARITY_LINE");

        migrationBuilder.DropTable(
            name: "PREBILL_PARITY_UNIT");

        migrationBuilder.DropIndex(
            name: "IX_VALUATION_PARITY_RUN_ID_LEGACY_ID",
            table: "VALUATION_PARITY");
    }
}
