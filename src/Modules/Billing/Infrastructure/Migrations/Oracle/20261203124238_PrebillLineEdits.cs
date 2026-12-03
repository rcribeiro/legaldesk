using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.Billing.Infrastructure.Migrations.Oracle;

/// <inheritdoc />
public partial class PrebillLineEdits : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropCheckConstraint(
            name: "CK_PREBILL_EVENT_KIND",
            table: "PREBILL_EVENT");

        migrationBuilder.DropColumn(
            name: "OVERRIDE_NARRATIVE",
            table: "PREBILL_LINE");

        migrationBuilder.RenameColumn(
            name: "OVERRIDE_MINUTES",
            table: "PREBILL_LINE",
            newName: "ORIGINAL_MINUTES");

        migrationBuilder.RenameColumn(
            name: "OVERRIDE_BILLED_AS_ID",
            table: "PREBILL_LINE",
            newName: "ORIGINAL_BILLED_AS_ID");

        migrationBuilder.RenameColumn(
            name: "OVERRIDE_BILLABLE",
            table: "PREBILL_LINE",
            newName: "ORIGINAL_BILLABLE");

        migrationBuilder.AddColumn<bool>(
            name: "EDITED",
            table: "PREBILL_LINE",
            type: "NUMBER(1)",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AddColumn<Guid>(
            name: "ORIGINAL_ACTIVITY_TYPE_ID",
            table: "PREBILL_LINE",
            type: "RAW(16)",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "ORIGINAL_DAY",
            table: "PREBILL_LINE",
            type: "NVARCHAR2(10)",
            nullable: true);

        migrationBuilder.AddColumn<decimal>(
            name: "ORIGINAL_VALUE",
            table: "PREBILL_LINE",
            type: "DECIMAL(24,10)",
            precision: 24,
            scale: 10,
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "STATE",
            table: "PREBILL_LINE",
            type: "NVARCHAR2(20)",
            maxLength: 20,
            nullable: false,
            defaultValue: "Billable");

        migrationBuilder.AddCheckConstraint(
            name: "CK_PREBILL_LINE_STATE",
            table: "PREBILL_LINE",
            sql: "STATE IN ('Billable', 'NonBillable')");

        migrationBuilder.AddCheckConstraint(
            name: "CK_PREBILL_EVENT_KIND",
            table: "PREBILL_EVENT",
            sql: "KIND IN ('Generated', 'ValuesChanged', 'Canceled', 'Instruction', 'SectionConcluded', 'SectionReopened', 'SectionReturned', 'ReviewerChanged', 'RolledUp', 'Edited')");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropCheckConstraint(
            name: "CK_PREBILL_LINE_STATE",
            table: "PREBILL_LINE");

        migrationBuilder.DropCheckConstraint(
            name: "CK_PREBILL_EVENT_KIND",
            table: "PREBILL_EVENT");

        migrationBuilder.DropColumn(
            name: "EDITED",
            table: "PREBILL_LINE");

        migrationBuilder.DropColumn(
            name: "ORIGINAL_ACTIVITY_TYPE_ID",
            table: "PREBILL_LINE");

        migrationBuilder.DropColumn(
            name: "ORIGINAL_DAY",
            table: "PREBILL_LINE");

        migrationBuilder.DropColumn(
            name: "ORIGINAL_VALUE",
            table: "PREBILL_LINE");

        migrationBuilder.DropColumn(
            name: "STATE",
            table: "PREBILL_LINE");

        migrationBuilder.RenameColumn(
            name: "ORIGINAL_MINUTES",
            table: "PREBILL_LINE",
            newName: "OVERRIDE_MINUTES");

        migrationBuilder.RenameColumn(
            name: "ORIGINAL_BILLED_AS_ID",
            table: "PREBILL_LINE",
            newName: "OVERRIDE_BILLED_AS_ID");

        migrationBuilder.RenameColumn(
            name: "ORIGINAL_BILLABLE",
            table: "PREBILL_LINE",
            newName: "OVERRIDE_BILLABLE");

        migrationBuilder.AddColumn<string>(
            name: "OVERRIDE_NARRATIVE",
            table: "PREBILL_LINE",
            type: "NCLOB",
            maxLength: 4000,
            nullable: true);

        migrationBuilder.AddCheckConstraint(
            name: "CK_PREBILL_EVENT_KIND",
            table: "PREBILL_EVENT",
            sql: "KIND IN ('Generated', 'ValuesChanged', 'Canceled', 'Instruction', 'SectionConcluded', 'SectionReopened', 'SectionReturned', 'ReviewerChanged', 'RolledUp')");
    }
}
