using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.Billing.Infrastructure.Migrations.Oracle;

/// <inheritdoc />
public partial class InvoicesIssueUnapproved : Migration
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

        migrationBuilder.AddColumn<Guid>(
            name: "ISSUER_PROFILE_ID",
            table: "ISSUE_REQUEST_UNIT",
            type: "RAW(16)",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "UNAPPROVED_CONFIRMED",
            table: "ISSUE_REQUEST_UNIT",
            type: "NCLOB",
            maxLength: 4000,
            nullable: true);

        migrationBuilder.AddCheckConstraint(
            name: "CK_PREBILL_EVENT_KIND",
            table: "PREBILL_EVENT",
            sql: "KIND IN ('Generated', 'ValuesChanged', 'Canceled', 'Instruction', 'SectionConcluded', 'SectionReopened', 'SectionReturned', 'ReviewerChanged', 'RolledUp', 'Edited', 'Forwarded', 'Recalled', 'ReturnedToReview', 'Issuing', 'DraftsIssued', 'IssueFailed', 'DraftsCanceled', 'SecondReviewRequested', 'InvoicesIssued', 'ApprovalSkipped')");

        migrationBuilder.AddCheckConstraint(
            name: "CK_INVOICE_EVENT_KIND",
            table: "INVOICE_EVENT",
            sql: "KIND IN ('Issued', 'Approved', 'ApprovalUndone', 'Canceled', 'Invoiced', 'ApprovalSkipped')");

        InvoicesIssueUnapprovedSql.Up(migrationBuilder, oracle: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        InvoicesIssueUnapprovedSql.Down(migrationBuilder, oracle: true);

        migrationBuilder.DropCheckConstraint(
            name: "CK_PREBILL_EVENT_KIND",
            table: "PREBILL_EVENT");

        migrationBuilder.DropCheckConstraint(
            name: "CK_INVOICE_EVENT_KIND",
            table: "INVOICE_EVENT");

        migrationBuilder.DropColumn(
            name: "ISSUER_PROFILE_ID",
            table: "ISSUE_REQUEST_UNIT");

        migrationBuilder.DropColumn(
            name: "UNAPPROVED_CONFIRMED",
            table: "ISSUE_REQUEST_UNIT");

        migrationBuilder.AddCheckConstraint(
            name: "CK_PREBILL_EVENT_KIND",
            table: "PREBILL_EVENT",
            sql: "KIND IN ('Generated', 'ValuesChanged', 'Canceled', 'Instruction', 'SectionConcluded', 'SectionReopened', 'SectionReturned', 'ReviewerChanged', 'RolledUp', 'Edited', 'Forwarded', 'Recalled', 'ReturnedToReview', 'Issuing', 'DraftsIssued', 'IssueFailed', 'DraftsCanceled', 'SecondReviewRequested', 'InvoicesIssued')");

        migrationBuilder.AddCheckConstraint(
            name: "CK_INVOICE_EVENT_KIND",
            table: "INVOICE_EVENT",
            sql: "KIND IN ('Issued', 'Approved', 'ApprovalUndone', 'Canceled', 'Invoiced')");
    }
}
