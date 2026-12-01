using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.Billing.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class PrebillCore : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "attempts",
                table: "billing_issue",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "detail",
                table: "billing_issue",
                type: "character varying(2000)",
                maxLength: 2000,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "prebill",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    prebill_number = table.Column<long>(type: "bigint", nullable: false),
                    arrangement_id = table.Column<Guid>(type: "uuid", nullable: false),
                    client_id = table.Column<Guid>(type: "uuid", nullable: false),
                    state = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    fees_from = table.Column<DateOnly>(type: "date", nullable: true),
                    fees_to = table.Column<DateOnly>(type: "date", nullable: false),
                    item_kinds = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    billing_attorney_id = table.Column<Guid>(type: "uuid", nullable: true),
                    billing_office_id = table.Column<Guid>(type: "uuid", nullable: true),
                    snapshot = table.Column<string>(type: "jsonb", nullable: false),
                    fees_gross = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    discounts = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    fees_net = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    expenses = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    total = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    line_count = table.Column<int>(type: "integer", nullable: false),
                    minutes = table.Column<int>(type: "integer", nullable: false),
                    matter_count = table.Column<int>(type: "integer", nullable: false),
                    engine_version = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    values_changed = table.Column<bool>(type: "boolean", nullable: false),
                    values_changed_by = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: true),
                    batch_id = table.Column<Guid>(type: "uuid", nullable: true),
                    batch_unit_id = table.Column<Guid>(type: "uuid", nullable: true),
                    generated_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    generated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    canceled_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    canceled_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    cancel_reason = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_prebill", x => x.id);
                    table.CheckConstraint("CK_PREBILL_STATE", "state IN ('InReview', 'Canceled')");
                    table.ForeignKey(
                        name: "fk_prebill_billing_arrangement_arrangement_id",
                        column: x => x.arrangement_id,
                        principalTable: "billing_arrangement",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "prebill_batch",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    batch_number = table.Column<long>(type: "bigint", nullable: false),
                    state = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    criterion = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    selection = table.Column<string>(type: "jsonb", nullable: true),
                    fees_from = table.Column<DateOnly>(type: "date", nullable: true),
                    fees_to = table.Column<DateOnly>(type: "date", nullable: false),
                    item_kinds = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    parent_id = table.Column<Guid>(type: "uuid", nullable: true),
                    requested_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    profile_id = table.Column<Guid>(type: "uuid", nullable: true),
                    requested_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    idempotency_key = table.Column<string>(type: "character varying(320)", maxLength: 320, nullable: true),
                    expanded_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    finished_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    canceled_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_prebill_batch", x => x.id);
                    table.CheckConstraint("CK_PREBILL_BATCH_CRITERION", "criterion IN ('Arrangements', 'Clients', 'All')");
                    table.CheckConstraint("CK_PREBILL_BATCH_STATE", "state IN ('Expanding', 'Running', 'Finished', 'Canceled')");
                });

            migrationBuilder.CreateTable(
                name: "prebill_discount",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    prebill_id = table.Column<Guid>(type: "uuid", nullable: false),
                    matter_id = table.Column<Guid>(type: "uuid", nullable: false),
                    payor_id = table.Column<Guid>(type: "uuid", nullable: true),
                    source = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    source_id = table.Column<Guid>(type: "uuid", nullable: true),
                    label = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    percentage = table.Column<bool>(type: "boolean", nullable: false),
                    discount_percent = table.Column<decimal>(type: "numeric(9,4)", precision: 9, scale: 4, nullable: true),
                    discount_base = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    itemised = table.Column<bool>(type: "boolean", nullable: false),
                    position = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_prebill_discount", x => x.id);
                    table.ForeignKey(
                        name: "fk_prebill_discount_prebill_prebill_id",
                        column: x => x.prebill_id,
                        principalTable: "prebill",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "prebill_event",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    prebill_id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    occurred_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    changed_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    prebill_version = table.Column<int>(type: "integer", nullable: false),
                    reason = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    detail = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_prebill_event", x => x.id);
                    table.CheckConstraint("CK_PREBILL_EVENT_KIND", "kind IN ('Generated', 'ValuesChanged', 'Canceled')");
                    table.ForeignKey(
                        name: "fk_prebill_event_prebill_prebill_id",
                        column: x => x.prebill_id,
                        principalTable: "prebill",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "prebill_line",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    prebill_id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    source_id = table.Column<Guid>(type: "uuid", nullable: false),
                    matter_id = table.Column<Guid>(type: "uuid", nullable: false),
                    matter_position = table.Column<int>(type: "integer", nullable: false),
                    day = table.Column<DateOnly>(type: "date", nullable: false),
                    billed_as_id = table.Column<Guid>(type: "uuid", nullable: true),
                    category_id = table.Column<Guid>(type: "uuid", nullable: true),
                    invoice_category_id = table.Column<Guid>(type: "uuid", nullable: true),
                    minutes = table.Column<int>(type: "integer", nullable: true),
                    rate = table.Column<decimal>(type: "numeric(18,6)", precision: 18, scale: 6, nullable: true),
                    rate_currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: true),
                    line_value = table.Column<decimal>(type: "numeric(18,6)", precision: 18, scale: 6, nullable: false),
                    factor = table.Column<decimal>(type: "numeric(18,10)", precision: 18, scale: 10, nullable: false),
                    valuation_id = table.Column<Guid>(type: "uuid", nullable: true),
                    fingerprint = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    review_state = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    override_minutes = table.Column<int>(type: "integer", nullable: true),
                    override_billable = table.Column<bool>(type: "boolean", nullable: true),
                    override_billed_as_id = table.Column<Guid>(type: "uuid", nullable: true),
                    override_narrative = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    instalment = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_prebill_line", x => x.id);
                    table.CheckConstraint("CK_PREBILL_LINE_KIND", "kind IN ('Time', 'Instalment', 'TimeInFixedFee')");
                    table.ForeignKey(
                        name: "fk_prebill_line_prebill_prebill_id",
                        column: x => x.prebill_id,
                        principalTable: "prebill",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "prebill_matter",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    prebill_id = table.Column<Guid>(type: "uuid", nullable: false),
                    matter_id = table.Column<Guid>(type: "uuid", nullable: false),
                    position = table.Column<int>(type: "integer", nullable: false),
                    fees_gross = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    discounts = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    fees_net = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    expenses = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    lines = table.Column<int>(type: "integer", nullable: false),
                    minutes = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_prebill_matter", x => x.id);
                    table.ForeignKey(
                        name: "fk_prebill_matter_prebill_prebill_id",
                        column: x => x.prebill_id,
                        principalTable: "prebill",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "prebill_payor_amount",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    prebill_id = table.Column<Guid>(type: "uuid", nullable: false),
                    payor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    payor_position = table.Column<int>(type: "integer", nullable: false),
                    matter_id = table.Column<Guid>(type: "uuid", nullable: false),
                    item_kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    gross = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    discounts = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    net = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_prebill_payor_amount", x => x.id);
                    table.ForeignKey(
                        name: "fk_prebill_payor_amount_prebill_prebill_id",
                        column: x => x.prebill_id,
                        principalTable: "prebill",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "prebill_arrangement_claim",
                columns: table => new
                {
                    arrangement_id = table.Column<Guid>(type: "uuid", nullable: false),
                    batch_id = table.Column<Guid>(type: "uuid", nullable: false),
                    unit_id = table.Column<Guid>(type: "uuid", nullable: false),
                    claimed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_prebill_arrangement_claim", x => x.arrangement_id);
                    table.ForeignKey(
                        name: "fk_prebill_arrangement_claim_billing_arrangement_arrangement_id",
                        column: x => x.arrangement_id,
                        principalTable: "billing_arrangement",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_prebill_arrangement_claim_prebill_batch_batch_id",
                        column: x => x.batch_id,
                        principalTable: "prebill_batch",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "prebill_batch_unit",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    batch_id = table.Column<Guid>(type: "uuid", nullable: false),
                    arrangement_id = table.Column<Guid>(type: "uuid", nullable: false),
                    client_id = table.Column<Guid>(type: "uuid", nullable: false),
                    outcome = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    weight = table.Column<int>(type: "integer", nullable: false),
                    job_id = table.Column<Guid>(type: "uuid", nullable: true),
                    attempts = table.Column<int>(type: "integer", nullable: false),
                    prebill_id = table.Column<Guid>(type: "uuid", nullable: true),
                    other_batch_id = table.Column<Guid>(type: "uuid", nullable: true),
                    error_code = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    note = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    issues = table.Column<int>(type: "integer", nullable: false),
                    started_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    finished_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_prebill_batch_unit", x => x.id);
                    table.CheckConstraint("CK_PREBILL_BATCH_UNIT_OUTCOME", "outcome IN ('Queued', 'Running', 'Generated', 'NothingToBill', 'BillingIssues', 'Failed', 'SkippedInOtherBatch', 'Canceled')");
                    table.ForeignKey(
                        name: "fk_prebill_batch_unit_billing_arrangement_arrangement_id",
                        column: x => x.arrangement_id,
                        principalTable: "billing_arrangement",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_prebill_batch_unit_prebill_batch_batch_id",
                        column: x => x.batch_id,
                        principalTable: "prebill_batch",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_prebill_arrangement_id_generated_at_id",
                table: "prebill",
                columns: new[] { "arrangement_id", "generated_at", "id" });

            migrationBuilder.CreateIndex(
                name: "ix_prebill_batch_id",
                table: "prebill",
                column: "batch_id");

            migrationBuilder.CreateIndex(
                name: "ix_prebill_batch_unit_id",
                table: "prebill",
                column: "batch_unit_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_prebill_billing_attorney_id_generated_at_id",
                table: "prebill",
                columns: new[] { "billing_attorney_id", "generated_at", "id" });

            migrationBuilder.CreateIndex(
                name: "ix_prebill_client_id_generated_at_id",
                table: "prebill",
                columns: new[] { "client_id", "generated_at", "id" });

            migrationBuilder.CreateIndex(
                name: "ix_prebill_generated_at_id",
                table: "prebill",
                columns: new[] { "generated_at", "id" });

            migrationBuilder.CreateIndex(
                name: "ix_prebill_prebill_number",
                table: "prebill",
                column: "prebill_number",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_prebill_state_generated_at_id",
                table: "prebill",
                columns: new[] { "state", "generated_at", "id" });

            migrationBuilder.CreateIndex(
                name: "ix_prebill_arrangement_claim_batch_id",
                table: "prebill_arrangement_claim",
                column: "batch_id");

            migrationBuilder.CreateIndex(
                name: "ix_prebill_batch_batch_number",
                table: "prebill_batch",
                column: "batch_number",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_prebill_batch_idempotency_key",
                table: "prebill_batch",
                column: "idempotency_key",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_prebill_batch_requested_by_requested_at",
                table: "prebill_batch",
                columns: new[] { "requested_by", "requested_at" });

            migrationBuilder.CreateIndex(
                name: "ix_prebill_batch_state_requested_at",
                table: "prebill_batch",
                columns: new[] { "state", "requested_at" });

            migrationBuilder.CreateIndex(
                name: "ix_prebill_batch_unit_arrangement_id",
                table: "prebill_batch_unit",
                column: "arrangement_id");

            migrationBuilder.CreateIndex(
                name: "ix_prebill_batch_unit_batch_id_arrangement_id",
                table: "prebill_batch_unit",
                columns: new[] { "batch_id", "arrangement_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_prebill_batch_unit_batch_id_outcome_weight_id",
                table: "prebill_batch_unit",
                columns: new[] { "batch_id", "outcome", "weight", "id" });

            migrationBuilder.CreateIndex(
                name: "ix_prebill_discount_prebill_id_matter_id_position",
                table: "prebill_discount",
                columns: new[] { "prebill_id", "matter_id", "position" });

            migrationBuilder.CreateIndex(
                name: "ix_prebill_event_prebill_id_at",
                table: "prebill_event",
                columns: new[] { "prebill_id", "occurred_at" });

            migrationBuilder.CreateIndex(
                name: "ix_prebill_line_prebill_id_matter_position_day_id",
                table: "prebill_line",
                columns: new[] { "prebill_id", "matter_position", "day", "id" });

            migrationBuilder.CreateIndex(
                name: "ix_prebill_line_prebill_id_source_id",
                table: "prebill_line",
                columns: new[] { "prebill_id", "source_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_prebill_line_source_id",
                table: "prebill_line",
                column: "source_id");

            migrationBuilder.CreateIndex(
                name: "ix_prebill_matter_matter_id",
                table: "prebill_matter",
                column: "matter_id");

            migrationBuilder.CreateIndex(
                name: "ix_prebill_matter_prebill_id_position",
                table: "prebill_matter",
                columns: new[] { "prebill_id", "position" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_prebill_payor_amount_prebill_id_payor_position_matter_id",
                table: "prebill_payor_amount",
                columns: new[] { "prebill_id", "payor_position", "matter_id" });
        
            // The client foreign key across modules and the Permissions of the built-in Profiles; see PrebillCoreSql.
            PrebillCoreSql.Up(migrationBuilder, oracle: false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            PrebillCoreSql.Down(migrationBuilder, oracle: false);

            migrationBuilder.DropTable(
                name: "prebill_arrangement_claim");

            migrationBuilder.DropTable(
                name: "prebill_batch_unit");

            migrationBuilder.DropTable(
                name: "prebill_discount");

            migrationBuilder.DropTable(
                name: "prebill_event");

            migrationBuilder.DropTable(
                name: "prebill_line");

            migrationBuilder.DropTable(
                name: "prebill_matter");

            migrationBuilder.DropTable(
                name: "prebill_payor_amount");

            migrationBuilder.DropTable(
                name: "prebill_batch");

            migrationBuilder.DropTable(
                name: "prebill");

            migrationBuilder.DropColumn(
                name: "attempts",
                table: "billing_issue");

            migrationBuilder.DropColumn(
                name: "detail",
                table: "billing_issue");
        }
    }
}
