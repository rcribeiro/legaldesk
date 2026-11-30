using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Platform.Calendar.Infrastructure.Migrations.Oracle;

/// <inheritdoc />
public partial class FirmHolidays : Microsoft.EntityFrameworkCore.Migrations.Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "FIRM_HOLIDAY",
            columns: table => new
            {
                ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                HOLIDAY_DATE = table.Column<string>(type: "NVARCHAR2(10)", nullable: false),
                EVERY_YEAR = table.Column<bool>(type: "NUMBER(1)", nullable: false),
                NAME = table.Column<string>(type: "NVARCHAR2(100)", maxLength: 100, nullable: false),
                LEGACY_SOURCE = table.Column<string>(type: "NVARCHAR2(60)", maxLength: 60, nullable: true),
                LEGACY_ID = table.Column<string>(type: "NVARCHAR2(100)", maxLength: 100, nullable: true),
                CREATED_BY = table.Column<string>(type: "NVARCHAR2(200)", maxLength: 200, nullable: false),
                CREATED_AT = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: false),
                UPDATED_BY = table.Column<string>(type: "NVARCHAR2(200)", maxLength: 200, nullable: false),
                UPDATED_AT = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: false),
                VERSION = table.Column<int>(type: "NUMBER(10)", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_FIRM_HOLIDAY", x => x.ID);
            });

        migrationBuilder.CreateIndex(
            name: "IX_FIRM_HOLIDAY_HOLIDAY_DATE_EVERY_YEAR",
            table: "FIRM_HOLIDAY",
            columns: new[] { "HOLIDAY_DATE", "EVERY_YEAR" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_FIRM_HOLIDAY_LEGACY_SOURCE_LEGACY_ID",
            table: "FIRM_HOLIDAY",
            columns: new[] { "LEGACY_SOURCE", "LEGACY_ID" },
            unique: true,
            filter: "\"LEGACY_SOURCE\" IS NOT NULL AND \"LEGACY_ID\" IS NOT NULL");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "FIRM_HOLIDAY");
    }
}
