using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.Billing.Infrastructure.Migrations.Oracle;

/// <inheritdoc />
public partial class PrebillItemStatus : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<int>(
            name: "ITEM_STATUS_DONE",
            table: "PREBILL",
            type: "NUMBER(10)",
            nullable: false,
            defaultValue: 0);

        migrationBuilder.AddColumn<int>(
            name: "ITEM_STATUS_GENERATION",
            table: "PREBILL",
            type: "NUMBER(10)",
            nullable: false,
            defaultValue: 0);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "ITEM_STATUS_DONE",
            table: "PREBILL");

        migrationBuilder.DropColumn(
            name: "ITEM_STATUS_GENERATION",
            table: "PREBILL");
    }
}
