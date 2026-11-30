using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.Billing.Infrastructure.Migrations.Oracle;

/// <inheritdoc />
public partial class FeeTypes : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "FEE_TYPE",
            columns: table => new
            {
                ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                CODE = table.Column<string>(type: "NVARCHAR2(10)", maxLength: 10, nullable: false),
                NAME = table.Column<string>(type: "NVARCHAR2(100)", maxLength: 100, nullable: false),
                NAME_EN = table.Column<string>(type: "NVARCHAR2(100)", maxLength: 100, nullable: true),
                NAME_ES = table.Column<string>(type: "NVARCHAR2(100)", maxLength: 100, nullable: true),
                NAME_SEARCH = table.Column<string>(type: "NVARCHAR2(100)", maxLength: 100, nullable: true),
                METHOD = table.Column<string>(type: "NVARCHAR2(30)", maxLength: 30, nullable: false),
                ACTIVE = table.Column<bool>(type: "NUMBER(1)", nullable: false),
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
                table.PrimaryKey("PK_FEE_TYPE", x => x.ID);
                table.CheckConstraint("CK_FEE_TYPE_METHOD", "METHOD IN ('Hourly', 'HourlyOverallCap', 'HourlyInvoiceCap', 'FixedInstalments', 'Mixed', 'MinimumValue', 'NoCharge')");
            });

        migrationBuilder.CreateIndex(
            name: "IX_FEE_TYPE_CODE",
            table: "FEE_TYPE",
            column: "CODE",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_FEE_TYPE_LEGACY_SOURCE_LEGACY_ID",
            table: "FEE_TYPE",
            columns: new[] { "LEGACY_SOURCE", "LEGACY_ID" },
            unique: true,
            filter: "\"LEGACY_SOURCE\" IS NOT NULL AND \"LEGACY_ID\" IS NOT NULL");

        migrationBuilder.CreateIndex(
            name: "IX_FEE_TYPE_NAME_SEARCH",
            table: "FEE_TYPE",
            column: "NAME_SEARCH");

        // Codes are unique ignoring case (the service checks first; this refuses two saves at once).
        migrationBuilder.Sql("CREATE UNIQUE INDEX UX_FEE_TYPE_CODE_UPPER ON FEE_TYPE (UPPER(CODE))");

        // Seeded Fee Types and the billing-arrangements.fee-types Permission (ADR-0045 §8, ADR-0036 §10); see FeeTypesSeed.
        FeeTypesSeed.Up(migrationBuilder, oracle: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        FeeTypesSeed.Down(migrationBuilder);
        migrationBuilder.Sql("DROP INDEX UX_FEE_TYPE_CODE_UPPER");
        migrationBuilder.DropTable(
            name: "FEE_TYPE");
    }
}
