using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.Legal.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class ListSortIndexes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateIndex(
                name: "ix_person_name",
                table: "person",
                column: "name");

            migrationBuilder.CreateIndex(
                name: "ix_matter_opened_on",
                table: "matter",
                column: "opened_on");

            migrationBuilder.CreateIndex(
                name: "ix_client_opened_on",
                table: "client",
                column: "opened_on");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_person_name",
                table: "person");

            migrationBuilder.DropIndex(
                name: "ix_matter_opened_on",
                table: "matter");

            migrationBuilder.DropIndex(
                name: "ix_client_opened_on",
                table: "client");
        }
    }
}
