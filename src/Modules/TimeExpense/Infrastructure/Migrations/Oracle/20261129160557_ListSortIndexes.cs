using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.TimeExpense.Infrastructure.Migrations.Oracle
{
    /// <inheritdoc />
    public partial class ListSortIndexes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateIndex(
                name: "IX_TIME_ENTRY_WORKED_ON_CREATED_AT",
                table: "TIME_ENTRY",
                columns: new[] { "WORKED_ON", "CREATED_AT" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_TIME_ENTRY_WORKED_ON_CREATED_AT",
                table: "TIME_ENTRY");
        }
    }
}
