using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Platform.Indicators.Infrastructure.Migrations.Oracle;

/// <inheritdoc />
public partial class Indicators : Microsoft.EntityFrameworkCore.Migrations.Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "CORRECTION_INDEX",
            columns: table => new
            {
                ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                CODE = table.Column<string>(type: "NVARCHAR2(20)", maxLength: 20, nullable: false),
                NAME = table.Column<string>(type: "NVARCHAR2(100)", maxLength: 100, nullable: false),
                KIND = table.Column<string>(type: "NVARCHAR2(30)", maxLength: 30, nullable: false),
                SOURCE = table.Column<string>(type: "NVARCHAR2(10)", maxLength: 10, nullable: false),
                SERIES_CODE = table.Column<int>(type: "NUMBER(10)", nullable: true),
                ACTIVE = table.Column<bool>(type: "NUMBER(1)", nullable: false),
                UPDATED_BY = table.Column<string>(type: "NVARCHAR2(200)", maxLength: 200, nullable: false),
                UPDATED_AT = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: false),
                LEGACY_SOURCE = table.Column<string>(type: "NVARCHAR2(60)", maxLength: 60, nullable: true),
                LEGACY_ID = table.Column<string>(type: "NVARCHAR2(100)", maxLength: 100, nullable: true),
                VERSION = table.Column<int>(type: "NUMBER(10)", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_CORRECTION_INDEX", x => x.ID);
                table.CheckConstraint("CK_CORRECTION_INDEX_KIND", "KIND IN ('MonthlyPercent', 'AccumulatedDecreasing', 'AccumulatedIncreasing', 'Factor')");
                table.CheckConstraint("CK_CORRECTION_INDEX_SOURCE", "SOURCE IN ('BcbSgs', 'Tenant')");
            });

        migrationBuilder.CreateTable(
            name: "CURRENCY",
            columns: table => new
            {
                CODE = table.Column<string>(type: "NVARCHAR2(10)", maxLength: 10, nullable: false),
                ISO_CODE = table.Column<string>(type: "NVARCHAR2(3)", maxLength: 3, nullable: true),
                NAME = table.Column<string>(type: "NVARCHAR2(100)", maxLength: 100, nullable: false),
                SYMBOL = table.Column<string>(type: "NVARCHAR2(10)", maxLength: 10, nullable: true),
                DECIMALS = table.Column<int>(type: "NUMBER(10)", nullable: false),
                ACTIVE = table.Column<bool>(type: "NUMBER(1)", nullable: false),
                UPDATED_BY = table.Column<string>(type: "NVARCHAR2(200)", maxLength: 200, nullable: false),
                UPDATED_AT = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: false),
                LEGACY_SOURCE = table.Column<string>(type: "NVARCHAR2(60)", maxLength: 60, nullable: true),
                LEGACY_ID = table.Column<string>(type: "NVARCHAR2(100)", maxLength: 100, nullable: true),
                VERSION = table.Column<int>(type: "NUMBER(10)", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_CURRENCY", x => x.CODE);
                table.CheckConstraint("CK_CURRENCY_DECIMALS", "DECIMALS BETWEEN 0 AND 4");
            });

        migrationBuilder.CreateTable(
            name: "EXCHANGE_RATE",
            columns: table => new
            {
                ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                FROM_CURRENCY = table.Column<string>(type: "NVARCHAR2(10)", maxLength: 10, nullable: false),
                TO_CURRENCY = table.Column<string>(type: "NVARCHAR2(10)", maxLength: 10, nullable: false),
                RATE_DATE = table.Column<string>(type: "NVARCHAR2(10)", nullable: false),
                RATE = table.Column<decimal>(type: "DECIMAL(18,10)", precision: 18, scale: 10, nullable: false),
                SOURCE = table.Column<string>(type: "NVARCHAR2(10)", maxLength: 10, nullable: false),
                BULLETIN = table.Column<string>(type: "NVARCHAR2(40)", maxLength: 40, nullable: true),
                NOTE = table.Column<string>(type: "NVARCHAR2(200)", maxLength: 200, nullable: true),
                UPDATED_BY = table.Column<string>(type: "NVARCHAR2(200)", maxLength: 200, nullable: false),
                UPDATED_AT = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: false),
                LEGACY_SOURCE = table.Column<string>(type: "NVARCHAR2(60)", maxLength: 60, nullable: true),
                LEGACY_ID = table.Column<string>(type: "NVARCHAR2(100)", maxLength: 100, nullable: true),
                VERSION = table.Column<int>(type: "NUMBER(10)", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_EXCHANGE_RATE", x => x.ID);
                table.CheckConstraint("CK_EXCHANGE_RATE_POSITIVE", "RATE > 0");
                table.CheckConstraint("CK_EXCHANGE_RATE_SOURCE", "SOURCE IN ('Ptax', 'Tenant', 'Legacy')");
            });

        migrationBuilder.CreateTable(
            name: "INDICATOR_CHANGE",
            columns: table => new
            {
                ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                KIND = table.Column<string>(type: "NVARCHAR2(20)", maxLength: 20, nullable: false),
                SUBJECT = table.Column<string>(type: "NVARCHAR2(100)", maxLength: 100, nullable: false),
                BEFORE = table.Column<string>(type: "NVARCHAR2(100)", maxLength: 100, nullable: true),
                AFTER = table.Column<string>(type: "NVARCHAR2(100)", maxLength: 100, nullable: true),
                CHANGED_BY = table.Column<string>(type: "NVARCHAR2(200)", maxLength: 200, nullable: false),
                CHANGED_AT = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_INDICATOR_CHANGE", x => x.ID);
            });

        migrationBuilder.CreateTable(
            name: "INDICATOR_STAMP",
            columns: table => new
            {
                ID = table.Column<int>(type: "NUMBER(10)", nullable: false),
                STAMP_VALUE = table.Column<long>(type: "NUMBER(19)", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_INDICATOR_STAMP", x => x.ID);
            });

        migrationBuilder.CreateTable(
            name: "CORRECTION_INDEX_VALUE",
            columns: table => new
            {
                INDEX_ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                VALUE_MONTH = table.Column<string>(type: "NVARCHAR2(10)", nullable: false),
                INDEX_VALUE = table.Column<decimal>(type: "DECIMAL(18,10)", precision: 18, scale: 10, nullable: false),
                ORIGIN = table.Column<string>(type: "NVARCHAR2(10)", maxLength: 10, nullable: false),
                NOTE = table.Column<string>(type: "NVARCHAR2(200)", maxLength: 200, nullable: true),
                UPDATED_BY = table.Column<string>(type: "NVARCHAR2(200)", maxLength: 200, nullable: false),
                UPDATED_AT = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_CORRECTION_INDEX_VALUE", x => new { x.INDEX_ID, x.VALUE_MONTH });
                table.ForeignKey(
                    name: "FK_CORRECTION_INDEX_VALUE_CORRECTION_INDEX_INDEX_ID",
                    column: x => x.INDEX_ID,
                    principalTable: "CORRECTION_INDEX",
                    principalColumn: "ID",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "IX_CORRECTION_INDEX_CODE",
            table: "CORRECTION_INDEX",
            column: "CODE",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_CORRECTION_INDEX_LEGACY_SOURCE_LEGACY_ID",
            table: "CORRECTION_INDEX",
            columns: new[] { "LEGACY_SOURCE", "LEGACY_ID" },
            unique: true,
            filter: "\"LEGACY_SOURCE\" IS NOT NULL AND \"LEGACY_ID\" IS NOT NULL");

        migrationBuilder.CreateIndex(
            name: "IX_CURRENCY_ISO_CODE",
            table: "CURRENCY",
            column: "ISO_CODE");

        migrationBuilder.CreateIndex(
            name: "IX_CURRENCY_LEGACY_SOURCE_LEGACY_ID",
            table: "CURRENCY",
            columns: new[] { "LEGACY_SOURCE", "LEGACY_ID" },
            unique: true,
            filter: "\"LEGACY_SOURCE\" IS NOT NULL AND \"LEGACY_ID\" IS NOT NULL");

        migrationBuilder.CreateIndex(
            name: "IX_EXCHANGE_RATE_FROM_CURRENCY_TO_CURRENCY_RATE_DATE_SOURCE",
            table: "EXCHANGE_RATE",
            columns: new[] { "FROM_CURRENCY", "TO_CURRENCY", "RATE_DATE", "SOURCE" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_EXCHANGE_RATE_LEGACY_SOURCE_LEGACY_ID",
            table: "EXCHANGE_RATE",
            columns: new[] { "LEGACY_SOURCE", "LEGACY_ID" },
            unique: true,
            filter: "\"LEGACY_SOURCE\" IS NOT NULL AND \"LEGACY_ID\" IS NOT NULL");

        migrationBuilder.CreateIndex(
            name: "IX_INDICATOR_CHANGE_CHANGED_AT",
            table: "INDICATOR_CHANGE",
            column: "CHANGED_AT");

        IndicatorsSeed.Up(migrationBuilder, oracle: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        IndicatorsSeed.Down(migrationBuilder);

        migrationBuilder.DropTable(
            name: "CORRECTION_INDEX_VALUE");

        migrationBuilder.DropTable(
            name: "CURRENCY");

        migrationBuilder.DropTable(
            name: "EXCHANGE_RATE");

        migrationBuilder.DropTable(
            name: "INDICATOR_CHANGE");

        migrationBuilder.DropTable(
            name: "INDICATOR_STAMP");

        migrationBuilder.DropTable(
            name: "CORRECTION_INDEX");
    }
}
