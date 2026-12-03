using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.Billing.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class PrebillLineEdits : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_PREBILL_EVENT_KIND",
                table: "prebill_event");

            migrationBuilder.DropColumn(
                name: "override_narrative",
                table: "prebill_line");

            migrationBuilder.RenameColumn(
                name: "override_minutes",
                table: "prebill_line",
                newName: "original_minutes");

            migrationBuilder.RenameColumn(
                name: "override_billed_as_id",
                table: "prebill_line",
                newName: "original_billed_as_id");

            migrationBuilder.RenameColumn(
                name: "override_billable",
                table: "prebill_line",
                newName: "original_billable");

            migrationBuilder.AddColumn<bool>(
                name: "edited",
                table: "prebill_line",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<Guid>(
                name: "original_activity_type_id",
                table: "prebill_line",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "original_day",
                table: "prebill_line",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "original_value",
                table: "prebill_line",
                type: "numeric(24,10)",
                precision: 24,
                scale: 10,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "state",
                table: "prebill_line",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "Billable");

            migrationBuilder.AddCheckConstraint(
                name: "CK_PREBILL_LINE_STATE",
                table: "prebill_line",
                sql: "state IN ('Billable', 'NonBillable')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_PREBILL_EVENT_KIND",
                table: "prebill_event",
                sql: "kind IN ('Generated', 'ValuesChanged', 'Canceled', 'Instruction', 'SectionConcluded', 'SectionReopened', 'SectionReturned', 'ReviewerChanged', 'RolledUp', 'Edited')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_PREBILL_LINE_STATE",
                table: "prebill_line");

            migrationBuilder.DropCheckConstraint(
                name: "CK_PREBILL_EVENT_KIND",
                table: "prebill_event");

            migrationBuilder.DropColumn(
                name: "edited",
                table: "prebill_line");

            migrationBuilder.DropColumn(
                name: "original_activity_type_id",
                table: "prebill_line");

            migrationBuilder.DropColumn(
                name: "original_day",
                table: "prebill_line");

            migrationBuilder.DropColumn(
                name: "original_value",
                table: "prebill_line");

            migrationBuilder.DropColumn(
                name: "state",
                table: "prebill_line");

            migrationBuilder.RenameColumn(
                name: "original_minutes",
                table: "prebill_line",
                newName: "override_minutes");

            migrationBuilder.RenameColumn(
                name: "original_billed_as_id",
                table: "prebill_line",
                newName: "override_billed_as_id");

            migrationBuilder.RenameColumn(
                name: "original_billable",
                table: "prebill_line",
                newName: "override_billable");

            migrationBuilder.AddColumn<string>(
                name: "override_narrative",
                table: "prebill_line",
                type: "character varying(4000)",
                maxLength: 4000,
                nullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "CK_PREBILL_EVENT_KIND",
                table: "prebill_event",
                sql: "kind IN ('Generated', 'ValuesChanged', 'Canceled', 'Instruction', 'SectionConcluded', 'SectionReopened', 'SectionReturned', 'ReviewerChanged', 'RolledUp')");
        }
    }
}
