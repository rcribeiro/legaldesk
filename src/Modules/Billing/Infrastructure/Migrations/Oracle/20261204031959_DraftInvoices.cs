using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.Billing.Infrastructure.Migrations.Oracle;

/// <inheritdoc />
public partial class DraftInvoices : Migration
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

        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "ADJUSTED_AT",
            table: "PREBILL",
            type: "TIMESTAMP(7) WITH TIME ZONE",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "ADJUSTED_BY",
            table: "PREBILL",
            type: "NVARCHAR2(200)",
            maxLength: 200,
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "ADJUST_INSTRUCTION",
            table: "PREBILL",
            type: "NVARCHAR2(2000)",
            maxLength: 2000,
            nullable: true);

        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "FORWARDED_AT",
            table: "PREBILL",
            type: "TIMESTAMP(7) WITH TIME ZONE",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "FORWARDED_BY",
            table: "PREBILL",
            type: "NVARCHAR2(200)",
            maxLength: 200,
            nullable: true);

        migrationBuilder.CreateTable(
            name: "INVOICE_EVENT",
            columns: table => new
            {
                ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                DOCUMENT_ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                DOCUMENT = table.Column<string>(type: "NVARCHAR2(20)", maxLength: 20, nullable: false),
                KIND = table.Column<string>(type: "NVARCHAR2(30)", maxLength: 30, nullable: false),
                AT = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: false),
                BY = table.Column<string>(type: "NVARCHAR2(200)", maxLength: 200, nullable: false),
                REASON = table.Column<string>(type: "NVARCHAR2(2000)", maxLength: 2000, nullable: true),
                DETAIL = table.Column<string>(type: "NCLOB", maxLength: 4000, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_INVOICE_EVENT", x => x.ID);
                table.CheckConstraint("CK_INVOICE_EVENT_DOCUMENT", "DOCUMENT IN ('Invoice', 'Draft')");
                table.CheckConstraint("CK_INVOICE_EVENT_KIND", "KIND IN ('Issued', 'Approved', 'ApprovalUndone', 'Canceled')");
            });

        migrationBuilder.CreateTable(
            name: "ISSUANCE",
            columns: table => new
            {
                ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                PREBILL_ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                REQUEST_ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                DOCUMENT = table.Column<string>(type: "NVARCHAR2(20)", maxLength: 20, nullable: false),
                STATE = table.Column<string>(type: "NVARCHAR2(20)", maxLength: 20, nullable: false),
                ISSUE_DATE = table.Column<string>(type: "NVARCHAR2(10)", nullable: false),
                RATES_UPDATED = table.Column<bool>(type: "NUMBER(1)", nullable: false),
                FAILURE_CODE = table.Column<string>(type: "NVARCHAR2(60)", maxLength: 60, nullable: true),
                CREATED_BY = table.Column<string>(type: "NVARCHAR2(200)", maxLength: 200, nullable: false),
                CREATED_AT = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: false),
                ENDED_AT = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ISSUANCE", x => x.ID);
                table.CheckConstraint("CK_ISSUANCE_DOCUMENT", "DOCUMENT IN ('Invoice', 'Draft')");
                table.CheckConstraint("CK_ISSUANCE_STATE", "STATE IN ('Preparing', 'Done', 'Failed')");
                table.ForeignKey(
                    name: "FK_ISSUANCE_PREBILL_PREBILL_ID",
                    column: x => x.PREBILL_ID,
                    principalTable: "PREBILL",
                    principalColumn: "ID",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "ISSUE_REQUEST",
            columns: table => new
            {
                ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                DOCUMENT = table.Column<string>(type: "NVARCHAR2(20)", maxLength: 20, nullable: false),
                STATE = table.Column<string>(type: "NVARCHAR2(20)", maxLength: 20, nullable: false),
                TOTAL = table.Column<int>(type: "NUMBER(10)", nullable: false),
                ISSUED = table.Column<int>(type: "NUMBER(10)", nullable: false),
                REFUSED = table.Column<int>(type: "NUMBER(10)", nullable: false),
                REQUESTED_BY = table.Column<string>(type: "NVARCHAR2(200)", maxLength: 200, nullable: false),
                CREATED_AT = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: false),
                ENDED_AT = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: true),
                END_CODE = table.Column<string>(type: "NVARCHAR2(60)", maxLength: 60, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ISSUE_REQUEST", x => x.ID);
                table.CheckConstraint("CK_ISSUE_REQUEST_DOCUMENT", "DOCUMENT IN ('Invoice', 'Draft')");
                table.CheckConstraint("CK_ISSUE_REQUEST_STATE", "STATE IN ('Queued', 'Running', 'Done', 'Ended')");
            });

        migrationBuilder.CreateTable(
            name: "DRAFT_INVOICE",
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
                DRAFT_NUMBER = table.Column<long>(type: "NUMBER(19)", nullable: false),
                PREFIX = table.Column<string>(type: "NVARCHAR2(10)", maxLength: 10, nullable: true),
                PAYOR_ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                PAYOR_POSITION = table.Column<int>(type: "NUMBER(10)", nullable: false),
                PERSON_ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                PAYOR_NAME = table.Column<string>(type: "NVARCHAR2(300)", maxLength: 300, nullable: true),
                BILLING_ATTORNEY_ID = table.Column<Guid>(type: "RAW(16)", nullable: true),
                STATE = table.Column<string>(type: "NVARCHAR2(20)", maxLength: 20, nullable: false),
                ISSUE_DATE = table.Column<string>(type: "NVARCHAR2(10)", nullable: false),
                DUE_DATE = table.Column<string>(type: "NVARCHAR2(10)", nullable: false),
                APPROVAL_DUE = table.Column<string>(type: "NVARCHAR2(10)", nullable: true),
                CURRENCY = table.Column<string>(type: "NVARCHAR2(3)", maxLength: 3, nullable: false),
                GROSS = table.Column<decimal>(type: "DECIMAL(18,2)", precision: 18, scale: 2, nullable: false),
                DISCOUNTS = table.Column<decimal>(type: "DECIMAL(18,2)", precision: 18, scale: 2, nullable: false),
                NET = table.Column<decimal>(type: "DECIMAL(18,2)", precision: 18, scale: 2, nullable: false),
                PAYOR_CURRENCY = table.Column<string>(type: "NVARCHAR2(3)", maxLength: 3, nullable: true),
                PAYOR_RATE = table.Column<decimal>(type: "DECIMAL(18,10)", precision: 18, scale: 10, nullable: true),
                NET_PAYOR_CURRENCY = table.Column<decimal>(type: "DECIMAL(18,2)", precision: 18, scale: 2, nullable: true),
                ADDRESSEE = table.Column<string>(type: "CLOB", nullable: false),
                APPROVED_BY = table.Column<string>(type: "NVARCHAR2(200)", maxLength: 200, nullable: true),
                APPROVED_AT = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: true),
                APPROVER_NAME = table.Column<string>(type: "NVARCHAR2(200)", maxLength: 200, nullable: true),
                APPROVAL_NOTE = table.Column<string>(type: "NVARCHAR2(2000)", maxLength: 2000, nullable: true),
                CANCELED_BY = table.Column<string>(type: "NVARCHAR2(200)", maxLength: 200, nullable: true),
                CANCELED_AT = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: true),
                CANCEL_REASON = table.Column<string>(type: "NVARCHAR2(2000)", maxLength: 2000, nullable: true),
                CREATED_BY = table.Column<string>(type: "NVARCHAR2(200)", maxLength: 200, nullable: false),
                CREATED_AT = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: false),
                VERSION = table.Column<int>(type: "NUMBER(10)", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_DRAFT_INVOICE", x => x.ID);
                table.CheckConstraint("CK_DRAFT_INVOICE_ADDRESSEE", "ADDRESSEE IS JSON");
                table.CheckConstraint("CK_DRAFT_INVOICE_STATE", "STATE IN ('AwaitingApproval', 'Approved', 'Invoiced', 'Canceled')");
                table.ForeignKey(
                    name: "FK_DRAFT_INVOICE_BILLING_ARRANGEMENT_ARRANGEMENT_ID",
                    column: x => x.ARRANGEMENT_ID,
                    principalTable: "BILLING_ARRANGEMENT",
                    principalColumn: "ID",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_DRAFT_INVOICE_INVOICE_SERIES_SERIES_ID",
                    column: x => x.SERIES_ID,
                    principalTable: "INVOICE_SERIES",
                    principalColumn: "ID",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_DRAFT_INVOICE_ISSUANCE_ISSUANCE_ID",
                    column: x => x.ISSUANCE_ID,
                    principalTable: "ISSUANCE",
                    principalColumn: "ID",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_DRAFT_INVOICE_PREBILL_PREBILL_ID",
                    column: x => x.PREBILL_ID,
                    principalTable: "PREBILL",
                    principalColumn: "ID",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "ISSUANCE_AMOUNT",
            columns: table => new
            {
                ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                ISSUANCE_ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                PAYOR_ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                PAYOR_POSITION = table.Column<int>(type: "NUMBER(10)", nullable: false),
                MATTER_ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                MATTER_POSITION = table.Column<int>(type: "NUMBER(10)", nullable: false),
                ITEM_KIND = table.Column<string>(type: "NVARCHAR2(20)", maxLength: 20, nullable: false),
                GROSS = table.Column<decimal>(type: "DECIMAL(18,2)", precision: 18, scale: 2, nullable: false),
                DISCOUNTS = table.Column<decimal>(type: "DECIMAL(18,2)", precision: 18, scale: 2, nullable: false),
                NET = table.Column<decimal>(type: "DECIMAL(18,2)", precision: 18, scale: 2, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ISSUANCE_AMOUNT", x => x.ID);
                table.ForeignKey(
                    name: "FK_ISSUANCE_AMOUNT_ISSUANCE_ISSUANCE_ID",
                    column: x => x.ISSUANCE_ID,
                    principalTable: "ISSUANCE",
                    principalColumn: "ID",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "ISSUANCE_DISCOUNT",
            columns: table => new
            {
                ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                ISSUANCE_ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                PAYOR_POSITION = table.Column<int>(type: "NUMBER(10)", nullable: false),
                MATTER_ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                MATTER_POSITION = table.Column<int>(type: "NUMBER(10)", nullable: false),
                DISCOUNT_LINE_ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                SOURCE = table.Column<string>(type: "NVARCHAR2(30)", maxLength: 30, nullable: false),
                LABEL = table.Column<string>(type: "NVARCHAR2(400)", maxLength: 400, nullable: false),
                DISCOUNT_PERCENT = table.Column<decimal>(type: "DECIMAL(9,4)", precision: 9, scale: 4, nullable: true),
                BASE = table.Column<decimal>(type: "DECIMAL(18,2)", precision: 18, scale: 2, nullable: false),
                AMOUNT = table.Column<decimal>(type: "DECIMAL(18,2)", precision: 18, scale: 2, nullable: false),
                POSITION = table.Column<int>(type: "NUMBER(10)", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ISSUANCE_DISCOUNT", x => x.ID);
                table.ForeignKey(
                    name: "FK_ISSUANCE_DISCOUNT_ISSUANCE_ISSUANCE_ID",
                    column: x => x.ISSUANCE_ID,
                    principalTable: "ISSUANCE",
                    principalColumn: "ID",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "ISSUANCE_EXCHANGE_RATE",
            columns: table => new
            {
                ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                ISSUANCE_ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                FROM_CURRENCY = table.Column<string>(type: "NVARCHAR2(3)", maxLength: 3, nullable: false),
                TO_CURRENCY = table.Column<string>(type: "NVARCHAR2(3)", maxLength: 3, nullable: false),
                RATE = table.Column<decimal>(type: "DECIMAL(18,10)", precision: 18, scale: 10, nullable: false),
                REFERENCE_DATE = table.Column<string>(type: "NVARCHAR2(10)", nullable: false),
                RATE_DATE = table.Column<string>(type: "NVARCHAR2(10)", nullable: false),
                SOURCE = table.Column<string>(type: "NVARCHAR2(20)", maxLength: 20, nullable: false),
                BULLETIN = table.Column<string>(type: "NVARCHAR2(40)", maxLength: 40, nullable: true),
                LOOKBACK_DAYS = table.Column<int>(type: "NUMBER(10)", nullable: false),
                UPDATED = table.Column<bool>(type: "NUMBER(1)", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ISSUANCE_EXCHANGE_RATE", x => x.ID);
                table.ForeignKey(
                    name: "FK_ISSUANCE_EXCHANGE_RATE_ISSUANCE_ISSUANCE_ID",
                    column: x => x.ISSUANCE_ID,
                    principalTable: "ISSUANCE",
                    principalColumn: "ID",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "ISSUE_REQUEST_UNIT",
            columns: table => new
            {
                REQUEST_ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                SEQ = table.Column<int>(type: "NUMBER(10)", nullable: false),
                PREBILL_ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                OUTCOME = table.Column<string>(type: "NVARCHAR2(20)", maxLength: 20, nullable: false),
                CODE = table.Column<string>(type: "NVARCHAR2(60)", maxLength: 60, nullable: true),
                ISSUANCE_ID = table.Column<Guid>(type: "RAW(16)", nullable: true),
                FIRST_NUMBER = table.Column<long>(type: "NUMBER(19)", nullable: true),
                LAST_NUMBER = table.Column<long>(type: "NUMBER(19)", nullable: true),
                DUE_DATES = table.Column<string>(type: "NCLOB", maxLength: 4000, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ISSUE_REQUEST_UNIT", x => new { x.REQUEST_ID, x.SEQ });
                table.CheckConstraint("CK_ISSUE_REQUEST_UNIT_OUTCOME", "OUTCOME IN ('Pending', 'Issued', 'Refused')");
                table.ForeignKey(
                    name: "FK_ISSUE_REQUEST_UNIT_ISSUE_REQUEST_REQUEST_ID",
                    column: x => x.REQUEST_ID,
                    principalTable: "ISSUE_REQUEST",
                    principalColumn: "ID",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_ISSUE_REQUEST_UNIT_PREBILL_PREBILL_ID",
                    column: x => x.PREBILL_ID,
                    principalTable: "PREBILL",
                    principalColumn: "ID",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.AddCheckConstraint(
            name: "CK_PREBILL_EVENT_KIND",
            table: "PREBILL_EVENT",
            sql: "KIND IN ('Generated', 'ValuesChanged', 'Canceled', 'Instruction', 'SectionConcluded', 'SectionReopened', 'SectionReturned', 'ReviewerChanged', 'RolledUp', 'Edited', 'Forwarded', 'Recalled', 'ReturnedToReview', 'Issuing', 'DraftsIssued', 'IssueFailed', 'DraftsCanceled')");

        migrationBuilder.AddCheckConstraint(
            name: "CK_PREBILL_STATE",
            table: "PREBILL",
            sql: "STATE IN ('InReview', 'Canceled', 'Reviewed', 'ReviewedWithRestrictions', 'ForwardedDraft', 'Issuing', 'DraftIssued', 'Adjusting')");

        migrationBuilder.CreateIndex(
            name: "IX_DRAFT_INVOICE_ARRANGEMENT_ID_ISSUE_DATE_ID",
            table: "DRAFT_INVOICE",
            columns: new[] { "ARRANGEMENT_ID", "ISSUE_DATE", "ID" });

        migrationBuilder.CreateIndex(
            name: "IX_DRAFT_INVOICE_BILLING_ATTORNEY_ID_ISSUE_DATE_ID",
            table: "DRAFT_INVOICE",
            columns: new[] { "BILLING_ATTORNEY_ID", "ISSUE_DATE", "ID" });

        migrationBuilder.CreateIndex(
            name: "IX_DRAFT_INVOICE_CLIENT_ID_ISSUE_DATE_ID",
            table: "DRAFT_INVOICE",
            columns: new[] { "CLIENT_ID", "ISSUE_DATE", "ID" });

        migrationBuilder.CreateIndex(
            name: "IX_DRAFT_INVOICE_ISSUANCE_ID",
            table: "DRAFT_INVOICE",
            column: "ISSUANCE_ID");

        migrationBuilder.CreateIndex(
            name: "IX_DRAFT_INVOICE_ISSUE_DATE_ID",
            table: "DRAFT_INVOICE",
            columns: new[] { "ISSUE_DATE", "ID" });

        migrationBuilder.CreateIndex(
            name: "IX_DRAFT_INVOICE_OFFICE_ID_ISSUE_DATE_ID",
            table: "DRAFT_INVOICE",
            columns: new[] { "OFFICE_ID", "ISSUE_DATE", "ID" });

        migrationBuilder.CreateIndex(
            name: "IX_DRAFT_INVOICE_PREBILL_ID_DRAFT_NUMBER",
            table: "DRAFT_INVOICE",
            columns: new[] { "PREBILL_ID", "DRAFT_NUMBER" });

        migrationBuilder.CreateIndex(
            name: "IX_DRAFT_INVOICE_SERIES_ID_DRAFT_NUMBER",
            table: "DRAFT_INVOICE",
            columns: new[] { "SERIES_ID", "DRAFT_NUMBER" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_DRAFT_INVOICE_STATE_APPROVAL_DUE_ID",
            table: "DRAFT_INVOICE",
            columns: new[] { "STATE", "APPROVAL_DUE", "ID" });

        migrationBuilder.CreateIndex(
            name: "IX_DRAFT_INVOICE_STATE_ISSUE_DATE_ID",
            table: "DRAFT_INVOICE",
            columns: new[] { "STATE", "ISSUE_DATE", "ID" });

        migrationBuilder.CreateIndex(
            name: "IX_INVOICE_EVENT_DOCUMENT_ID_AT_ID",
            table: "INVOICE_EVENT",
            columns: new[] { "DOCUMENT_ID", "AT", "ID" });

        migrationBuilder.CreateIndex(
            name: "IX_ISSUANCE_PREBILL_ID_CREATED_AT",
            table: "ISSUANCE",
            columns: new[] { "PREBILL_ID", "CREATED_AT" });

        migrationBuilder.CreateIndex(
            name: "IX_ISSUANCE_REQUEST_ID",
            table: "ISSUANCE",
            column: "REQUEST_ID");

        migrationBuilder.CreateIndex(
            name: "IX_ISSUANCE_AMOUNT_ISSUANCE_ID_PAYOR_POSITION_MATTER_POSITION_ITEM_KIND",
            table: "ISSUANCE_AMOUNT",
            columns: new[] { "ISSUANCE_ID", "PAYOR_POSITION", "MATTER_POSITION", "ITEM_KIND" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_ISSUANCE_DISCOUNT_ISSUANCE_ID_PAYOR_POSITION_MATTER_POSITION_POSITION",
            table: "ISSUANCE_DISCOUNT",
            columns: new[] { "ISSUANCE_ID", "PAYOR_POSITION", "MATTER_POSITION", "POSITION" });

        migrationBuilder.CreateIndex(
            name: "IX_ISSUANCE_EXCHANGE_RATE_ISSUANCE_ID",
            table: "ISSUANCE_EXCHANGE_RATE",
            column: "ISSUANCE_ID");

        migrationBuilder.CreateIndex(
            name: "IX_ISSUE_REQUEST_REQUESTED_BY_CREATED_AT",
            table: "ISSUE_REQUEST",
            columns: new[] { "REQUESTED_BY", "CREATED_AT" });

        migrationBuilder.CreateIndex(
            name: "IX_ISSUE_REQUEST_UNIT_PREBILL_ID",
            table: "ISSUE_REQUEST_UNIT",
            column: "PREBILL_ID");

        DraftInvoicesSql.Up(migrationBuilder, oracle: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        DraftInvoicesSql.Down(migrationBuilder, oracle: true);

        migrationBuilder.DropTable(
            name: "DRAFT_INVOICE");

        migrationBuilder.DropTable(
            name: "INVOICE_EVENT");

        migrationBuilder.DropTable(
            name: "ISSUANCE_AMOUNT");

        migrationBuilder.DropTable(
            name: "ISSUANCE_DISCOUNT");

        migrationBuilder.DropTable(
            name: "ISSUANCE_EXCHANGE_RATE");

        migrationBuilder.DropTable(
            name: "ISSUE_REQUEST_UNIT");

        migrationBuilder.DropTable(
            name: "ISSUANCE");

        migrationBuilder.DropTable(
            name: "ISSUE_REQUEST");

        migrationBuilder.DropCheckConstraint(
            name: "CK_PREBILL_EVENT_KIND",
            table: "PREBILL_EVENT");

        migrationBuilder.DropCheckConstraint(
            name: "CK_PREBILL_STATE",
            table: "PREBILL");

        migrationBuilder.DropColumn(
            name: "ADJUSTED_AT",
            table: "PREBILL");

        migrationBuilder.DropColumn(
            name: "ADJUSTED_BY",
            table: "PREBILL");

        migrationBuilder.DropColumn(
            name: "ADJUST_INSTRUCTION",
            table: "PREBILL");

        migrationBuilder.DropColumn(
            name: "FORWARDED_AT",
            table: "PREBILL");

        migrationBuilder.DropColumn(
            name: "FORWARDED_BY",
            table: "PREBILL");

        migrationBuilder.AddCheckConstraint(
            name: "CK_PREBILL_EVENT_KIND",
            table: "PREBILL_EVENT",
            sql: "KIND IN ('Generated', 'ValuesChanged', 'Canceled', 'Instruction', 'SectionConcluded', 'SectionReopened', 'SectionReturned', 'ReviewerChanged', 'RolledUp', 'Edited')");

        migrationBuilder.AddCheckConstraint(
            name: "CK_PREBILL_STATE",
            table: "PREBILL",
            sql: "STATE IN ('InReview', 'Canceled', 'Reviewed', 'ReviewedWithRestrictions')");
    }
}
