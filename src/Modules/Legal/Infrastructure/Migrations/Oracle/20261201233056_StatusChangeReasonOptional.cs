using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.Legal.Infrastructure.Migrations.Oracle;

/// <inheritdoc />
public partial class StatusChangeReasonOptional : Migration
{
    private static readonly string[] Tables = ["MATTER_STATUS_CHANGE", "CLIENT_STATUS_CHANGE"];

    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        // Plain DDL: the provider's AlterColumn looks the column up in USER_TAB_COLUMNS, which misses a Tenant schema reached through
        // CURRENT_SCHEMA (ORA-01403). Guarded on the current schema's column, so a re-run never raises ORA-01451.
        foreach (var table in Tables)
        {
            migrationBuilder.Sql(SetNullable(table, nullable: true));
        }
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        foreach (var table in Tables)
        {
            // A change saved without a reason gets a visible placeholder before the column is required again ('' would be NULL here).
            migrationBuilder.Sql($"UPDATE {table} SET REASON = '-' WHERE REASON IS NULL");
            migrationBuilder.Sql(SetNullable(table, nullable: false));
        }
    }

    private static string SetNullable(string table, bool nullable) => $"""
        DECLARE
          v_nullable VARCHAR2(1);
        BEGIN
          SELECT NULLABLE INTO v_nullable FROM ALL_TAB_COLUMNS
           WHERE OWNER = SYS_CONTEXT('USERENV', 'CURRENT_SCHEMA') AND TABLE_NAME = '{table}' AND COLUMN_NAME = 'REASON';
          IF v_nullable = '{(nullable ? "N" : "Y")}' THEN
            EXECUTE IMMEDIATE 'ALTER TABLE {table} MODIFY (REASON {(nullable ? "NULL" : "NOT NULL")})';
          END IF;
        END;
        """;
}
