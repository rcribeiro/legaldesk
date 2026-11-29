using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.TimeExpense.Infrastructure.Migrations.Oracle
{
    /// <inheritdoc />
    public partial class CategoryDailyLimit : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "DAILY_LIMIT_MINUTES",
                table: "CATEGORY",
                type: "NUMBER(10)",
                nullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "CK_CATEGORY_DAILY_LIMIT_MINUTES",
                table: "CATEGORY",
                sql: "DAILY_LIMIT_MINUTES BETWEEN 1 AND 1440");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_CATEGORY_DAILY_LIMIT_MINUTES",
                table: "CATEGORY");

            migrationBuilder.DropColumn(
                name: "DAILY_LIMIT_MINUTES",
                table: "CATEGORY");
        }
    }
}
