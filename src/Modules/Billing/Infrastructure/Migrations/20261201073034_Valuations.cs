using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.Billing.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class Valuations : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "time_entry_valuation",
                columns: table => new
                {
                    time_entry_id = table.Column<Guid>(type: "uuid", nullable: false),
                    rate_value = table.Column<decimal>(type: "numeric(24,10)", precision: 24, scale: 10, nullable: false),
                    currency = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: true),
                    minutes = table.Column<int>(type: "integer", nullable: false),
                    entry_value = table.Column<decimal>(type: "numeric(24,10)", precision: 24, scale: 10, nullable: false),
                    category_id = table.Column<Guid>(type: "uuid", nullable: true),
                    invoice_category_id = table.Column<Guid>(type: "uuid", nullable: true),
                    trace = table.Column<string>(type: "text", nullable: false),
                    fingerprint = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    engine_version = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    problem = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    state = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    valued_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    cause = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    frozen_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_time_entry_valuation", x => x.time_entry_id);
                    table.CheckConstraint("CK_TIME_ENTRY_VALUATION_STATE", "state IN ('Current', 'Frozen')");
                });

            migrationBuilder.CreateTable(
                name: "time_entry_valuation_history",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    time_entry_id = table.Column<Guid>(type: "uuid", nullable: false),
                    rate_value = table.Column<decimal>(type: "numeric(24,10)", precision: 24, scale: 10, nullable: false),
                    currency = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: true),
                    minutes = table.Column<int>(type: "integer", nullable: false),
                    entry_value = table.Column<decimal>(type: "numeric(24,10)", precision: 24, scale: 10, nullable: false),
                    fingerprint = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    valued_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    cause = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    superseded_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    new_cause = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_time_entry_valuation_history", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "valuation_check_run",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    checked_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    reason = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    stale_outbox = table.Column<int>(type: "integer", nullable: false),
                    billed_changed = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_valuation_check_run", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_time_entry_valuation_state_engine_version",
                table: "time_entry_valuation",
                columns: new[] { "state", "engine_version" });

            migrationBuilder.CreateIndex(
                name: "ix_time_entry_valuation_history_time_entry_id_superseded_at",
                table: "time_entry_valuation_history",
                columns: new[] { "time_entry_id", "superseded_at" });

            migrationBuilder.CreateIndex(
                name: "ix_valuation_check_run_checked_at",
                table: "valuation_check_run",
                column: "checked_at");

            // Time & Expense's time_entry (ADR-0031), migrated before Billing: a deleted entry takes its current valuation.
            migrationBuilder.Sql("ALTER TABLE time_entry_valuation ADD CONSTRAINT fk_time_entry_valuation_time_entry FOREIGN KEY (time_entry_id) REFERENCES time_entry (id) ON DELETE CASCADE");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "time_entry_valuation");

            migrationBuilder.DropTable(
                name: "time_entry_valuation_history");

            migrationBuilder.DropTable(
                name: "valuation_check_run");
        }
    }
}
