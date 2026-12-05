using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.Billing.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class InvoicesIssueUnapproved : Migration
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

            migrationBuilder.AddColumn<Guid>(
                name: "issuer_profile_id",
                table: "issue_request_unit",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "unapproved_confirmed",
                table: "issue_request_unit",
                type: "character varying(4000)",
                maxLength: 4000,
                nullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "CK_PREBILL_EVENT_KIND",
                table: "prebill_event",
                sql: "kind IN ('Generated', 'ValuesChanged', 'Canceled', 'Instruction', 'SectionConcluded', 'SectionReopened', 'SectionReturned', 'ReviewerChanged', 'RolledUp', 'Edited', 'Forwarded', 'Recalled', 'ReturnedToReview', 'Issuing', 'DraftsIssued', 'IssueFailed', 'DraftsCanceled', 'SecondReviewRequested', 'InvoicesIssued', 'ApprovalSkipped')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_INVOICE_EVENT_KIND",
                table: "invoice_event",
                sql: "kind IN ('Issued', 'Approved', 'ApprovalUndone', 'Canceled', 'Invoiced', 'ApprovalSkipped')");

            InvoicesIssueUnapprovedSql.Up(migrationBuilder, oracle: false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            InvoicesIssueUnapprovedSql.Down(migrationBuilder, oracle: false);

            migrationBuilder.DropCheckConstraint(
                name: "CK_PREBILL_EVENT_KIND",
                table: "prebill_event");

            migrationBuilder.DropCheckConstraint(
                name: "CK_INVOICE_EVENT_KIND",
                table: "invoice_event");

            migrationBuilder.DropColumn(
                name: "issuer_profile_id",
                table: "issue_request_unit");

            migrationBuilder.DropColumn(
                name: "unapproved_confirmed",
                table: "issue_request_unit");

            migrationBuilder.AddCheckConstraint(
                name: "CK_PREBILL_EVENT_KIND",
                table: "prebill_event",
                sql: "kind IN ('Generated', 'ValuesChanged', 'Canceled', 'Instruction', 'SectionConcluded', 'SectionReopened', 'SectionReturned', 'ReviewerChanged', 'RolledUp', 'Edited', 'Forwarded', 'Recalled', 'ReturnedToReview', 'Issuing', 'DraftsIssued', 'IssueFailed', 'DraftsCanceled', 'SecondReviewRequested', 'InvoicesIssued')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_INVOICE_EVENT_KIND",
                table: "invoice_event",
                sql: "kind IN ('Issued', 'Approved', 'ApprovalUndone', 'Canceled', 'Invoiced')");
        }
    }
}
