using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.TimeExpense.Infrastructure.Migrations.Oracle;

/// <inheritdoc />
public partial class ProductiveTimeAndDeferral : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "DEFERRED_UNTIL",
            table: "TIME_ENTRY",
            type: "NVARCHAR2(10)",
            nullable: true);

        migrationBuilder.AddColumn<int>(
            name: "PRODUCTIVE_MINUTES",
            table: "TIME_ENTRY",
            type: "NUMBER(10)",
            nullable: true);

        // Function-based: only deferred entries have keys, so the index is as small as they are (TimeExpenseDbContext).
        migrationBuilder.Sql(
            "CREATE INDEX IX_TIME_ENTRY_DEFERRED ON TIME_ENTRY (CASE WHEN DEFERRED_UNTIL IS NOT NULL THEN MATTER_ID END, DEFERRED_UNTIL)");

        migrationBuilder.AddCheckConstraint(
            name: "CK_TIME_ENTRY_PRODUCTIVE_MINUTES",
            table: "TIME_ENTRY",
            sql: "PRODUCTIVE_MINUTES BETWEEN 0 AND 1440");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("DROP INDEX IX_TIME_ENTRY_DEFERRED");

        migrationBuilder.DropCheckConstraint(
            name: "CK_TIME_ENTRY_PRODUCTIVE_MINUTES",
            table: "TIME_ENTRY");

        migrationBuilder.DropColumn(
            name: "DEFERRED_UNTIL",
            table: "TIME_ENTRY");

        migrationBuilder.DropColumn(
            name: "PRODUCTIVE_MINUTES",
            table: "TIME_ENTRY");
    }
}
