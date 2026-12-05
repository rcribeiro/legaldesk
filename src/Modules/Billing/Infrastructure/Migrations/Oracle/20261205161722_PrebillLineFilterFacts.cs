using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.Billing.Infrastructure.Migrations.Oracle;

/// <inheritdoc />
public partial class PrebillLineFilterFacts : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<Guid>(
            name: "ACTIVITY_TYPE_ID",
            table: "PREBILL_LINE",
            type: "RAW(16)",
            nullable: true);

        migrationBuilder.AddColumn<int>(
            name: "PRODUCTIVE_MINUTES",
            table: "PREBILL_LINE",
            type: "NUMBER(10)",
            nullable: true);

        migrationBuilder.AddColumn<Guid>(
            name: "WORKED_BY_ID",
            table: "PREBILL_LINE",
            type: "RAW(16)",
            nullable: true);

        migrationBuilder.AddColumn<bool>(
            name: "LINE_FACTS",
            table: "PREBILL",
            type: "NUMBER(1)",
            nullable: false,
            defaultValue: false);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "ACTIVITY_TYPE_ID",
            table: "PREBILL_LINE");

        migrationBuilder.DropColumn(
            name: "PRODUCTIVE_MINUTES",
            table: "PREBILL_LINE");

        migrationBuilder.DropColumn(
            name: "WORKED_BY_ID",
            table: "PREBILL_LINE");

        migrationBuilder.DropColumn(
            name: "LINE_FACTS",
            table: "PREBILL");
    }
}
