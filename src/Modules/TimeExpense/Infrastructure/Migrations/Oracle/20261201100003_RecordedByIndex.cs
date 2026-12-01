using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.TimeExpense.Infrastructure.Migrations.Oracle;

/// <summary>
/// <c>TIME_ENTRY (CREATED_BY, WORKED_ON)</c> (ADR-0036 §11; docs/specs/access-by-permission.md §4). Safe to run again after any
/// failure: an index left unusable by a failed build is dropped, the index is built ONLINE where the edition allows it
/// (ORA-00439 otherwise: a plain build), and checked to be valid.
/// </summary>
public partial class RecordedByIndex : Migration
{
    internal const string Index = "IX_TIME_ENTRY_CREATED_BY_WORKED_ON";

    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql($"""
        DECLARE
          v_owner VARCHAR2(128) := SYS_CONTEXT('USERENV', 'CURRENT_SCHEMA');
          v_count NUMBER;
        BEGIN
          SELECT COUNT(*) INTO v_count FROM ALL_INDEXES WHERE OWNER = v_owner AND INDEX_NAME = '{Index}' AND STATUS <> 'VALID';
          IF v_count > 0 THEN
            EXECUTE IMMEDIATE 'DROP INDEX {Index}';
          END IF;
          SELECT COUNT(*) INTO v_count FROM ALL_INDEXES WHERE OWNER = v_owner AND INDEX_NAME = '{Index}';
          IF v_count = 0 THEN
            BEGIN
              EXECUTE IMMEDIATE 'CREATE INDEX {Index} ON TIME_ENTRY (CREATED_BY, WORKED_ON) ONLINE';
            EXCEPTION
              WHEN OTHERS THEN
                IF SQLCODE = -439 THEN
                  EXECUTE IMMEDIATE 'CREATE INDEX {Index} ON TIME_ENTRY (CREATED_BY, WORKED_ON)';
                ELSE
                  RAISE;
                END IF;
            END;
          END IF;
          SELECT COUNT(*) INTO v_count FROM ALL_INDEXES WHERE OWNER = v_owner AND INDEX_NAME = '{Index}' AND STATUS = 'VALID';
          IF v_count = 0 THEN
            RAISE_APPLICATION_ERROR(-20001, 'Index {Index} is not valid after its build: run the migration again.');
          END IF;
        END;
        """);

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql($"""
        DECLARE
          v_count NUMBER;
        BEGIN
          SELECT COUNT(*) INTO v_count FROM ALL_INDEXES WHERE OWNER = SYS_CONTEXT('USERENV', 'CURRENT_SCHEMA') AND INDEX_NAME = '{Index}';
          IF v_count > 0 THEN
            EXECUTE IMMEDIATE 'DROP INDEX {Index}';
          END IF;
        END;
        """);
}
