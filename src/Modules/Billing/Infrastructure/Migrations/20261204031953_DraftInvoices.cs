using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.Billing.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class DraftInvoices : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_PREBILL_EVENT_KIND",
                table: "prebill_event");

            migrationBuilder.DropCheckConstraint(
                name: "CK_PREBILL_STATE",
                table: "prebill");

            migrationBuilder.AddColumn<string>(
                name: "adjust_instruction",
                table: "prebill",
                type: "character varying(2000)",
                maxLength: 2000,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "adjusted_at",
                table: "prebill",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "adjusted_by",
                table: "prebill",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "forwarded_at",
                table: "prebill",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "forwarded_by",
                table: "prebill",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "invoice_event",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    document_id = table.Column<Guid>(type: "uuid", nullable: false),
                    document = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    kind = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    reason = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    detail = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_invoice_event", x => x.id);
                    table.CheckConstraint("CK_INVOICE_EVENT_DOCUMENT", "document IN ('Invoice', 'Draft')");
                    table.CheckConstraint("CK_INVOICE_EVENT_KIND", "kind IN ('Issued', 'Approved', 'ApprovalUndone', 'Canceled')");
                });

            migrationBuilder.CreateTable(
                name: "issuance",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    prebill_id = table.Column<Guid>(type: "uuid", nullable: false),
                    request_id = table.Column<Guid>(type: "uuid", nullable: false),
                    document = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    state = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    issue_date = table.Column<DateOnly>(type: "date", nullable: false),
                    rates_updated = table.Column<bool>(type: "boolean", nullable: false),
                    failure_code = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    created_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ended_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_issuance", x => x.id);
                    table.CheckConstraint("CK_ISSUANCE_DOCUMENT", "document IN ('Invoice', 'Draft')");
                    table.CheckConstraint("CK_ISSUANCE_STATE", "state IN ('Preparing', 'Done', 'Failed')");
                    table.ForeignKey(
                        name: "fk_issuance_prebill_prebill_id",
                        column: x => x.prebill_id,
                        principalTable: "prebill",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "issue_request",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    document = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    state = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    total = table.Column<int>(type: "integer", nullable: false),
                    issued = table.Column<int>(type: "integer", nullable: false),
                    refused = table.Column<int>(type: "integer", nullable: false),
                    requested_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ended_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    end_code = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_issue_request", x => x.id);
                    table.CheckConstraint("CK_ISSUE_REQUEST_DOCUMENT", "document IN ('Invoice', 'Draft')");
                    table.CheckConstraint("CK_ISSUE_REQUEST_STATE", "state IN ('Queued', 'Running', 'Done', 'Ended')");
                });

            migrationBuilder.CreateTable(
                name: "draft_invoice",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    issuance_id = table.Column<Guid>(type: "uuid", nullable: false),
                    prebill_id = table.Column<Guid>(type: "uuid", nullable: false),
                    prebill_number = table.Column<long>(type: "bigint", nullable: false),
                    arrangement_id = table.Column<Guid>(type: "uuid", nullable: false),
                    client_id = table.Column<Guid>(type: "uuid", nullable: false),
                    office_id = table.Column<Guid>(type: "uuid", nullable: false),
                    series_id = table.Column<Guid>(type: "uuid", nullable: false),
                    draft_number = table.Column<long>(type: "bigint", nullable: false),
                    prefix = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: true),
                    payor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    payor_position = table.Column<int>(type: "integer", nullable: false),
                    person_id = table.Column<Guid>(type: "uuid", nullable: false),
                    payor_name = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    billing_attorney_id = table.Column<Guid>(type: "uuid", nullable: true),
                    state = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    issue_date = table.Column<DateOnly>(type: "date", nullable: false),
                    due_date = table.Column<DateOnly>(type: "date", nullable: false),
                    approval_due = table.Column<DateOnly>(type: "date", nullable: true),
                    currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    gross = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    discounts = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    net = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    payor_currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: true),
                    payor_rate = table.Column<decimal>(type: "numeric(18,10)", precision: 18, scale: 10, nullable: true),
                    net_payor_currency = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: true),
                    addressee = table.Column<string>(type: "jsonb", nullable: false),
                    approved_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    approved_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    approver_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    approval_note = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    canceled_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    canceled_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    cancel_reason = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    created_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_draft_invoice", x => x.id);
                    table.CheckConstraint("CK_DRAFT_INVOICE_STATE", "state IN ('AwaitingApproval', 'Approved', 'Invoiced', 'Canceled')");
                    table.ForeignKey(
                        name: "fk_draft_invoice_billing_arrangement_arrangement_id",
                        column: x => x.arrangement_id,
                        principalTable: "billing_arrangement",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_draft_invoice_invoice_series_series_id",
                        column: x => x.series_id,
                        principalTable: "invoice_series",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_draft_invoice_issuance_issuance_id",
                        column: x => x.issuance_id,
                        principalTable: "issuance",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_draft_invoice_prebill_prebill_id",
                        column: x => x.prebill_id,
                        principalTable: "prebill",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "issuance_amount",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    issuance_id = table.Column<Guid>(type: "uuid", nullable: false),
                    payor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    payor_position = table.Column<int>(type: "integer", nullable: false),
                    matter_id = table.Column<Guid>(type: "uuid", nullable: false),
                    matter_position = table.Column<int>(type: "integer", nullable: false),
                    item_kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    gross = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    discounts = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    net = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_issuance_amount", x => x.id);
                    table.ForeignKey(
                        name: "fk_issuance_amount_issuance_issuance_id",
                        column: x => x.issuance_id,
                        principalTable: "issuance",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "issuance_discount",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    issuance_id = table.Column<Guid>(type: "uuid", nullable: false),
                    payor_position = table.Column<int>(type: "integer", nullable: false),
                    matter_id = table.Column<Guid>(type: "uuid", nullable: false),
                    matter_position = table.Column<int>(type: "integer", nullable: false),
                    discount_line_id = table.Column<Guid>(type: "uuid", nullable: false),
                    source = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    label = table.Column<string>(type: "character varying(400)", maxLength: 400, nullable: false),
                    discount_percent = table.Column<decimal>(type: "numeric(9,4)", precision: 9, scale: 4, nullable: true),
                    @base = table.Column<decimal>(name: "base", type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    position = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_issuance_discount", x => x.id);
                    table.ForeignKey(
                        name: "fk_issuance_discount_issuance_issuance_id",
                        column: x => x.issuance_id,
                        principalTable: "issuance",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "issuance_exchange_rate",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    issuance_id = table.Column<Guid>(type: "uuid", nullable: false),
                    from_currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    to_currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    rate = table.Column<decimal>(type: "numeric(18,10)", precision: 18, scale: 10, nullable: false),
                    reference_date = table.Column<DateOnly>(type: "date", nullable: false),
                    rate_date = table.Column<DateOnly>(type: "date", nullable: false),
                    source = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    bulletin = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    lookback_days = table.Column<int>(type: "integer", nullable: false),
                    updated = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_issuance_exchange_rate", x => x.id);
                    table.ForeignKey(
                        name: "fk_issuance_exchange_rate_issuance_issuance_id",
                        column: x => x.issuance_id,
                        principalTable: "issuance",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "issue_request_unit",
                columns: table => new
                {
                    request_id = table.Column<Guid>(type: "uuid", nullable: false),
                    seq = table.Column<int>(type: "integer", nullable: false),
                    prebill_id = table.Column<Guid>(type: "uuid", nullable: false),
                    outcome = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    code = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    issuance_id = table.Column<Guid>(type: "uuid", nullable: true),
                    first_number = table.Column<long>(type: "bigint", nullable: true),
                    last_number = table.Column<long>(type: "bigint", nullable: true),
                    due_dates = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_issue_request_unit", x => new { x.request_id, x.seq });
                    table.CheckConstraint("CK_ISSUE_REQUEST_UNIT_OUTCOME", "outcome IN ('Pending', 'Issued', 'Refused')");
                    table.ForeignKey(
                        name: "fk_issue_request_unit_issue_request_request_id",
                        column: x => x.request_id,
                        principalTable: "issue_request",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_issue_request_unit_prebill_prebill_id",
                        column: x => x.prebill_id,
                        principalTable: "prebill",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.AddCheckConstraint(
                name: "CK_PREBILL_EVENT_KIND",
                table: "prebill_event",
                sql: "kind IN ('Generated', 'ValuesChanged', 'Canceled', 'Instruction', 'SectionConcluded', 'SectionReopened', 'SectionReturned', 'ReviewerChanged', 'RolledUp', 'Edited', 'Forwarded', 'Recalled', 'ReturnedToReview', 'Issuing', 'DraftsIssued', 'IssueFailed', 'DraftsCanceled')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_PREBILL_STATE",
                table: "prebill",
                sql: "state IN ('InReview', 'Canceled', 'Reviewed', 'ReviewedWithRestrictions', 'ForwardedDraft', 'Issuing', 'DraftIssued', 'Adjusting')");

            migrationBuilder.CreateIndex(
                name: "ix_draft_invoice_arrangement_id_issue_date_id",
                table: "draft_invoice",
                columns: new[] { "arrangement_id", "issue_date", "id" });

            migrationBuilder.CreateIndex(
                name: "ix_draft_invoice_billing_attorney_id_issue_date_id",
                table: "draft_invoice",
                columns: new[] { "billing_attorney_id", "issue_date", "id" });

            migrationBuilder.CreateIndex(
                name: "ix_draft_invoice_client_id_issue_date_id",
                table: "draft_invoice",
                columns: new[] { "client_id", "issue_date", "id" });

            migrationBuilder.CreateIndex(
                name: "ix_draft_invoice_issuance_id",
                table: "draft_invoice",
                column: "issuance_id");

            migrationBuilder.CreateIndex(
                name: "ix_draft_invoice_issue_date_id",
                table: "draft_invoice",
                columns: new[] { "issue_date", "id" });

            migrationBuilder.CreateIndex(
                name: "ix_draft_invoice_office_id_issue_date_id",
                table: "draft_invoice",
                columns: new[] { "office_id", "issue_date", "id" });

            migrationBuilder.CreateIndex(
                name: "ix_draft_invoice_prebill_id_draft_number",
                table: "draft_invoice",
                columns: new[] { "prebill_id", "draft_number" });

            migrationBuilder.CreateIndex(
                name: "ix_draft_invoice_series_id_draft_number",
                table: "draft_invoice",
                columns: new[] { "series_id", "draft_number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_draft_invoice_state_approval_due_id",
                table: "draft_invoice",
                columns: new[] { "state", "approval_due", "id" });

            migrationBuilder.CreateIndex(
                name: "ix_draft_invoice_state_issue_date_id",
                table: "draft_invoice",
                columns: new[] { "state", "issue_date", "id" });

            migrationBuilder.CreateIndex(
                name: "ix_invoice_event_document_id_at_id",
                table: "invoice_event",
                columns: new[] { "document_id", "at", "id" });

            migrationBuilder.CreateIndex(
                name: "ix_issuance_prebill_id_created_at",
                table: "issuance",
                columns: new[] { "prebill_id", "created_at" });

            migrationBuilder.CreateIndex(
                name: "ix_issuance_request_id",
                table: "issuance",
                column: "request_id");

            migrationBuilder.CreateIndex(
                name: "ix_issuance_amount_issuance_id_payor_position_matter_position_",
                table: "issuance_amount",
                columns: new[] { "issuance_id", "payor_position", "matter_position", "item_kind" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_issuance_discount_issuance_id_payor_position_matter_positio",
                table: "issuance_discount",
                columns: new[] { "issuance_id", "payor_position", "matter_position", "position" });

            migrationBuilder.CreateIndex(
                name: "ix_issuance_exchange_rate_issuance_id",
                table: "issuance_exchange_rate",
                column: "issuance_id");

            migrationBuilder.CreateIndex(
                name: "ix_issue_request_requested_by_created_at",
                table: "issue_request",
                columns: new[] { "requested_by", "created_at" });

            migrationBuilder.CreateIndex(
                name: "ix_issue_request_unit_prebill_id",
                table: "issue_request_unit",
                column: "prebill_id");

            DraftInvoicesSql.Up(migrationBuilder, oracle: false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            DraftInvoicesSql.Down(migrationBuilder, oracle: false);

            migrationBuilder.DropTable(
                name: "draft_invoice");

            migrationBuilder.DropTable(
                name: "invoice_event");

            migrationBuilder.DropTable(
                name: "issuance_amount");

            migrationBuilder.DropTable(
                name: "issuance_discount");

            migrationBuilder.DropTable(
                name: "issuance_exchange_rate");

            migrationBuilder.DropTable(
                name: "issue_request_unit");

            migrationBuilder.DropTable(
                name: "issuance");

            migrationBuilder.DropTable(
                name: "issue_request");

            migrationBuilder.DropCheckConstraint(
                name: "CK_PREBILL_EVENT_KIND",
                table: "prebill_event");

            migrationBuilder.DropCheckConstraint(
                name: "CK_PREBILL_STATE",
                table: "prebill");

            migrationBuilder.DropColumn(
                name: "adjust_instruction",
                table: "prebill");

            migrationBuilder.DropColumn(
                name: "adjusted_at",
                table: "prebill");

            migrationBuilder.DropColumn(
                name: "adjusted_by",
                table: "prebill");

            migrationBuilder.DropColumn(
                name: "forwarded_at",
                table: "prebill");

            migrationBuilder.DropColumn(
                name: "forwarded_by",
                table: "prebill");

            migrationBuilder.AddCheckConstraint(
                name: "CK_PREBILL_EVENT_KIND",
                table: "prebill_event",
                sql: "kind IN ('Generated', 'ValuesChanged', 'Canceled', 'Instruction', 'SectionConcluded', 'SectionReopened', 'SectionReturned', 'ReviewerChanged', 'RolledUp', 'Edited')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_PREBILL_STATE",
                table: "prebill",
                sql: "state IN ('InReview', 'Canceled', 'Reviewed', 'ReviewedWithRestrictions')");
        }
    }
}
