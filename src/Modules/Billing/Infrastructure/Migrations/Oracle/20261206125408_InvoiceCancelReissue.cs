using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.Billing.Infrastructure.Migrations.Oracle;

/// <inheritdoc />
public partial class InvoiceCancelReissue : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropCheckConstraint(
            name: "CK_PREBILL_EVENT_KIND",
            table: "PREBILL_EVENT");

        migrationBuilder.DropCheckConstraint(
            name: "CK_INVOICE_EVENT_KIND",
            table: "INVOICE_EVENT");

        migrationBuilder.DropIndex(
            name: "IX_INVOICE_ISSUANCE_ID_PAYOR_POSITION",
            table: "INVOICE");

        migrationBuilder.DropCheckConstraint(
            name: "CK_CAP_LEDGER_KIND",
            table: "CAP_LEDGER");

        migrationBuilder.AddColumn<string>(
            name: "CANCEL_WAY",
            table: "INVOICE",
            type: "NVARCHAR2(20)",
            maxLength: 20,
            nullable: true);

        migrationBuilder.AddColumn<Guid>(
            name: "REPLACES_ID",
            table: "INVOICE",
            type: "RAW(16)",
            nullable: true);

        migrationBuilder.AddCheckConstraint(
            name: "CK_PREBILL_EVENT_KIND",
            table: "PREBILL_EVENT",
            sql: "KIND IN ('Generated', 'ValuesChanged', 'Canceled', 'Instruction', 'SectionConcluded', 'SectionReopened', 'SectionReturned', 'ReviewerChanged', 'RolledUp', 'Edited', 'Forwarded', 'Recalled', 'ReturnedToReview', 'Issuing', 'DraftsIssued', 'IssueFailed', 'DraftsCanceled', 'SecondReviewRequested', 'InvoicesIssued', 'ApprovalSkipped', 'InvoiceReissued', 'InvoicesCanceled')");

        migrationBuilder.AddCheckConstraint(
            name: "CK_INVOICE_EVENT_KIND",
            table: "INVOICE_EVENT",
            sql: "KIND IN ('Issued', 'Approved', 'ApprovalUndone', 'Canceled', 'Invoiced', 'ApprovalSkipped', 'Reissued')");

        migrationBuilder.CreateIndex(
            name: "IX_INVOICE_ISSUANCE_ID_PAYOR_POSITION",
            table: "INVOICE",
            columns: new[] { "ISSUANCE_ID", "PAYOR_POSITION" });

        migrationBuilder.CreateIndex(
            name: "IX_INVOICE_REPLACES_ID",
            table: "INVOICE",
            column: "REPLACES_ID",
            unique: true,
            filter: "\"REPLACES_ID\" IS NOT NULL");

        migrationBuilder.AddCheckConstraint(
            name: "CK_INVOICE_CANCEL_WAY",
            table: "INVOICE",
            sql: "CANCEL_WAY IN ('Reissued', 'Corrected', 'Released')");

        migrationBuilder.AddCheckConstraint(
            name: "CK_CAP_LEDGER_KIND",
            table: "CAP_LEDGER",
            sql: "KIND IN ('Reserve', 'Release', 'Carry', 'Draw', 'Consume', 'Unconsume')");

        migrationBuilder.AddForeignKey(
            name: "FK_INVOICE_INVOICE_REPLACES_ID",
            table: "INVOICE",
            column: "REPLACES_ID",
            principalTable: "INVOICE",
            principalColumn: "ID",
            onDelete: ReferentialAction.Restrict);

        // invoices.reissue and invoices.cancel for the built-in Faturista and Administrador de faturamento (invoices.md §3.7.5).
        InvoiceCancelPermissionsSql.Up(migrationBuilder, oracle: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        InvoiceCancelPermissionsSql.Down(migrationBuilder, oracle: true);

        migrationBuilder.DropForeignKey(
            name: "FK_INVOICE_INVOICE_REPLACES_ID",
            table: "INVOICE");

        migrationBuilder.DropCheckConstraint(
            name: "CK_PREBILL_EVENT_KIND",
            table: "PREBILL_EVENT");

        migrationBuilder.DropCheckConstraint(
            name: "CK_INVOICE_EVENT_KIND",
            table: "INVOICE_EVENT");

        migrationBuilder.DropIndex(
            name: "IX_INVOICE_ISSUANCE_ID_PAYOR_POSITION",
            table: "INVOICE");

        migrationBuilder.DropIndex(
            name: "IX_INVOICE_REPLACES_ID",
            table: "INVOICE");

        migrationBuilder.DropCheckConstraint(
            name: "CK_INVOICE_CANCEL_WAY",
            table: "INVOICE");

        migrationBuilder.DropCheckConstraint(
            name: "CK_CAP_LEDGER_KIND",
            table: "CAP_LEDGER");

        migrationBuilder.DropColumn(
            name: "CANCEL_WAY",
            table: "INVOICE");

        migrationBuilder.DropColumn(
            name: "REPLACES_ID",
            table: "INVOICE");

        migrationBuilder.AddCheckConstraint(
            name: "CK_PREBILL_EVENT_KIND",
            table: "PREBILL_EVENT",
            sql: "KIND IN ('Generated', 'ValuesChanged', 'Canceled', 'Instruction', 'SectionConcluded', 'SectionReopened', 'SectionReturned', 'ReviewerChanged', 'RolledUp', 'Edited', 'Forwarded', 'Recalled', 'ReturnedToReview', 'Issuing', 'DraftsIssued', 'IssueFailed', 'DraftsCanceled', 'SecondReviewRequested', 'InvoicesIssued', 'ApprovalSkipped')");

        migrationBuilder.AddCheckConstraint(
            name: "CK_INVOICE_EVENT_KIND",
            table: "INVOICE_EVENT",
            sql: "KIND IN ('Issued', 'Approved', 'ApprovalUndone', 'Canceled', 'Invoiced', 'ApprovalSkipped')");

        migrationBuilder.CreateIndex(
            name: "IX_INVOICE_ISSUANCE_ID_PAYOR_POSITION",
            table: "INVOICE",
            columns: new[] { "ISSUANCE_ID", "PAYOR_POSITION" },
            unique: true);

        migrationBuilder.AddCheckConstraint(
            name: "CK_CAP_LEDGER_KIND",
            table: "CAP_LEDGER",
            sql: "KIND IN ('Reserve', 'Release', 'Carry', 'Draw', 'Consume')");
    }
}
