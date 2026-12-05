using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.Billing.Infrastructure.Migrations.Oracle;

/// <inheritdoc />
public partial class InvoicesFromDrafts : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropCheckConstraint(
            name: "CK_INVOICE_EVENT_KIND",
            table: "INVOICE_EVENT");

        migrationBuilder.AddColumn<bool>(
            name: "FROM_DRAFTS",
            table: "ISSUE_REQUEST",
            type: "NUMBER(1)",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AddColumn<Guid>(
            name: "AMOUNTS_ISSUANCE_ID",
            table: "ISSUANCE",
            type: "RAW(16)",
            nullable: true);

        migrationBuilder.AddColumn<Guid>(
            name: "INVOICE_ID",
            table: "DRAFT_INVOICE",
            type: "RAW(16)",
            nullable: true);

        migrationBuilder.CreateIndex(
            name: "IX_ISSUANCE_AMOUNTS_ISSUANCE_ID",
            table: "ISSUANCE",
            column: "AMOUNTS_ISSUANCE_ID");

        migrationBuilder.AddCheckConstraint(
            name: "CK_INVOICE_EVENT_KIND",
            table: "INVOICE_EVENT",
            sql: "KIND IN ('Issued', 'Approved', 'ApprovalUndone', 'Canceled', 'Invoiced')");

        migrationBuilder.CreateIndex(
            name: "IX_DRAFT_INVOICE_INVOICE_ID",
            table: "DRAFT_INVOICE",
            column: "INVOICE_ID");

        migrationBuilder.AddForeignKey(
            name: "FK_DRAFT_INVOICE_INVOICES_INVOICE_ID",
            table: "DRAFT_INVOICE",
            column: "INVOICE_ID",
            principalTable: "INVOICE",
            principalColumn: "ID",
            onDelete: ReferentialAction.Restrict);

        migrationBuilder.AddForeignKey(
            name: "FK_ISSUANCE_ISSUANCE_AMOUNTS_ISSUANCE_ID",
            table: "ISSUANCE",
            column: "AMOUNTS_ISSUANCE_ID",
            principalTable: "ISSUANCE",
            principalColumn: "ID",
            onDelete: ReferentialAction.Restrict);

        // One live Invoice per Pre-bill and Payor (invoices.md §8, plan step 4d): Oracle has no partial index, so a function-based
        // unique index whose keys are both null on every row that is not a platform Emitida Invoice (Oracle leaves those out).
        migrationBuilder.Sql("""
            CREATE UNIQUE INDEX UX_INVOICE_LIVE_PAYOR ON INVOICE (
                CASE WHEN STATE = 'Issued' AND LEGACY_KEY IS NULL THEN PREBILL_ID END,
                CASE WHEN STATE = 'Issued' AND LEGACY_KEY IS NULL THEN PAYOR_POSITION END)
            """);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("DROP INDEX UX_INVOICE_LIVE_PAYOR");

        migrationBuilder.DropForeignKey(
            name: "FK_DRAFT_INVOICE_INVOICES_INVOICE_ID",
            table: "DRAFT_INVOICE");

        migrationBuilder.DropForeignKey(
            name: "FK_ISSUANCE_ISSUANCE_AMOUNTS_ISSUANCE_ID",
            table: "ISSUANCE");

        migrationBuilder.DropIndex(
            name: "IX_ISSUANCE_AMOUNTS_ISSUANCE_ID",
            table: "ISSUANCE");

        migrationBuilder.DropCheckConstraint(
            name: "CK_INVOICE_EVENT_KIND",
            table: "INVOICE_EVENT");

        migrationBuilder.DropIndex(
            name: "IX_DRAFT_INVOICE_INVOICE_ID",
            table: "DRAFT_INVOICE");

        migrationBuilder.DropColumn(
            name: "FROM_DRAFTS",
            table: "ISSUE_REQUEST");

        migrationBuilder.DropColumn(
            name: "AMOUNTS_ISSUANCE_ID",
            table: "ISSUANCE");

        migrationBuilder.DropColumn(
            name: "INVOICE_ID",
            table: "DRAFT_INVOICE");

        migrationBuilder.AddCheckConstraint(
            name: "CK_INVOICE_EVENT_KIND",
            table: "INVOICE_EVENT",
            sql: "KIND IN ('Issued', 'Approved', 'ApprovalUndone', 'Canceled')");
    }
}
