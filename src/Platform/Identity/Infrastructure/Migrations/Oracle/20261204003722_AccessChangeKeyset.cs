using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Platform.Identity.Infrastructure.Migrations.Oracle
{
    /// <inheritdoc />
    public partial class AccessChangeKeyset : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_ACCESS_CHANGE_OCCURRED_AT",
                table: "ACCESS_CHANGE");

            migrationBuilder.CreateIndex(
                name: "IX_ACCESS_CHANGE_OCCURRED_AT_ID",
                table: "ACCESS_CHANGE",
                columns: new[] { "OCCURRED_AT", "ID" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_ACCESS_CHANGE_OCCURRED_AT_ID",
                table: "ACCESS_CHANGE");

            migrationBuilder.CreateIndex(
                name: "IX_ACCESS_CHANGE_OCCURRED_AT",
                table: "ACCESS_CHANGE",
                column: "OCCURRED_AT");
        }
    }
}
