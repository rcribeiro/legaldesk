using LegalDesk.Platform.Tenancy.Contracts.Lists;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.Legal.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class ListSearchKeys : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "name_search",
                table: "person",
                type: "character varying(255)",
                maxLength: 255,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "trade_name_search",
                table: "person",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "title_search",
                table: "matter",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ix_person_name_search",
                table: "person",
                column: "name_search");

            migrationBuilder.CreateIndex(
                name: "ix_matter_opened_on",
                table: "matter",
                column: "opened_on");

            migrationBuilder.CreateIndex(
                name: "ix_matter_title_search",
                table: "matter",
                column: "title_search");

            migrationBuilder.CreateIndex(
                name: "ix_client_opened_on",
                table: "client",
                column: "opened_on");

            // Search keys of the rows already there (docs/ux/list-parity.md); the application writes them from now on.
            migrationBuilder.Sql(ListText.BackfillSql("person", "name", "name_search", oracle: false));
            migrationBuilder.Sql(ListText.BackfillSql("person", "trade_name", "trade_name_search", oracle: false));
            migrationBuilder.Sql(ListText.BackfillSql("matter", "title", "title_search", oracle: false));
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_person_name_search",
                table: "person");

            migrationBuilder.DropIndex(
                name: "ix_matter_opened_on",
                table: "matter");

            migrationBuilder.DropIndex(
                name: "ix_matter_title_search",
                table: "matter");

            migrationBuilder.DropIndex(
                name: "ix_client_opened_on",
                table: "client");

            migrationBuilder.DropColumn(
                name: "name_search",
                table: "person");

            migrationBuilder.DropColumn(
                name: "trade_name_search",
                table: "person");

            migrationBuilder.DropColumn(
                name: "title_search",
                table: "matter");
        }
    }
}
