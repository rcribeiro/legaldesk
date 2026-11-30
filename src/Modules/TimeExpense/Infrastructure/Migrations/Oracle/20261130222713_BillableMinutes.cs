using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.TimeExpense.Infrastructure.Migrations.Oracle;

/// <summary>
/// Billable Time (ADR-0053 §1). The nullable column and its CHECK are metadata-only. The unbilled-time index is rebuilt ONLINE,
/// so saves go on while it builds (docs/specs/time-review-by-matter.md §4); an edition without online index builds (ORA-00439,
/// Standard Edition) builds it the plain way. The old index is dropped once the new one exists.
/// </summary>
public partial class BillableMinutes : Migration
{
    private const string OldIndex = "IX_TIME_ENTRY_BILLING_STATUS_BILLABLE_ON_PRE_BILL_MATTER_ID_MINUTES";
    private const string NewIndex = "IX_TIME_ENTRY_BILLING_STATUS_BILLABLE_ON_PRE_BILL_MATTER_ID_WORKED_MINUTES_BILLABLE_MINUTES_SET";

    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<int>(
            name: "BILLABLE_MINUTES",
            table: "TIME_ENTRY",
            type: "NUMBER(10)",
            nullable: true);

        migrationBuilder.AddCheckConstraint(
            name: "CK_TIME_ENTRY_BILLABLE_MINUTES",
            table: "TIME_ENTRY",
            sql: "BILLABLE_MINUTES BETWEEN 0 AND 1440");

        migrationBuilder.Sql(OnlineOrPlain(
            $"CREATE INDEX {NewIndex} ON TIME_ENTRY (BILLING_STATUS, BILLABLE, ON_PRE_BILL, MATTER_ID, DURATION_MINUTES, BILLABLE_MINUTES)"));
        migrationBuilder.DropIndex(name: OldIndex, table: "TIME_ENTRY");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(OnlineOrPlain($"CREATE INDEX {OldIndex} ON TIME_ENTRY (BILLING_STATUS, BILLABLE, ON_PRE_BILL, MATTER_ID, DURATION_MINUTES)"));
        migrationBuilder.DropIndex(name: NewIndex, table: "TIME_ENTRY");

        migrationBuilder.DropCheckConstraint(
            name: "CK_TIME_ENTRY_BILLABLE_MINUTES",
            table: "TIME_ENTRY");

        migrationBuilder.DropColumn(
            name: "BILLABLE_MINUTES",
            table: "TIME_ENTRY");
    }

    /// <summary>The statement with ONLINE; where the edition lacks online index builds (ORA-00439), without it.</summary>
    private static string OnlineOrPlain(string createIndex) =>
        $"BEGIN EXECUTE IMMEDIATE '{createIndex} ONLINE'; EXCEPTION WHEN OTHERS THEN IF SQLCODE = -439 THEN EXECUTE IMMEDIATE '{createIndex}'; ELSE RAISE; END IF; END;";
}
