using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.Billing.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class InvoicesFromDrafts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_INVOICE_EVENT_KIND",
                table: "invoice_event");

            migrationBuilder.AddColumn<bool>(
                name: "from_drafts",
                table: "issue_request",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<Guid>(
                name: "amounts_issuance_id",
                table: "issuance",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "invoice_id",
                table: "draft_invoice",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ix_issuance_amounts_issuance_id",
                table: "issuance",
                column: "amounts_issuance_id");

            migrationBuilder.AddCheckConstraint(
                name: "CK_INVOICE_EVENT_KIND",
                table: "invoice_event",
                sql: "kind IN ('Issued', 'Approved', 'ApprovalUndone', 'Canceled', 'Invoiced')");

            migrationBuilder.CreateIndex(
                name: "UX_INVOICE_LIVE_PAYOR",
                table: "invoice",
                columns: new[] { "prebill_id", "payor_position" },
                unique: true,
                filter: "state = 'Issued' AND legacy_key IS NULL");

            migrationBuilder.CreateIndex(
                name: "ix_draft_invoice_invoice_id",
                table: "draft_invoice",
                column: "invoice_id");

            migrationBuilder.AddForeignKey(
                name: "fk_draft_invoice_invoices_invoice_id",
                table: "draft_invoice",
                column: "invoice_id",
                principalTable: "invoice",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_issuance_issuance_amounts_issuance_id",
                table: "issuance",
                column: "amounts_issuance_id",
                principalTable: "issuance",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_draft_invoice_invoices_invoice_id",
                table: "draft_invoice");

            migrationBuilder.DropForeignKey(
                name: "fk_issuance_issuance_amounts_issuance_id",
                table: "issuance");

            migrationBuilder.DropIndex(
                name: "ix_issuance_amounts_issuance_id",
                table: "issuance");

            migrationBuilder.DropCheckConstraint(
                name: "CK_INVOICE_EVENT_KIND",
                table: "invoice_event");

            migrationBuilder.DropIndex(
                name: "UX_INVOICE_LIVE_PAYOR",
                table: "invoice");

            migrationBuilder.DropIndex(
                name: "ix_draft_invoice_invoice_id",
                table: "draft_invoice");

            migrationBuilder.DropColumn(
                name: "from_drafts",
                table: "issue_request");

            migrationBuilder.DropColumn(
                name: "amounts_issuance_id",
                table: "issuance");

            migrationBuilder.DropColumn(
                name: "invoice_id",
                table: "draft_invoice");

            migrationBuilder.AddCheckConstraint(
                name: "CK_INVOICE_EVENT_KIND",
                table: "invoice_event",
                sql: "kind IN ('Issued', 'Approved', 'ApprovalUndone', 'Canceled')");
        }
    }
}
