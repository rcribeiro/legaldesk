using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.Billing.Infrastructure.Migrations.Oracle;

/// <inheritdoc />
public partial class BillingIssuesList : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<Guid>(
            name: "ARRANGEMENT_ID",
            table: "BILLING_ISSUE",
            type: "RAW(16)",
            nullable: true);

        migrationBuilder.AddColumn<Guid>(
            name: "BATCH_ID",
            table: "BILLING_ISSUE",
            type: "RAW(16)",
            nullable: true);

        migrationBuilder.AddColumn<Guid>(
            name: "CLIENT_ID",
            table: "BILLING_ISSUE",
            type: "RAW(16)",
            nullable: true);

        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "DISMISSED_THROUGH",
            table: "BILLING_ISSUE",
            type: "TIMESTAMP(7) WITH TIME ZONE",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "DISMISS_REASON",
            table: "BILLING_ISSUE",
            type: "NVARCHAR2(500)",
            maxLength: 500,
            nullable: true);

        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "ITEMS_CHANGED_AT",
            table: "BILLING_ISSUE",
            type: "TIMESTAMP(7) WITH TIME ZONE",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "OPENED_ON",
            table: "BILLING_ISSUE",
            type: "NVARCHAR2(10)",
            nullable: false,
            defaultValue: "0001-01-01"); // '' is NULL on Oracle

        migrationBuilder.CreateTable(
            name: "BILLING_ISSUE_EVENT",
            columns: table => new
            {
                ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                ISSUE_ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                KIND = table.Column<string>(type: "NVARCHAR2(20)", maxLength: 20, nullable: false),
                OCCURRED_AT = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: false),
                CHANGED_BY = table.Column<string>(type: "NVARCHAR2(200)", maxLength: 200, nullable: false),
                REASON = table.Column<string>(type: "NVARCHAR2(500)", maxLength: 500, nullable: true),
                ITEMS = table.Column<int>(type: "NUMBER(10)", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_BILLING_ISSUE_EVENT", x => x.ID);
                table.CheckConstraint("CK_BILLING_ISSUE_EVENT_KIND", "KIND IN ('Raised', 'Resolved', 'Dismissed', 'Reopened', 'Recurred')");
                table.ForeignKey(
                    name: "FK_BILLING_ISSUE_EVENT_BILLING_ISSUE_ISSUE_ID",
                    column: x => x.ISSUE_ID,
                    principalTable: "BILLING_ISSUE",
                    principalColumn: "ID",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_BILLING_ISSUE_ARRANGEMENT_ID_STATE",
            table: "BILLING_ISSUE",
            columns: new[] { "ARRANGEMENT_ID", "STATE" });

        migrationBuilder.CreateIndex(
            name: "IX_BILLING_ISSUE_BATCH_ID",
            table: "BILLING_ISSUE",
            column: "BATCH_ID");

        migrationBuilder.CreateIndex(
            name: "IX_BILLING_ISSUE_CLIENT_ID_STATE",
            table: "BILLING_ISSUE",
            columns: new[] { "CLIENT_ID", "STATE" });

        migrationBuilder.CreateIndex(
            name: "IX_BILLING_ISSUE_MATTER_ID_OPENED_AT_ID",
            table: "BILLING_ISSUE",
            columns: new[] { "MATTER_ID", "OPENED_AT", "ID" });

        migrationBuilder.CreateIndex(
            name: "IX_BILLING_ISSUE_OPENED_AT_ID",
            table: "BILLING_ISSUE",
            columns: new[] { "OPENED_AT", "ID" });

        migrationBuilder.CreateIndex(
            name: "IX_BILLING_ISSUE_OPENED_ON",
            table: "BILLING_ISSUE",
            column: "OPENED_ON");

        migrationBuilder.CreateIndex(
            name: "IX_BILLING_ISSUE_STATE_CODE",
            table: "BILLING_ISSUE",
            columns: new[] { "STATE", "CODE" });

        migrationBuilder.CreateIndex(
            name: "IX_BILLING_ISSUE_STATE_OPENED_AT_ID",
            table: "BILLING_ISSUE",
            columns: new[] { "STATE", "OPENED_AT", "ID" });

        migrationBuilder.CreateIndex(
            name: "IX_BILLING_ISSUE_EVENT_ISSUE_ID_AT",
            table: "BILLING_ISSUE_EVENT",
            columns: new[] { "ISSUE_ID", "OCCURRED_AT" });

        // Existing issues' new columns and the billing-issues.* Permissions (spec §13a); see BillingIssuesListSql.
        BillingIssuesListSql.Up(migrationBuilder, oracle: true);

        migrationBuilder.AddForeignKey(
            name: "FK_BILLING_ISSUE_BILLING_ARRANGEMENT_ARRANGEMENT_ID",
            table: "BILLING_ISSUE",
            column: "ARRANGEMENT_ID",
            principalTable: "BILLING_ARRANGEMENT",
            principalColumn: "ID",
            onDelete: ReferentialAction.Restrict);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        BillingIssuesListSql.Down(migrationBuilder);

        migrationBuilder.DropForeignKey(
            name: "FK_BILLING_ISSUE_BILLING_ARRANGEMENT_ARRANGEMENT_ID",
            table: "BILLING_ISSUE");

        migrationBuilder.DropTable(
            name: "BILLING_ISSUE_EVENT");

        migrationBuilder.DropIndex(
            name: "IX_BILLING_ISSUE_ARRANGEMENT_ID_STATE",
            table: "BILLING_ISSUE");

        migrationBuilder.DropIndex(
            name: "IX_BILLING_ISSUE_BATCH_ID",
            table: "BILLING_ISSUE");

        migrationBuilder.DropIndex(
            name: "IX_BILLING_ISSUE_CLIENT_ID_STATE",
            table: "BILLING_ISSUE");

        migrationBuilder.DropIndex(
            name: "IX_BILLING_ISSUE_MATTER_ID_OPENED_AT_ID",
            table: "BILLING_ISSUE");

        migrationBuilder.DropIndex(
            name: "IX_BILLING_ISSUE_OPENED_AT_ID",
            table: "BILLING_ISSUE");

        migrationBuilder.DropIndex(
            name: "IX_BILLING_ISSUE_OPENED_ON",
            table: "BILLING_ISSUE");

        migrationBuilder.DropIndex(
            name: "IX_BILLING_ISSUE_STATE_CODE",
            table: "BILLING_ISSUE");

        migrationBuilder.DropIndex(
            name: "IX_BILLING_ISSUE_STATE_OPENED_AT_ID",
            table: "BILLING_ISSUE");

        migrationBuilder.DropColumn(
            name: "ARRANGEMENT_ID",
            table: "BILLING_ISSUE");

        migrationBuilder.DropColumn(
            name: "BATCH_ID",
            table: "BILLING_ISSUE");

        migrationBuilder.DropColumn(
            name: "CLIENT_ID",
            table: "BILLING_ISSUE");

        migrationBuilder.DropColumn(
            name: "DISMISSED_THROUGH",
            table: "BILLING_ISSUE");

        migrationBuilder.DropColumn(
            name: "DISMISS_REASON",
            table: "BILLING_ISSUE");

        migrationBuilder.DropColumn(
            name: "ITEMS_CHANGED_AT",
            table: "BILLING_ISSUE");

        migrationBuilder.DropColumn(
            name: "OPENED_ON",
            table: "BILLING_ISSUE");
    }
}
