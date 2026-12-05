using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.TimeExpense.Infrastructure.Migrations.Oracle;

/// <inheritdoc />
public partial class ActivityTypeProtectedFromTotalEdit : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<bool>(
            name: "PROTECTED_FROM_TOTAL_EDIT",
            table: "ACTIVITY_TYPE",
            type: "NUMBER(1)",
            nullable: false,
            defaultValue: false);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "PROTECTED_FROM_TOTAL_EDIT",
            table: "ACTIVITY_TYPE");
    }
}
