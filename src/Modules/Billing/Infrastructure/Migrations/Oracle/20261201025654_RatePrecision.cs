using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.Billing.Infrastructure.Migrations.Oracle;

/// <summary>
/// Rates and amounts keep 10 decimal places. Oracle changes a column's scale only when it is empty (ORA-01440), and the
/// provider's AlterColumn misses a Tenant schema reached through CURRENT_SCHEMA (ORA-01403): each column is copied into a new
/// NUMBER(28,10) column, which then takes its name, NOT NULL and check. Safe to run again after any failure: a column that
/// already has scale 10 is left alone, and a copy column left by a failed run is reused.
/// </summary>
public partial class RatePrecision : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(Rescale("RATE_TABLE_RATE", "RATE", "NUMBER(28,10)", 10, notNull: true,
            check: "CK_RATE_TABLE_RATE_RATE CHECK (RATE BETWEEN 0 AND 99999999999999)"));
        migrationBuilder.Sql(Rescale("RATE_RULE", "PERCENT", "NUMBER(28,10)", 10));
        migrationBuilder.Sql(Rescale("RATE_RULE", "AMOUNT", "NUMBER(28,10)", 10));
        migrationBuilder.Sql(Rescale("MATTER_RATE_TERMS", "TARIFF_AMOUNT", "NUMBER(28,10)", 10));
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(Rescale("RATE_TABLE_RATE", "RATE", "NUMBER(18,4)", 4, notNull: true,
            check: "CK_RATE_TABLE_RATE_RATE CHECK (RATE BETWEEN 0 AND 99999999999999)"));
        migrationBuilder.Sql(Rescale("RATE_RULE", "PERCENT", "NUMBER(9,4)", 4));
        migrationBuilder.Sql(Rescale("RATE_RULE", "AMOUNT", "NUMBER(18,4)", 4));
        migrationBuilder.Sql(Rescale("MATTER_RATE_TERMS", "TARIFF_AMOUNT", "NUMBER(18,4)", 4));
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
