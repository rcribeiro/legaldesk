using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.Billing.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class PrebillStoredLayers : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "amounts_version",
                table: "prebill_matter",
                type: "integer",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.AddColumn<int>(
                name: "content_version",
                table: "prebill_matter",
                type: "integer",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.AddColumn<bool>(
                name: "spread_pending",
                table: "prebill_matter",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AlterColumn<decimal>(
                name: "line_value",
                table: "prebill_line",
                type: "numeric(24,10)",
                precision: 24,
                scale: 10,
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "numeric(18,6)",
                oldPrecision: 18,
                oldScale: 6);

            migrationBuilder.AlterColumn<decimal>(
                name: "rate",
                table: "prebill_line",
                type: "numeric(24,10)",
                precision: 24,
                scale: 10,
                nullable: true,
                oldClrType: typeof(decimal),
                oldType: "numeric(18,6)",
                oldPrecision: 18,
                oldScale: 6,
                oldNullable: true);

            migrationBuilder.AddColumn<string>(
                name: "math_terms",
                table: "prebill",
                type: "jsonb",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "prebill_group",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    prebill_id = table.Column<Guid>(type: "uuid", nullable: false),
                    matter_id = table.Column<Guid>(type: "uuid", nullable: false),
                    matter_position = table.Column<int>(type: "integer", nullable: false),
                    billed_as_id = table.Column<Guid>(type: "uuid", nullable: false),
                    rate = table.Column<decimal>(type: "numeric(24,10)", precision: 24, scale: 10, nullable: false),
                    invoice_category_id = table.Column<Guid>(type: "uuid", nullable: true),
                    rate_currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    factor = table.Column<decimal>(type: "numeric(18,10)", precision: 18, scale: 10, nullable: false),
                    group_month = table.Column<DateOnly>(type: "date", nullable: false),
                    rounding_period = table.Column<DateOnly>(type: "date", nullable: true),
                    group_key = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    line_count = table.Column<int>(type: "integer", nullable: false),
                    minutes = table.Column<int>(type: "integer", nullable: false),
                    value_sum = table.Column<decimal>(type: "numeric(38,10)", precision: 38, scale: 10, nullable: false),
                    amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_prebill_group", x => x.id);
                    table.ForeignKey(
                        name: "fk_prebill_group_prebill_prebill_id",
                        column: x => x.prebill_id,
                        principalTable: "prebill",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "prebill_review_request",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    prebill_id = table.Column<Guid>(type: "uuid", nullable: false),
                    idempotency_key = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    body_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    http_status = table.Column<int>(type: "integer", nullable: false),
                    outcome = table.Column<string>(type: "jsonb", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_prebill_review_request", x => x.id);
                    table.ForeignKey(
                        name: "fk_prebill_review_request_prebill_prebill_id",
                        column: x => x.prebill_id,
                        principalTable: "prebill",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "prebill_totals",
                columns: table => new
                {
                    prebill_id = table.Column<Guid>(type: "uuid", nullable: false),
                    fees_gross = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    discounts = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    fees_net = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    expenses = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    total = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    line_count = table.Column<int>(type: "integer", nullable: false),
                    minutes = table.Column<int>(type: "integer", nullable: false),
                    respread_generation = table.Column<long>(type: "bigint", nullable: false),
                    clean_generation = table.Column<long>(type: "bigint", nullable: false),
                    respread_lease_until = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    respread_lease_token = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_prebill_totals", x => x.prebill_id);
                    table.ForeignKey(
                        name: "fk_prebill_totals_prebill_prebill_id",
                        column: x => x.prebill_id,
                        principalTable: "prebill",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_prebill_group_prebill_id_billed_as_id",
                table: "prebill_group",
                columns: new[] { "prebill_id", "billed_as_id" });

            migrationBuilder.CreateIndex(
                name: "ix_prebill_group_prebill_id_matter_position_group_key",
                table: "prebill_group",
                columns: new[] { "prebill_id", "matter_position", "group_key" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_prebill_review_request_created_at",
                table: "prebill_review_request",
                column: "created_at");

            migrationBuilder.CreateIndex(
                name: "ix_prebill_review_request_prebill_id_idempotency_key",
                table: "prebill_review_request",
                columns: new[] { "prebill_id", "idempotency_key" },
                unique: true);

            // Every Pre-bill's totals, as its header has them (prebill-review §3.1): the header keeps state, the totals row the amounts.
            // Groups are not backfilled here: their key's hash is computed by one function (PrebillGroupKey.Hash), so the nightly layer
            // check builds them from the lines of Pre-bills in review generated before them (which have no terms and are never recomputed).
            migrationBuilder.Sql("INSERT INTO prebill_totals (prebill_id, fees_gross, discounts, fees_net, expenses, total, line_count, minutes, respread_generation, clean_generation) SELECT id, fees_gross, discounts, fees_net, expenses, total, line_count, minutes, 0, 0 FROM prebill");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<decimal>(
                name: "rate",
                table: "prebill_line",
                type: "numeric(18,6)",
                precision: 18,
                scale: 6,
                nullable: true,
                oldClrType: typeof(decimal),
                oldType: "numeric(24,10)",
                oldPrecision: 24,
                oldScale: 10,
                oldNullable: true);

            migrationBuilder.DropTable(
                name: "prebill_group");

            migrationBuilder.DropTable(
                name: "prebill_review_request");

            migrationBuilder.DropTable(
                name: "prebill_totals");

            migrationBuilder.DropColumn(
                name: "amounts_version",
                table: "prebill_matter");

            migrationBuilder.DropColumn(
                name: "content_version",
                table: "prebill_matter");

            migrationBuilder.DropColumn(
                name: "spread_pending",
                table: "prebill_matter");

            migrationBuilder.DropColumn(
                name: "math_terms",
                table: "prebill");

            migrationBuilder.AlterColumn<decimal>(
                name: "line_value",
                table: "prebill_line",
                type: "numeric(18,6)",
                precision: 18,
                scale: 6,
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "numeric(24,10)",
                oldPrecision: 24,
                oldScale: 10);
        }
    }
}
