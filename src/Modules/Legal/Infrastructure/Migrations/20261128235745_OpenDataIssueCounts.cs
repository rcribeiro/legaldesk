using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.Legal.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class OpenDataIssueCounts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "open_data_issues",
                table: "person",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "open_data_issues",
                table: "matter",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "open_data_issues",
                table: "client",
                type: "integer",
                nullable: false,
                defaultValue: 0);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "open_data_issues",
                table: "person");

            migrationBuilder.DropColumn(
                name: "open_data_issues",
                table: "matter");

            migrationBuilder.DropColumn(
                name: "open_data_issues",
                table: "client");
        }
    }
}
