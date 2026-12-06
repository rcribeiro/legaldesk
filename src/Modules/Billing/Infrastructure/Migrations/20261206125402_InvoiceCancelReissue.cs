using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.Billing.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class InvoiceCancelReissue : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_PREBILL_EVENT_KIND",
                table: "prebill_event");

            migrationBuilder.DropCheckConstraint(
                name: "CK_INVOICE_EVENT_KIND",
                table: "invoice_event");

            migrationBuilder.DropIndex(
                name: "ix_invoice_issuance_id_payor_position",
                table: "invoice");

            migrationBuilder.DropCheckConstraint(
                name: "CK_CAP_LEDGER_KIND",
                table: "cap_ledger");

            migrationBuilder.AddColumn<string>(
                name: "cancel_way",
                table: "invoice",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "replaces_id",
                table: "invoice",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "CK_PREBILL_EVENT_KIND",
                table: "prebill_event",
                sql: "kind IN ('Generated', 'ValuesChanged', 'Canceled', 'Instruction', 'SectionConcluded', 'SectionReopened', 'SectionReturned', 'ReviewerChanged', 'RolledUp', 'Edited', 'Forwarded', 'Recalled', 'ReturnedToReview', 'Issuing', 'DraftsIssued', 'IssueFailed', 'DraftsCanceled', 'SecondReviewRequested', 'InvoicesIssued', 'ApprovalSkipped', 'InvoiceReissued', 'InvoicesCanceled')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_INVOICE_EVENT_KIND",
                table: "invoice_event",
                sql: "kind IN ('Issued', 'Approved', 'ApprovalUndone', 'Canceled', 'Invoiced', 'ApprovalSkipped', 'Reissued')");

            migrationBuilder.CreateIndex(
                name: "ix_invoice_issuance_id_payor_position",
                table: "invoice",
                columns: new[] { "issuance_id", "payor_position" });

            migrationBuilder.CreateIndex(
                name: "ix_invoice_replaces_id",
                table: "invoice",
                column: "replaces_id",
                unique: true);

            migrationBuilder.AddCheckConstraint(
                name: "CK_INVOICE_CANCEL_WAY",
                table: "invoice",
                sql: "cancel_way IN ('Reissued', 'Corrected', 'Released')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_CAP_LEDGER_KIND",
                table: "cap_ledger",
                sql: "kind IN ('Reserve', 'Release', 'Carry', 'Draw', 'Consume', 'Unconsume')");

            migrationBuilder.AddForeignKey(
                name: "fk_invoice_invoice_replaces_id",
                table: "invoice",
                column: "replaces_id",
                principalTable: "invoice",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            // invoices.reissue and invoices.cancel for the built-in Faturista and Administrador de faturamento (invoices.md §3.7.5).
            InvoiceCancelPermissionsSql.Up(migrationBuilder, oracle: false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            InvoiceCancelPermissionsSql.Down(migrationBuilder, oracle: false);

            migrationBuilder.DropForeignKey(
                name: "fk_invoice_invoice_replaces_id",
                table: "invoice");

            migrationBuilder.DropCheckConstraint(
                name: "CK_PREBILL_EVENT_KIND",
                table: "prebill_event");

            migrationBuilder.DropCheckConstraint(
                name: "CK_INVOICE_EVENT_KIND",
                table: "invoice_event");

            migrationBuilder.DropIndex(
                name: "ix_invoice_issuance_id_payor_position",
                table: "invoice");

            migrationBuilder.DropIndex(
                name: "ix_invoice_replaces_id",
                table: "invoice");

            migrationBuilder.DropCheckConstraint(
                name: "CK_INVOICE_CANCEL_WAY",
                table: "invoice");

            migrationBuilder.DropCheckConstraint(
                name: "CK_CAP_LEDGER_KIND",
                table: "cap_ledger");

            migrationBuilder.DropColumn(
                name: "cancel_way",
                table: "invoice");

            migrationBuilder.DropColumn(
                name: "replaces_id",
                table: "invoice");

            migrationBuilder.AddCheckConstraint(
                name: "CK_PREBILL_EVENT_KIND",
                table: "prebill_event",
                sql: "kind IN ('Generated', 'ValuesChanged', 'Canceled', 'Instruction', 'SectionConcluded', 'SectionReopened', 'SectionReturned', 'ReviewerChanged', 'RolledUp', 'Edited', 'Forwarded', 'Recalled', 'ReturnedToReview', 'Issuing', 'DraftsIssued', 'IssueFailed', 'DraftsCanceled', 'SecondReviewRequested', 'InvoicesIssued', 'ApprovalSkipped')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_INVOICE_EVENT_KIND",
                table: "invoice_event",
                sql: "kind IN ('Issued', 'Approved', 'ApprovalUndone', 'Canceled', 'Invoiced', 'ApprovalSkipped')");

            migrationBuilder.CreateIndex(
                name: "ix_invoice_issuance_id_payor_position",
                table: "invoice",
                columns: new[] { "issuance_id", "payor_position" },
                unique: true);

            migrationBuilder.AddCheckConstraint(
                name: "CK_CAP_LEDGER_KIND",
                table: "cap_ledger",
                sql: "kind IN ('Reserve', 'Release', 'Carry', 'Draw', 'Consume')");
        }
    }
}
