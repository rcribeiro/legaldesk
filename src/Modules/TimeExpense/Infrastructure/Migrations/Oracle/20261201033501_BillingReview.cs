using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.TimeExpense.Infrastructure.Migrations.Oracle;

/// <inheritdoc />
public partial class BillingReview : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "CHANGES",
            table: "TIME_ENTRY_APPROVAL_HISTORY",
            type: "CLOB",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "KIND",
            table: "TIME_ENTRY_APPROVAL_HISTORY",
            type: "NVARCHAR2(10)",
            maxLength: 10,
            nullable: false,
            defaultValue: "Quality");

        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "BILLING_REVIEWED_AT",
            table: "TIME_ENTRY",
            type: "TIMESTAMP(7) WITH TIME ZONE",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "BILLING_REVIEWED_BY",
            table: "TIME_ENTRY",
            type: "NVARCHAR2(200)",
            maxLength: 200,
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "BILLING_REVIEW_STATUS",
            table: "TIME_ENTRY",
            type: "NVARCHAR2(10)",
            maxLength: 10,
            nullable: false,
            defaultValue: "Pending");

        migrationBuilder.AddCheckConstraint(
            name: "CK_TIME_ENTRY_APPROVAL_HISTORY_CHANGES",
            table: "TIME_ENTRY_APPROVAL_HISTORY",
            sql: "CHANGES IS JSON");

        migrationBuilder.AddCheckConstraint(
            name: "CK_TIME_ENTRY_APPROVAL_HISTORY_KIND",
            table: "TIME_ENTRY_APPROVAL_HISTORY",
            sql: "KIND IN ('Quality', 'Billing')");

        // Revisão por caso's level 2 (docs/specs/time-review-by-matter.md §4): ONLINE, or plain where the edition lacks online
        // builds (ORA-00439); an existing one (a rerun) is kept.
        migrationBuilder.Sql("""
            DECLARE
              n NUMBER;
            BEGIN
              SELECT COUNT(*) INTO n FROM user_indexes WHERE index_name = 'IX_TIME_ENTRY_MATTER_ID_BILLING_REVIEW_STATUS_WORKED_ON_CREATED_AT_ID';
              IF n = 0 THEN
                BEGIN
                  EXECUTE IMMEDIATE 'CREATE INDEX IX_TIME_ENTRY_MATTER_ID_BILLING_REVIEW_STATUS_WORKED_ON_CREATED_AT_ID ON TIME_ENTRY (MATTER_ID, BILLING_REVIEW_STATUS, WORKED_ON, CREATED_AT, ID) ONLINE';
                EXCEPTION WHEN OTHERS THEN
                  IF SQLCODE != -439 THEN RAISE; END IF;
                  EXECUTE IMMEDIATE 'CREATE INDEX IX_TIME_ENTRY_MATTER_ID_BILLING_REVIEW_STATUS_WORKED_ON_CREATED_AT_ID ON TIME_ENTRY (MATTER_ID, BILLING_REVIEW_STATUS, WORKED_ON, CREATED_AT, ID)';
                END;
              END IF;
            END;
            """);

        migrationBuilder.AddCheckConstraint(
            name: "CK_TIME_ENTRY_BILLING_REVIEW_STATUS",
            table: "TIME_ENTRY",
            sql: "BILLING_REVIEW_STATUS IN ('Pending', 'Reviewed')");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropCheckConstraint(
            name: "CK_TIME_ENTRY_APPROVAL_HISTORY_CHANGES",
            table: "TIME_ENTRY_APPROVAL_HISTORY");

        migrationBuilder.DropCheckConstraint(
            name: "CK_TIME_ENTRY_APPROVAL_HISTORY_KIND",
            table: "TIME_ENTRY_APPROVAL_HISTORY");

        migrationBuilder.DropIndex(
            name: "IX_TIME_ENTRY_MATTER_ID_BILLING_REVIEW_STATUS_WORKED_ON_CREATED_AT_ID",
            table: "TIME_ENTRY");

        migrationBuilder.DropCheckConstraint(
            name: "CK_TIME_ENTRY_BILLING_REVIEW_STATUS",
            table: "TIME_ENTRY");

        migrationBuilder.DropColumn(
            name: "CHANGES",
            table: "TIME_ENTRY_APPROVAL_HISTORY");

        migrationBuilder.DropColumn(
            name: "KIND",
            table: "TIME_ENTRY_APPROVAL_HISTORY");

        migrationBuilder.DropColumn(
            name: "BILLING_REVIEWED_AT",
            table: "TIME_ENTRY");

        migrationBuilder.DropColumn(
            name: "BILLING_REVIEWED_BY",
            table: "TIME_ENTRY");

        migrationBuilder.DropColumn(
            name: "BILLING_REVIEW_STATUS",
            table: "TIME_ENTRY");
    }
}
