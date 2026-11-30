using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.TimeExpense.Infrastructure.Migrations.Oracle;

/// <summary>
/// The unbilled-time index gains <c>BILLABLE_MINUTES</c> (docs/specs/time-review-by-matter.md §4). Safe to run again after any
/// failure: an index left unusable by a failed build is dropped, the new one is built ONLINE where the edition allows it
/// (ORA-00439 otherwise: a plain build), checked to be valid, and only then is the old one dropped.
/// </summary>
public partial class UnbilledTimeIndexWithBillableTime : Migration
{
    internal const string OldIndex = "IX_TIME_ENTRY_BILLING_STATUS_BILLABLE_ON_PRE_BILL_MATTER_ID_MINUTES";
    internal const string NewIndex = "IX_TIME_ENTRY_BILLING_STATUS_BILLABLE_ON_PRE_BILL_MATTER_ID_WORKED_MINUTES_BILLABLE_MINUTES_SET";
    private const string OldColumns = "BILLING_STATUS, BILLABLE, ON_PRE_BILL, MATTER_ID, DURATION_MINUTES";
    private const string NewColumns = OldColumns + ", BILLABLE_MINUTES";

    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql(Rebuild(from: OldIndex, to: NewIndex, NewColumns));

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql(Rebuild(from: NewIndex, to: OldIndex, OldColumns));

    private static string Rebuild(string from, string to, string columns) => $"""
        DECLARE
          v_owner VARCHAR2(128) := SYS_CONTEXT('USERENV', 'CURRENT_SCHEMA');
          v_count NUMBER;
        BEGIN
          SELECT COUNT(*) INTO v_count FROM ALL_INDEXES WHERE OWNER = v_owner AND INDEX_NAME = '{to}' AND STATUS <> 'VALID';
          IF v_count > 0 THEN
            EXECUTE IMMEDIATE 'DROP INDEX {to}';
          END IF;
          SELECT COUNT(*) INTO v_count FROM ALL_INDEXES WHERE OWNER = v_owner AND INDEX_NAME = '{to}';
          IF v_count = 0 THEN
            BEGIN
              EXECUTE IMMEDIATE 'CREATE INDEX {to} ON TIME_ENTRY ({columns}) ONLINE';
            EXCEPTION
              WHEN OTHERS THEN
                IF SQLCODE = -439 THEN
                  EXECUTE IMMEDIATE 'CREATE INDEX {to} ON TIME_ENTRY ({columns})';
                ELSE
                  RAISE;
                END IF;
            END;
          END IF;
          SELECT COUNT(*) INTO v_count FROM ALL_INDEXES WHERE OWNER = v_owner AND INDEX_NAME = '{to}' AND STATUS = 'VALID';
          IF v_count = 0 THEN
            RAISE_APPLICATION_ERROR(-20001, 'Index {to} is not valid after its build: run the migration again.');
          END IF;
          SELECT COUNT(*) INTO v_count FROM ALL_INDEXES WHERE OWNER = v_owner AND INDEX_NAME = '{from}';
          IF v_count > 0 THEN
            EXECUTE IMMEDIATE 'DROP INDEX {from}';
          END IF;
        END;
        """;
}
