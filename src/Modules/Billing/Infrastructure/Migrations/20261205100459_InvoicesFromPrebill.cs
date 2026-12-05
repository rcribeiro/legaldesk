using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.Billing.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class InvoicesFromPrebill : Migration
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

            migrationBuilder.DropCheckConstraint(
                name: "CK_CAP_LEDGER_KIND",
                table: "cap_ledger");

            migrationBuilder.AddColumn<Guid>(
                name: "billed_prebill_id",
                table: "fixed_fee_instalment",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "invoice",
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
                    series_kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    invoice_number = table.Column<long>(type: "bigint", nullable: false),
                    prefix = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: true),
                    payor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    payor_position = table.Column<int>(type: "integer", nullable: false),
                    person_id = table.Column<Guid>(type: "uuid", nullable: false),
                    payor_name = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    billing_attorney_id = table.Column<Guid>(type: "uuid", nullable: true),
                    state = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    issue_date = table.Column<DateOnly>(type: "date", nullable: false),
                    due_date = table.Column<DateOnly>(type: "date", nullable: false),
                    currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    gross = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    discounts = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    net = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    payor_currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: true),
                    payor_rate = table.Column<decimal>(type: "numeric(18,10)", precision: 18, scale: 10, nullable: true),
                    net_payor_currency = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: true),
                    addressee = table.Column<string>(type: "jsonb", nullable: false),
                    legacy_key = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    canceled_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    canceled_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    cancel_reason = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    created_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_invoice", x => x.id);
                    table.CheckConstraint("CK_INVOICE_KIND_OF_SERIES", "series_kind IN ('Standard', 'ForeignCurrency', 'ExpensesOnly', 'FeesOnly')");
                    table.CheckConstraint("CK_INVOICE_STATE", "state IN ('Issued', 'Canceled')");
                    table.ForeignKey(
                        name: "fk_invoice_billing_arrangement_arrangement_id",
                        column: x => x.arrangement_id,
                        principalTable: "billing_arrangement",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_invoice_invoice_series_series_id",
                        column: x => x.series_id,
                        principalTable: "invoice_series",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_invoice_issuance_issuance_id",
                        column: x => x.issuance_id,
                        principalTable: "issuance",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_invoice_prebill_prebill_id",
                        column: x => x.prebill_id,
                        principalTable: "prebill",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.AddCheckConstraint(
                name: "CK_PREBILL_EVENT_KIND",
                table: "prebill_event",
                sql: "kind IN ('Generated', 'ValuesChanged', 'Canceled', 'Instruction', 'SectionConcluded', 'SectionReopened', 'SectionReturned', 'ReviewerChanged', 'RolledUp', 'Edited', 'Forwarded', 'Recalled', 'ReturnedToReview', 'Issuing', 'DraftsIssued', 'IssueFailed', 'DraftsCanceled', 'SecondReviewRequested', 'InvoicesIssued')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_PREBILL_STATE",
                table: "prebill",
                sql: "state IN ('InReview', 'Canceled', 'Reviewed', 'ReviewedWithRestrictions', 'ForwardedDraft', 'Issuing', 'DraftIssued', 'Adjusting', 'ForwardedInvoice', 'Invoiced')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_CAP_LEDGER_KIND",
                table: "cap_ledger",
                sql: "kind IN ('Reserve', 'Release', 'Carry', 'Draw', 'Consume')");

            migrationBuilder.CreateIndex(
                name: "ix_invoice_arrangement_id_issue_date_id",
                table: "invoice",
                columns: new[] { "arrangement_id", "issue_date", "id" });

            migrationBuilder.CreateIndex(
                name: "ix_invoice_billing_attorney_id_issue_date_id",
                table: "invoice",
                columns: new[] { "billing_attorney_id", "issue_date", "id" });

            migrationBuilder.CreateIndex(
                name: "ix_invoice_client_id_issue_date_id",
                table: "invoice",
                columns: new[] { "client_id", "issue_date", "id" });

            migrationBuilder.CreateIndex(
                name: "ix_invoice_due_date_id",
                table: "invoice",
                columns: new[] { "due_date", "id" });

            migrationBuilder.CreateIndex(
                name: "ix_invoice_issuance_id_payor_position",
                table: "invoice",
                columns: new[] { "issuance_id", "payor_position" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_invoice_issue_date_id",
                table: "invoice",
                columns: new[] { "issue_date", "id" });

            migrationBuilder.CreateIndex(
                name: "ix_invoice_legacy_key",
                table: "invoice",
                column: "legacy_key",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_invoice_office_id_invoice_number",
                table: "invoice",
                columns: new[] { "office_id", "invoice_number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_invoice_office_id_issue_date_id",
                table: "invoice",
                columns: new[] { "office_id", "issue_date", "id" });

            migrationBuilder.CreateIndex(
                name: "ix_invoice_prebill_id_invoice_number",
                table: "invoice",
                columns: new[] { "prebill_id", "invoice_number" });

            migrationBuilder.CreateIndex(
                name: "ix_invoice_series_id_invoice_number",
                table: "invoice",
                columns: new[] { "series_id", "invoice_number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_invoice_state_issue_date_id",
                table: "invoice",
                columns: new[] { "state", "issue_date", "id" });
            InvoicesFromPrebillSql.Up(migrationBuilder, oracle: false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            InvoicesFromPrebillSql.Down(migrationBuilder, oracle: false);

            migrationBuilder.DropTable(
                name: "invoice");

            migrationBuilder.DropCheckConstraint(
                name: "CK_PREBILL_EVENT_KIND",
                table: "prebill_event");

            migrationBuilder.DropCheckConstraint(
                name: "CK_PREBILL_STATE",
                table: "prebill");

            migrationBuilder.DropCheckConstraint(
                name: "CK_CAP_LEDGER_KIND",
                table: "cap_ledger");

            migrationBuilder.DropColumn(
                name: "billed_prebill_id",
                table: "fixed_fee_instalment");

            migrationBuilder.AddCheckConstraint(
                name: "CK_PREBILL_EVENT_KIND",
                table: "prebill_event",
                sql: "kind IN ('Generated', 'ValuesChanged', 'Canceled', 'Instruction', 'SectionConcluded', 'SectionReopened', 'SectionReturned', 'ReviewerChanged', 'RolledUp', 'Edited', 'Forwarded', 'Recalled', 'ReturnedToReview', 'Issuing', 'DraftsIssued', 'IssueFailed', 'DraftsCanceled', 'SecondReviewRequested')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_PREBILL_STATE",
                table: "prebill",
                sql: "state IN ('InReview', 'Canceled', 'Reviewed', 'ReviewedWithRestrictions', 'ForwardedDraft', 'Issuing', 'DraftIssued', 'Adjusting')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_CAP_LEDGER_KIND",
                table: "cap_ledger",
                sql: "kind IN ('Reserve', 'Release', 'Carry', 'Draw')");
        }
    }
}
