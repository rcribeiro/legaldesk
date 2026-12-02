using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.Billing.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class MethodTermsAndCapLedger : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "cap_currency",
                table: "billing_arrangement",
                type: "character varying(3)",
                maxLength: 3,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "cap_invoice_amount",
                table: "billing_arrangement",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "cap_legacy_consumed",
                table: "billing_arrangement",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "cap_opening_consumed",
                table: "billing_arrangement",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "cap_overall_amount",
                table: "billing_arrangement",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "cap_reserved",
                table: "billing_arrangement",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<bool>(
                name: "caps_from_preload",
                table: "billing_arrangement",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<decimal>(
                name: "carried_balance",
                table: "billing_arrangement",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "excess_allowance_hours",
                table: "billing_arrangement",
                type: "numeric(9,2)",
                precision: 9,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "excess_allowance_kind",
                table: "billing_arrangement",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "excess_allowance_value",
                table: "billing_arrangement",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "excess_frequency_months",
                table: "billing_arrangement",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "minimum_allowance_hours",
                table: "billing_arrangement",
                type: "numeric(9,2)",
                precision: 9,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "minimum_discount_percent",
                table: "billing_arrangement",
                type: "numeric(5,2)",
                precision: 5,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "minimum_variant",
                table: "billing_arrangement",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "billing_period",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    arrangement_id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    from_month = table.Column<DateOnly>(type: "date", nullable: false),
                    to_month = table.Column<DateOnly>(type: "date", nullable: false),
                    state = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    prebill_id = table.Column<Guid>(type: "uuid", nullable: true),
                    billed_amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: true),
                    legacy_source = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    legacy_id = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_billing_period", x => x.id);
                    table.CheckConstraint("CK_BILLING_PERIOD_KIND", "kind IN ('Excess', 'Minimum')");
                    table.CheckConstraint("CK_BILLING_PERIOD_STATE", "state IN ('Open', 'OnPrebill', 'Billed')");
                    table.ForeignKey(
                        name: "fk_billing_period_billing_arrangement_arrangement_id",
                        column: x => x.arrangement_id,
                        principalTable: "billing_arrangement",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "cap_ledger",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    arrangement_id = table.Column<Guid>(type: "uuid", nullable: false),
                    prebill_id = table.Column<Guid>(type: "uuid", nullable: true),
                    kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    legacy_source = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    legacy_id = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_cap_ledger", x => x.id);
                    table.CheckConstraint("CK_CAP_LEDGER_KIND", "kind IN ('Reserve', 'Release', 'Carry', 'Draw')");
                    table.ForeignKey(
                        name: "fk_cap_ledger_billing_arrangement_arrangement_id",
                        column: x => x.arrangement_id,
                        principalTable: "billing_arrangement",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.AddCheckConstraint(
                name: "CK_BILLING_ARRANGEMENT_EXCESS_ALLOWANCE_KIND",
                table: "billing_arrangement",
                sql: "excess_allowance_kind IN ('Value', 'Hours')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_BILLING_ARRANGEMENT_MINIMUM_DISCOUNT_PERCENT",
                table: "billing_arrangement",
                sql: "minimum_discount_percent BETWEEN 0.01 AND 100");

            migrationBuilder.AddCheckConstraint(
                name: "CK_BILLING_ARRANGEMENT_MINIMUM_VARIANT",
                table: "billing_arrangement",
                sql: "minimum_variant IN ('Plain', 'MinimumDiscount', 'HourAllowance')");

            migrationBuilder.CreateIndex(
                name: "ix_billing_period_legacy_source_legacy_id",
                table: "billing_period",
                columns: new[] { "legacy_source", "legacy_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_billing_period_prebill_id",
                table: "billing_period",
                column: "prebill_id");

            migrationBuilder.CreateIndex(
                name: "ux_billing_period_from",
                table: "billing_period",
                columns: new[] { "arrangement_id", "kind", "from_month" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_cap_ledger_arrangement",
                table: "cap_ledger",
                columns: new[] { "arrangement_id", "at", "id" });

            migrationBuilder.CreateIndex(
                name: "ix_cap_ledger_legacy_source_legacy_id",
                table: "cap_ledger",
                columns: new[] { "legacy_source", "legacy_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_cap_ledger_prebill_id",
                table: "cap_ledger",
                column: "prebill_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "billing_period");

            migrationBuilder.DropTable(
                name: "cap_ledger");

            migrationBuilder.DropCheckConstraint(
                name: "CK_BILLING_ARRANGEMENT_EXCESS_ALLOWANCE_KIND",
                table: "billing_arrangement");

            migrationBuilder.DropCheckConstraint(
                name: "CK_BILLING_ARRANGEMENT_MINIMUM_DISCOUNT_PERCENT",
                table: "billing_arrangement");

            migrationBuilder.DropCheckConstraint(
                name: "CK_BILLING_ARRANGEMENT_MINIMUM_VARIANT",
                table: "billing_arrangement");

            migrationBuilder.DropColumn(
                name: "cap_currency",
                table: "billing_arrangement");

            migrationBuilder.DropColumn(
                name: "cap_invoice_amount",
                table: "billing_arrangement");

            migrationBuilder.DropColumn(
                name: "cap_legacy_consumed",
                table: "billing_arrangement");

            migrationBuilder.DropColumn(
                name: "cap_opening_consumed",
                table: "billing_arrangement");

            migrationBuilder.DropColumn(
                name: "cap_overall_amount",
                table: "billing_arrangement");

            migrationBuilder.DropColumn(
                name: "cap_reserved",
                table: "billing_arrangement");

            migrationBuilder.DropColumn(
                name: "caps_from_preload",
                table: "billing_arrangement");

            migrationBuilder.DropColumn(
                name: "carried_balance",
                table: "billing_arrangement");

            migrationBuilder.DropColumn(
                name: "excess_allowance_hours",
                table: "billing_arrangement");

            migrationBuilder.DropColumn(
                name: "excess_allowance_kind",
                table: "billing_arrangement");

            migrationBuilder.DropColumn(
                name: "excess_allowance_value",
                table: "billing_arrangement");

            migrationBuilder.DropColumn(
                name: "excess_frequency_months",
                table: "billing_arrangement");

            migrationBuilder.DropColumn(
                name: "minimum_allowance_hours",
                table: "billing_arrangement");

            migrationBuilder.DropColumn(
                name: "minimum_discount_percent",
                table: "billing_arrangement");

            migrationBuilder.DropColumn(
                name: "minimum_variant",
                table: "billing_arrangement");
        }
    }
}
