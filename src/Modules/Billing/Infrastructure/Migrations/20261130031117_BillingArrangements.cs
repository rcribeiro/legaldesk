using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.Billing.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class BillingArrangements : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "billing_arrangement",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    code = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    name_key = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    name_search = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    client_id = table.Column<Guid>(type: "uuid", nullable: false),
                    fee_type_id = table.Column<Guid>(type: "uuid", nullable: true),
                    currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    invoice_language = table.Column<string>(type: "character varying(5)", maxLength: 5, nullable: false),
                    cover_letter_language = table.Column<string>(type: "character varying(5)", maxLength: 5, nullable: true),
                    narrative = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    notes = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    active = table.Column<bool>(type: "boolean", nullable: false),
                    inactive_reason = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    status_month = table.Column<DateOnly>(type: "date", nullable: false),
                    payors_changed_by_user = table.Column<bool>(type: "boolean", nullable: false),
                    legacy_source = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    legacy_id = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    created_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_billing_arrangement", x => x.id);
                    table.CheckConstraint("CK_BILLING_ARRANGEMENT_STATUS", "status IN ('Ready', 'Incomplete', 'Inactive')");
                    table.ForeignKey(
                        name: "fk_billing_arrangement_fee_type_fee_type_id",
                        column: x => x.fee_type_id,
                        principalTable: "fee_type",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "billing_counter",
                columns: table => new
                {
                    counter_key = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    counter_value = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_billing_counter", x => x.counter_key);
                });

            migrationBuilder.CreateTable(
                name: "billing_coverage_check_request",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    requested_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    requested_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    started_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    finished_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    open_issues = table.Column<int>(type: "integer", nullable: true),
                    failure = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_billing_coverage_check_request", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "billing_issue",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    code = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    matter_id = table.Column<Guid>(type: "uuid", nullable: false),
                    item_kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    month = table.Column<DateOnly>(type: "date", nullable: false),
                    items = table.Column<int>(type: "integer", nullable: false),
                    state = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    opened_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    opened_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    checked_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    closed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    closed_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_billing_issue", x => x.id);
                    table.CheckConstraint("CK_BILLING_ISSUE_ITEM_KIND", "item_kind IN ('Fees', 'Services', 'Expenses', 'SuccessFees')");
                    table.CheckConstraint("CK_BILLING_ISSUE_STATE", "state IN ('Open', 'Resolved', 'Dismissed')");
                });

            migrationBuilder.CreateTable(
                name: "billing_arrangement_change",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    arrangement_id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    reason = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    detail = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    changed_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    changed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_billing_arrangement_change", x => x.id);
                    table.CheckConstraint("CK_BILLING_ARRANGEMENT_CHANGE_KIND", "kind IN ('Created', 'Updated', 'CoverageChanged', 'CoverageMovedIn', 'CoverageMovedOut', 'Deactivated', 'Activated', 'PayorsMerged')");
                    table.ForeignKey(
                        name: "fk_billing_arrangement_change_billing_arrangement_arrangement_",
                        column: x => x.arrangement_id,
                        principalTable: "billing_arrangement",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "billing_arrangement_payor",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    person_id = table.Column<Guid>(type: "uuid", nullable: false),
                    address_id = table.Column<Guid>(type: "uuid", nullable: true),
                    share_percent = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: false),
                    po_number = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    arrangement_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_billing_arrangement_payor", x => x.id);
                    table.CheckConstraint("CK_BILLING_ARRANGEMENT_PAYOR_SHARE_PERCENT", "share_percent BETWEEN 0.01 AND 100");
                    table.ForeignKey(
                        name: "fk_billing_arrangement_payor_billing_arrangement_arrangement_id",
                        column: x => x.arrangement_id,
                        principalTable: "billing_arrangement",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "billing_coverage",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    arrangement_id = table.Column<Guid>(type: "uuid", nullable: false),
                    matter_id = table.Column<Guid>(type: "uuid", nullable: false),
                    item_kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    from_month = table.Column<DateOnly>(type: "date", nullable: false),
                    to_month = table.Column<DateOnly>(type: "date", nullable: true),
                    created_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_billing_coverage", x => x.id);
                    table.CheckConstraint("CK_BILLING_COVERAGE_ITEM_KIND", "item_kind IN ('Fees', 'Services', 'Expenses', 'SuccessFees')");
                    table.ForeignKey(
                        name: "fk_billing_coverage_billing_arrangement_arrangement_id",
                        column: x => x.arrangement_id,
                        principalTable: "billing_arrangement",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_billing_arrangement_client_id",
                table: "billing_arrangement",
                column: "client_id");

            migrationBuilder.CreateIndex(
                name: "ix_billing_arrangement_client_id_name_key",
                table: "billing_arrangement",
                columns: new[] { "client_id", "name_key" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_billing_arrangement_code",
                table: "billing_arrangement",
                column: "code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_billing_arrangement_fee_type_id",
                table: "billing_arrangement",
                column: "fee_type_id");

            migrationBuilder.CreateIndex(
                name: "ix_billing_arrangement_legacy_source_legacy_id",
                table: "billing_arrangement",
                columns: new[] { "legacy_source", "legacy_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_billing_arrangement_name_search",
                table: "billing_arrangement",
                column: "name_search");

            migrationBuilder.CreateIndex(
                name: "ix_billing_arrangement_status",
                table: "billing_arrangement",
                column: "status");

            migrationBuilder.CreateIndex(
                name: "ix_billing_arrangement_status_month",
                table: "billing_arrangement",
                column: "status_month");

            migrationBuilder.CreateIndex(
                name: "ix_billing_arrangement_change_arrangement_id_changed_at",
                table: "billing_arrangement_change",
                columns: new[] { "arrangement_id", "changed_at" });

            migrationBuilder.CreateIndex(
                name: "ix_billing_arrangement_payor_address_id",
                table: "billing_arrangement_payor",
                column: "address_id");

            migrationBuilder.CreateIndex(
                name: "ix_billing_arrangement_payor_arrangement_id_person_id",
                table: "billing_arrangement_payor",
                columns: new[] { "arrangement_id", "person_id" });

            migrationBuilder.CreateIndex(
                name: "ix_billing_arrangement_payor_person_id",
                table: "billing_arrangement_payor",
                column: "person_id");

            migrationBuilder.CreateIndex(
                name: "ix_billing_coverage_arrangement_id",
                table: "billing_coverage",
                column: "arrangement_id");

            migrationBuilder.CreateIndex(
                name: "ix_billing_coverage_matter_id_item_kind_from_month",
                table: "billing_coverage",
                columns: new[] { "matter_id", "item_kind", "from_month" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_billing_coverage_check_request_finished_at",
                table: "billing_coverage_check_request",
                column: "finished_at");

            migrationBuilder.CreateIndex(
                name: "ix_billing_issue_code_matter_id_item_kind_month",
                table: "billing_issue",
                columns: new[] { "code", "matter_id", "item_kind", "month" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_billing_issue_state_matter_id",
                table: "billing_issue",
                columns: new[] { "state", "matter_id" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "billing_arrangement_change");

            migrationBuilder.DropTable(
                name: "billing_arrangement_payor");

            migrationBuilder.DropTable(
                name: "billing_counter");

            migrationBuilder.DropTable(
                name: "billing_coverage");

            migrationBuilder.DropTable(
                name: "billing_coverage_check_request");

            migrationBuilder.DropTable(
                name: "billing_issue");

            migrationBuilder.DropTable(
                name: "billing_arrangement");
        }
    }
}
