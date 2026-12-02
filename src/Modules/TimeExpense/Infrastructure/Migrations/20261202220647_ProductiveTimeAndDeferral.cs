using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.TimeExpense.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class ProductiveTimeAndDeferral : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateOnly>(
                name: "deferred_until",
                table: "time_entry",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "productive_minutes",
                table: "time_entry",
                type: "integer",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ix_time_entry_matter_id_deferred_until",
                table: "time_entry",
                columns: new[] { "matter_id", "deferred_until" },
                filter: "deferred_until IS NOT NULL");

            migrationBuilder.AddCheckConstraint(
                name: "CK_TIME_ENTRY_PRODUCTIVE_MINUTES",
                table: "time_entry",
                sql: "productive_minutes BETWEEN 0 AND 1440");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_time_entry_matter_id_deferred_until",
                table: "time_entry");

            migrationBuilder.DropCheckConstraint(
                name: "CK_TIME_ENTRY_PRODUCTIVE_MINUTES",
                table: "time_entry");

            migrationBuilder.DropColumn(
                name: "deferred_until",
                table: "time_entry");

            migrationBuilder.DropColumn(
                name: "productive_minutes",
                table: "time_entry");
        }
    }
}
