using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.Billing.Infrastructure.Migrations.Oracle;

/// <inheritdoc />
public partial class IssueRunFence : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<int>(
            name: "ATTEMPTS",
            table: "ISSUE_REQUEST_UNIT",
            type: "NUMBER(10)",
            nullable: false,
            defaultValue: 0);

        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "REDATED_AT",
            table: "ISSUANCE",
            type: "TIMESTAMP(7) WITH TIME ZONE",
            nullable: true);

        migrationBuilder.AddColumn<int>(
            name: "RUN_ATTEMPT",
            table: "ISSUANCE",
            type: "NUMBER(10)",
            nullable: false,
            defaultValue: 0);

        migrationBuilder.AddColumn<string>(
            name: "LAST_ISSUE_DATE",
            table: "INVOICE_SERIES",
            type: "NVARCHAR2(10)",
            nullable: true);

        // The series' high-water date starts at the latest Draft numbered in it (invoices.md §3.4.3 item ii); ISO text on Oracle sorts as dates.
        migrationBuilder.Sql("UPDATE INVOICE_SERIES SET LAST_ISSUE_DATE = (SELECT MAX(D.ISSUE_DATE) FROM DRAFT_INVOICE D WHERE D.SERIES_ID = INVOICE_SERIES.ID)");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "ATTEMPTS",
            table: "ISSUE_REQUEST_UNIT");

        migrationBuilder.DropColumn(
            name: "REDATED_AT",
            table: "ISSUANCE");

        migrationBuilder.DropColumn(
            name: "RUN_ATTEMPT",
            table: "ISSUANCE");

        migrationBuilder.DropColumn(
            name: "LAST_ISSUE_DATE",
            table: "INVOICE_SERIES");
    }
}
