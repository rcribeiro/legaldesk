using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.Legal.Infrastructure.Migrations.Oracle
{
    /// <inheritdoc />
    public partial class ListSortIndexes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateIndex(
                name: "IX_PERSON_NAME",
                table: "PERSON",
                column: "NAME");

            migrationBuilder.CreateIndex(
                name: "IX_MATTER_OPENED_ON",
                table: "MATTER",
                column: "OPENED_ON");

            migrationBuilder.CreateIndex(
                name: "IX_CLIENT_OPENED_ON",
                table: "CLIENT",
                column: "OPENED_ON");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_PERSON_NAME",
                table: "PERSON");

            migrationBuilder.DropIndex(
                name: "IX_MATTER_OPENED_ON",
                table: "MATTER");

            migrationBuilder.DropIndex(
                name: "IX_CLIENT_OPENED_ON",
                table: "CLIENT");
        }
    }
}
