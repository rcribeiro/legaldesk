using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.Legal.Infrastructure.Migrations.Oracle;

/// <inheritdoc />
public partial class OpenDataIssueCounts : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<int>(
            name: "OPEN_DATA_ISSUES",
            table: "PERSON",
            type: "NUMBER(10)",
            nullable: false,
            defaultValue: 0);

        migrationBuilder.AddColumn<int>(
            name: "OPEN_DATA_ISSUES",
            table: "MATTER",
            type: "NUMBER(10)",
            nullable: false,
            defaultValue: 0);

        migrationBuilder.AddColumn<int>(
            name: "OPEN_DATA_ISSUES",
            table: "CLIENT",
            type: "NUMBER(10)",
            nullable: false,
            defaultValue: 0);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "OPEN_DATA_ISSUES",
            table: "PERSON");

        migrationBuilder.DropColumn(
            name: "OPEN_DATA_ISSUES",
            table: "MATTER");

        migrationBuilder.DropColumn(
            name: "OPEN_DATA_ISSUES",
            table: "CLIENT");
    }
}
