using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.Billing.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class PrebillLineFilterFacts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "activity_type_id",
                table: "prebill_line",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "productive_minutes",
                table: "prebill_line",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "worked_by_id",
                table: "prebill_line",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "line_facts",
                table: "prebill",
                type: "boolean",
                nullable: false,
                defaultValue: false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "activity_type_id",
                table: "prebill_line");

            migrationBuilder.DropColumn(
                name: "productive_minutes",
                table: "prebill_line");

            migrationBuilder.DropColumn(
                name: "worked_by_id",
                table: "prebill_line");

            migrationBuilder.DropColumn(
                name: "line_facts",
                table: "prebill");
        }
    }
}
