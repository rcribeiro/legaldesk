using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.TimeExpense.Infrastructure.Migrations.Oracle;

/// <summary>
/// Billable Time (ADR-0053 §1): the nullable column and its CHECK. Safe to run again after a partial apply (Oracle DDL commits
/// each statement): an existing column (ORA-01430) or constraint (ORA-02264) is left as it is. The constraint is added ENABLE
/// NOVALIDATE (new rows checked at once, no scan under lock) and then validated, which reads the table while saves go on
/// (docs/specs/time-review-by-matter.md §4). The unbilled-time index follows in <see cref="UnbilledTimeIndexWithBillableTime"/>.
/// </summary>
public partial class BillableMinutes : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(
            "BEGIN EXECUTE IMMEDIATE 'ALTER TABLE TIME_ENTRY ADD (BILLABLE_MINUTES NUMBER(10))'; EXCEPTION WHEN OTHERS THEN IF SQLCODE != -1430 THEN RAISE; END IF; END;");
        migrationBuilder.Sql(
            "BEGIN EXECUTE IMMEDIATE 'ALTER TABLE TIME_ENTRY ADD CONSTRAINT CK_TIME_ENTRY_BILLABLE_MINUTES CHECK (BILLABLE_MINUTES BETWEEN 0 AND 1440) ENABLE NOVALIDATE'; EXCEPTION WHEN OTHERS THEN IF SQLCODE != -2264 THEN RAISE; END IF; END;");
        migrationBuilder.Sql("ALTER TABLE TIME_ENTRY MODIFY CONSTRAINT CK_TIME_ENTRY_BILLABLE_MINUTES VALIDATE");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(
            "BEGIN EXECUTE IMMEDIATE 'ALTER TABLE TIME_ENTRY DROP CONSTRAINT CK_TIME_ENTRY_BILLABLE_MINUTES'; EXCEPTION WHEN OTHERS THEN IF SQLCODE != -2443 THEN RAISE; END IF; END;");
        migrationBuilder.Sql(
            "BEGIN EXECUTE IMMEDIATE 'ALTER TABLE TIME_ENTRY DROP COLUMN BILLABLE_MINUTES'; EXCEPTION WHEN OTHERS THEN IF SQLCODE != -904 THEN RAISE; END IF; END;");
    }
}
