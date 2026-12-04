using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Platform.Identity.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AccessChangeKeyset : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_access_change_occurred_at",
                table: "access_change");

            migrationBuilder.CreateIndex(
                name: "ix_access_change_occurred_at_id",
                table: "access_change",
                columns: new[] { "occurred_at", "id" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_access_change_occurred_at_id",
                table: "access_change");

            migrationBuilder.CreateIndex(
                name: "ix_access_change_occurred_at",
                table: "access_change",
                column: "occurred_at");
        }
    }
}
