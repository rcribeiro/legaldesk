using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.Billing.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class ValuationParity : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "valuation_parity",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    run_id = table.Column<Guid>(type: "uuid", nullable: false),
                    run_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    time_entry_id = table.Column<Guid>(type: "uuid", nullable: false),
                    legacy_id = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    matter_id = table.Column<Guid>(type: "uuid", nullable: false),
                    professional_id = table.Column<Guid>(type: "uuid", nullable: false),
                    entry_month = table.Column<DateOnly>(type: "date", nullable: false),
                    minutes = table.Column<int>(type: "integer", nullable: false),
                    billing_status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    outcome = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    legacy_rate = table.Column<decimal>(type: "numeric(24,10)", precision: 24, scale: 10, nullable: true),
                    legacy_value = table.Column<decimal>(type: "numeric(24,10)", precision: 24, scale: 10, nullable: true),
                    legacy_currency = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: true),
                    rate_value = table.Column<decimal>(type: "numeric(24,10)", precision: 24, scale: 10, nullable: false),
                    entry_value = table.Column<decimal>(type: "numeric(24,10)", precision: 24, scale: 10, nullable: false),
                    currency = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: true),
                    problem = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_valuation_parity", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_valuation_parity_run_at",
                table: "valuation_parity",
                column: "run_at");

            migrationBuilder.CreateIndex(
                name: "ix_valuation_parity_run_id_outcome",
                table: "valuation_parity",
                columns: new[] { "run_id", "outcome" });

            migrationBuilder.CreateIndex(
                name: "ix_valuation_parity_time_entry_id",
                table: "valuation_parity",
                column: "time_entry_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "valuation_parity");
        }
    }
}
