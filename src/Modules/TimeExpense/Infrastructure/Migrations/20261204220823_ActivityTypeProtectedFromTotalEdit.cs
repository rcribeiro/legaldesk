using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.TimeExpense.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class ActivityTypeProtectedFromTotalEdit : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "protected_from_total_edit",
                table: "activity_type",
                type: "boolean",
                nullable: false,
                defaultValue: false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "protected_from_total_edit",
                table: "activity_type");
        }
    }
}
