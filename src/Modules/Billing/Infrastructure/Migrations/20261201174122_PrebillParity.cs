using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.Billing.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class PrebillParity : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "prebill_parity_amount",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    run_id = table.Column<Guid>(type: "uuid", nullable: false),
                    unit_id = table.Column<Guid>(type: "uuid", nullable: false),
                    amount_level = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    legacy_key = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    matter_id = table.Column<Guid>(type: "uuid", nullable: true),
                    legacy_gross = table.Column<decimal>(type: "numeric(19,2)", precision: 19, scale: 2, nullable: false),
                    our_gross = table.Column<decimal>(type: "numeric(19,2)", precision: 19, scale: 2, nullable: false),
                    legacy_discounts = table.Column<decimal>(type: "numeric(19,2)", precision: 19, scale: 2, nullable: false),
                    our_discounts = table.Column<decimal>(type: "numeric(19,2)", precision: 19, scale: 2, nullable: false),
                    predicted = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_prebill_parity_amount", x => x.id);
                    table.CheckConstraint("CK_PREBILL_PARITY_AMOUNT_AMOUNT_LEVEL", "amount_level IN ('Matter', 'Payor')");
                });

            migrationBuilder.CreateTable(
                name: "prebill_parity_line",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    run_id = table.Column<Guid>(type: "uuid", nullable: false),
                    unit_id = table.Column<Guid>(type: "uuid", nullable: false),
                    legacy_id = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    time_entry_id = table.Column<Guid>(type: "uuid", nullable: true),
                    matter_id = table.Column<Guid>(type: "uuid", nullable: false),
                    legacy_value = table.Column<decimal>(type: "numeric(24,10)", precision: 24, scale: 10, nullable: false),
                    our_value = table.Column<decimal>(type: "numeric(24,10)", precision: 24, scale: 10, nullable: true),
                    outcome = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_prebill_parity_line", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "prebill_parity_unit",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    run_id = table.Column<Guid>(type: "uuid", nullable: false),
                    run_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    unit_key = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    prebill_number = table.Column<long>(type: "bigint", nullable: false),
                    kind = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    situation = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: true),
                    reference_month = table.Column<DateOnly>(type: "date", nullable: true),
                    client_code = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    currency = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: true),
                    outcome = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    reason = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    legacy_total = table.Column<decimal>(type: "numeric(19,2)", precision: 19, scale: 2, nullable: false),
                    our_total = table.Column<decimal>(type: "numeric(19,2)", precision: 19, scale: 2, nullable: false),
                    lines = table.Column<int>(type: "integer", nullable: false),
                    differing_lines = table.Column<int>(type: "integer", nullable: false),
                    terms_differ = table.Column<bool>(type: "boolean", nullable: true),
                    grouping_differs = table.Column<bool>(type: "boolean", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_prebill_parity_unit", x => x.id);
                    table.CheckConstraint("CK_PREBILL_PARITY_UNIT_KIND", "kind IN ('Open', 'Invoiced')");
                });

            migrationBuilder.CreateIndex(
                name: "ix_valuation_parity_run_id_legacy_id",
                table: "valuation_parity",
                columns: new[] { "run_id", "legacy_id" });

            migrationBuilder.CreateIndex(
                name: "ix_prebill_parity_amount_run_id",
                table: "prebill_parity_amount",
                column: "run_id");

            migrationBuilder.CreateIndex(
                name: "ix_prebill_parity_amount_unit_id",
                table: "prebill_parity_amount",
                column: "unit_id");

            migrationBuilder.CreateIndex(
                name: "ix_prebill_parity_line_run_id",
                table: "prebill_parity_line",
                column: "run_id");

            migrationBuilder.CreateIndex(
                name: "ix_prebill_parity_line_unit_id",
                table: "prebill_parity_line",
                column: "unit_id");

            migrationBuilder.CreateIndex(
                name: "ix_prebill_parity_unit_run_at",
                table: "prebill_parity_unit",
                column: "run_at");

            migrationBuilder.CreateIndex(
                name: "ix_prebill_parity_unit_run_id_kind_currency",
                table: "prebill_parity_unit",
                columns: new[] { "run_id", "kind", "currency" });

            migrationBuilder.CreateIndex(
                name: "ix_prebill_parity_unit_run_id_outcome_prebill_number",
                table: "prebill_parity_unit",
                columns: new[] { "run_id", "outcome", "prebill_number" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "prebill_parity_amount");

            migrationBuilder.DropTable(
                name: "prebill_parity_line");

            migrationBuilder.DropTable(
                name: "prebill_parity_unit");

            migrationBuilder.DropIndex(
                name: "ix_valuation_parity_run_id_legacy_id",
                table: "valuation_parity");
        }
    }
}
