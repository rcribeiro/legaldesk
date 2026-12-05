using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.Billing.Infrastructure.Migrations.Oracle;

/// <inheritdoc />
public partial class InvoicesFromPrebill : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropCheckConstraint(
            name: "CK_PREBILL_EVENT_KIND",
            table: "PREBILL_EVENT");

        migrationBuilder.DropCheckConstraint(
            name: "CK_PREBILL_STATE",
            table: "PREBILL");

        migrationBuilder.DropCheckConstraint(
            name: "CK_INVOICE_SERIES_KIND",
            table: "INVOICE_SERIES");

        migrationBuilder.DropCheckConstraint(
            name: "CK_CAP_LEDGER_KIND",
            table: "CAP_LEDGER");

        migrationBuilder.CreateTable(
            name: "INVOICE",
            columns: table => new
            {
                ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                ISSUANCE_ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                PREBILL_ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                PREBILL_NUMBER = table.Column<long>(type: "NUMBER(19)", nullable: false),
                ARRANGEMENT_ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                CLIENT_ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                OFFICE_ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                SERIES_ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                SERIES_KIND = table.Column<string>(type: "NVARCHAR2(20)", maxLength: 20, nullable: false),
                INVOICE_NUMBER = table.Column<long>(type: "NUMBER(19)", nullable: false),
                PREFIX = table.Column<string>(type: "NVARCHAR2(10)", maxLength: 10, nullable: true),
                PAYOR_ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                PAYOR_POSITION = table.Column<int>(type: "NUMBER(10)", nullable: false),
                PERSON_ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                PAYOR_NAME = table.Column<string>(type: "NVARCHAR2(300)", maxLength: 300, nullable: true),
                BILLING_ATTORNEY_ID = table.Column<Guid>(type: "RAW(16)", nullable: true),
                STATE = table.Column<string>(type: "NVARCHAR2(20)", maxLength: 20, nullable: false),
                ISSUE_DATE = table.Column<string>(type: "NVARCHAR2(10)", nullable: false),
                DUE_DATE = table.Column<string>(type: "NVARCHAR2(10)", nullable: false),
                CURRENCY = table.Column<string>(type: "NVARCHAR2(3)", maxLength: 3, nullable: false),
                GROSS = table.Column<decimal>(type: "DECIMAL(18,2)", precision: 18, scale: 2, nullable: false),
                DISCOUNTS = table.Column<decimal>(type: "DECIMAL(18,2)", precision: 18, scale: 2, nullable: false),
                NET = table.Column<decimal>(type: "DECIMAL(18,2)", precision: 18, scale: 2, nullable: false),
                PAYOR_CURRENCY = table.Column<string>(type: "NVARCHAR2(3)", maxLength: 3, nullable: true),
                PAYOR_RATE = table.Column<decimal>(type: "DECIMAL(18,10)", precision: 18, scale: 10, nullable: true),
                NET_PAYOR_CURRENCY = table.Column<decimal>(type: "DECIMAL(18,2)", precision: 18, scale: 2, nullable: true),
                ADDRESSEE = table.Column<string>(type: "CLOB", nullable: false),
                LEGACY_KEY = table.Column<string>(type: "NVARCHAR2(100)", maxLength: 100, nullable: true),
                CANCELED_BY = table.Column<string>(type: "NVARCHAR2(200)", maxLength: 200, nullable: true),
                CANCELED_AT = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: true),
                CANCEL_REASON = table.Column<string>(type: "NVARCHAR2(2000)", maxLength: 2000, nullable: true),
                CREATED_BY = table.Column<string>(type: "NVARCHAR2(200)", maxLength: 200, nullable: false),
                CREATED_AT = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: false),
                VERSION = table.Column<int>(type: "NUMBER(10)", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_INVOICE", x => x.ID);
                table.CheckConstraint("CK_INVOICE_ADDRESSEE", "ADDRESSEE IS JSON");
                table.CheckConstraint("CK_INVOICE_SERIES_KIND", "SERIES_KIND IN ('Standard', 'ForeignCurrency', 'ExpensesOnly', 'FeesOnly')");
                table.CheckConstraint("CK_INVOICE_STATE", "STATE IN ('Issued', 'Canceled')");
                table.ForeignKey(
                    name: "FK_INVOICE_BILLING_ARRANGEMENT_ARRANGEMENT_ID",
                    column: x => x.ARRANGEMENT_ID,
                    principalTable: "BILLING_ARRANGEMENT",
                    principalColumn: "ID",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_INVOICE_INVOICE_SERIES_SERIES_ID",
                    column: x => x.SERIES_ID,
                    principalTable: "INVOICE_SERIES",
                    principalColumn: "ID",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_INVOICE_ISSUANCE_ISSUANCE_ID",
                    column: x => x.ISSUANCE_ID,
                    principalTable: "ISSUANCE",
                    principalColumn: "ID",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_INVOICE_PREBILL_PREBILL_ID",
                    column: x => x.PREBILL_ID,
                    principalTable: "PREBILL",
                    principalColumn: "ID",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.AddCheckConstraint(
            name: "CK_PREBILL_EVENT_KIND",
            table: "PREBILL_EVENT",
            sql: "KIND IN ('Generated', 'ValuesChanged', 'Canceled', 'Instruction', 'SectionConcluded', 'SectionReopened', 'SectionReturned', 'ReviewerChanged', 'RolledUp', 'Edited', 'Forwarded', 'Recalled', 'ReturnedToReview', 'Issuing', 'DraftsIssued', 'IssueFailed', 'DraftsCanceled', 'SecondReviewRequested', 'InvoicesIssued')");

        migrationBuilder.AddCheckConstraint(
            name: "CK_PREBILL_STATE",
            table: "PREBILL",
            sql: "STATE IN ('InReview', 'Canceled', 'Reviewed', 'ReviewedWithRestrictions', 'ForwardedDraft', 'Issuing', 'DraftIssued', 'Adjusting', 'ForwardedInvoice', 'Invoiced')");

        migrationBuilder.AddCheckConstraint(
            name: "CK_INVOICE_SERIES_KIND1",
            table: "INVOICE_SERIES",
            sql: "KIND IN ('Standard', 'ForeignCurrency', 'ExpensesOnly', 'FeesOnly')");

        migrationBuilder.AddCheckConstraint(
            name: "CK_CAP_LEDGER_KIND",
            table: "CAP_LEDGER",
            sql: "KIND IN ('Reserve', 'Release', 'Carry', 'Draw', 'Consume')");

        migrationBuilder.CreateIndex(
            name: "IX_INVOICE_ARRANGEMENT_ID_ISSUE_DATE_ID",
            table: "INVOICE",
            columns: new[] { "ARRANGEMENT_ID", "ISSUE_DATE", "ID" });

        migrationBuilder.CreateIndex(
            name: "IX_INVOICE_BILLING_ATTORNEY_ID_ISSUE_DATE_ID",
            table: "INVOICE",
            columns: new[] { "BILLING_ATTORNEY_ID", "ISSUE_DATE", "ID" });

        migrationBuilder.CreateIndex(
            name: "IX_INVOICE_CLIENT_ID_ISSUE_DATE_ID",
            table: "INVOICE",
            columns: new[] { "CLIENT_ID", "ISSUE_DATE", "ID" });

        migrationBuilder.CreateIndex(
            name: "IX_INVOICE_DUE_DATE_ID",
            table: "INVOICE",
            columns: new[] { "DUE_DATE", "ID" });

        migrationBuilder.CreateIndex(
            name: "IX_INVOICE_ISSUANCE_ID",
            table: "INVOICE",
            column: "ISSUANCE_ID");

        migrationBuilder.CreateIndex(
            name: "IX_INVOICE_ISSUE_DATE_ID",
            table: "INVOICE",
            columns: new[] { "ISSUE_DATE", "ID" });

        migrationBuilder.CreateIndex(
            name: "IX_INVOICE_LEGACY_KEY",
            table: "INVOICE",
            column: "LEGACY_KEY",
            unique: true,
            filter: "\"LEGACY_KEY\" IS NOT NULL");

        migrationBuilder.CreateIndex(
            name: "IX_INVOICE_OFFICE_ID_ISSUE_DATE_ID",
            table: "INVOICE",
            columns: new[] { "OFFICE_ID", "ISSUE_DATE", "ID" });

        migrationBuilder.CreateIndex(
            name: "IX_INVOICE_PREBILL_ID_INVOICE_NUMBER",
            table: "INVOICE",
            columns: new[] { "PREBILL_ID", "INVOICE_NUMBER" });

        migrationBuilder.CreateIndex(
            name: "IX_INVOICE_SERIES_ID_INVOICE_NUMBER",
            table: "INVOICE",
            columns: new[] { "SERIES_ID", "INVOICE_NUMBER" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_INVOICE_STATE_ISSUE_DATE_ID",
            table: "INVOICE",
            columns: new[] { "STATE", "ISSUE_DATE", "ID" });

        InvoicesFromPrebillSql.Up(migrationBuilder, oracle: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        InvoicesFromPrebillSql.Down(migrationBuilder, oracle: true);

        migrationBuilder.DropTable(
            name: "INVOICE");

        migrationBuilder.DropCheckConstraint(
            name: "CK_PREBILL_EVENT_KIND",
            table: "PREBILL_EVENT");

        migrationBuilder.DropCheckConstraint(
            name: "CK_PREBILL_STATE",
            table: "PREBILL");

        migrationBuilder.DropCheckConstraint(
            name: "CK_INVOICE_SERIES_KIND1",
            table: "INVOICE_SERIES");

        migrationBuilder.DropCheckConstraint(
            name: "CK_CAP_LEDGER_KIND",
            table: "CAP_LEDGER");

        migrationBuilder.AddCheckConstraint(
            name: "CK_PREBILL_EVENT_KIND",
            table: "PREBILL_EVENT",
            sql: "KIND IN ('Generated', 'ValuesChanged', 'Canceled', 'Instruction', 'SectionConcluded', 'SectionReopened', 'SectionReturned', 'ReviewerChanged', 'RolledUp', 'Edited', 'Forwarded', 'Recalled', 'ReturnedToReview', 'Issuing', 'DraftsIssued', 'IssueFailed', 'DraftsCanceled', 'SecondReviewRequested')");

        migrationBuilder.AddCheckConstraint(
            name: "CK_PREBILL_STATE",
            table: "PREBILL",
            sql: "STATE IN ('InReview', 'Canceled', 'Reviewed', 'ReviewedWithRestrictions', 'ForwardedDraft', 'Issuing', 'DraftIssued', 'Adjusting')");

        migrationBuilder.AddCheckConstraint(
            name: "CK_INVOICE_SERIES_KIND",
            table: "INVOICE_SERIES",
            sql: "KIND IN ('Standard', 'ForeignCurrency', 'ExpensesOnly', 'FeesOnly')");

        migrationBuilder.AddCheckConstraint(
            name: "CK_CAP_LEDGER_KIND",
            table: "CAP_LEDGER",
            sql: "KIND IN ('Reserve', 'Release', 'Carry', 'Draw')");
    }
}
