using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.Billing.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class ValuationChecks : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "frozen_at",
                table: "time_entry_valuation",
                type: "timestamp with time zone",
                nullable: true);

            // Valuations frozen before this column existed: frozen since they were last valued.
            migrationBuilder.Sql("UPDATE time_entry_valuation SET frozen_at = valued_at WHERE state = 'Frozen'");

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
                name: "ix_valuation_check_run_checked_at",
                table: "valuation_check_run",
                column: "checked_at");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "valuation_check_run");

            migrationBuilder.DropColumn(
                name: "frozen_at",
                table: "time_entry_valuation");
        }
    }
}
