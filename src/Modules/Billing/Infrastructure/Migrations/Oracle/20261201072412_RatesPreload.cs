using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.Billing.Infrastructure.Migrations.Oracle;

/// <inheritdoc />
public partial class RatesPreload : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        // Oracle changes a scale only on an empty column (ORA-01440) and the provider's AlterColumn misses a Tenant schema
        // (ORA-01403): each rate column is copied into a NUMBER(28,10) column that takes its name, NOT NULL and check.
        migrationBuilder.Sql(Rescale("RATE_TABLE_RATE", "RATE", "NUMBER(28,10)", 10, notNull: true,
        check: "CK_RATE_TABLE_RATE_RATE CHECK (RATE BETWEEN 0 AND 99999999999999)"));
        migrationBuilder.Sql(Rescale("RATE_RULE", "PERCENT", "NUMBER(28,10)", 10));
        migrationBuilder.Sql(Rescale("RATE_RULE", "AMOUNT", "NUMBER(28,10)", 10));
        migrationBuilder.Sql(Rescale("MATTER_RATE_TERMS", "TARIFF_AMOUNT", "NUMBER(28,10)", 10));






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
        migrationBuilder.Sql(Rescale("RATE_TABLE_RATE", "RATE", "NUMBER(18,4)", 4, notNull: true,
        check: "CK_RATE_TABLE_RATE_RATE CHECK (RATE BETWEEN 0 AND 99999999999999)"));
        migrationBuilder.Sql(Rescale("RATE_RULE", "PERCENT", "NUMBER(9,4)", 4));
        migrationBuilder.Sql(Rescale("RATE_RULE", "AMOUNT", "NUMBER(18,4)", 4));
        migrationBuilder.Sql(Rescale("MATTER_RATE_TERMS", "TARIFF_AMOUNT", "NUMBER(18,4)", 4));


        migrationBuilder.DropTable(
            name: "VALUATION_PARITY");



    }

    private static string Rescale(string table, string column, string type, int scale, bool notNull = false, string check = null) => $"""
        DECLARE
          v_owner VARCHAR2(128) := SYS_CONTEXT('USERENV', 'CURRENT_SCHEMA');
          v_count NUMBER;
        BEGIN
          SELECT COUNT(*) INTO v_count FROM ALL_TAB_COLUMNS
            WHERE OWNER = v_owner AND TABLE_NAME = '{table}' AND COLUMN_NAME = '{column}' AND DATA_SCALE = {scale};
          IF v_count = 0 THEN
            SELECT COUNT(*) INTO v_count FROM ALL_TAB_COLUMNS WHERE OWNER = v_owner AND TABLE_NAME = '{table}' AND COLUMN_NAME = '{column}_NEW';
            IF v_count = 0 THEN
              EXECUTE IMMEDIATE 'ALTER TABLE {table} ADD ({column}_NEW {type})';
            END IF;
            EXECUTE IMMEDIATE 'UPDATE {table} SET {column}_NEW = {column}';
            EXECUTE IMMEDIATE 'ALTER TABLE {table} DROP COLUMN {column}';
            EXECUTE IMMEDIATE 'ALTER TABLE {table} RENAME COLUMN {column}_NEW TO {column}';
            {(notNull ? $"EXECUTE IMMEDIATE 'ALTER TABLE {table} MODIFY ({column} NOT NULL)';" : "NULL;")}
            {(check is null ? "NULL;" : $"EXECUTE IMMEDIATE 'ALTER TABLE {table} ADD CONSTRAINT {check.Replace("'", "''")}';")}
          END IF;
        END;
        """;
}
