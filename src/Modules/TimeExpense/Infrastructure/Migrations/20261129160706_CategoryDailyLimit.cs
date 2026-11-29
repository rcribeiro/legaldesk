using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.TimeExpense.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class CategoryDailyLimit : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "daily_limit_minutes",
                table: "category",
                type: "integer",
                nullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "CK_CATEGORY_DAILY_LIMIT_MINUTES",
                table: "category",
                sql: "daily_limit_minutes BETWEEN 1 AND 1440");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_CATEGORY_DAILY_LIMIT_MINUTES",
                table: "category");

            migrationBuilder.DropColumn(
                name: "daily_limit_minutes",
                table: "category");
        }
    }
}
