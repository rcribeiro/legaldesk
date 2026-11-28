using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.Legal.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class LegacyKeys : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "legacy_id",
                table: "person_address",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "legacy_id",
                table: "person",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "legacy_source",
                table: "person",
                type: "character varying(60)",
                maxLength: 60,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "legacy_id",
                table: "matter",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "legacy_source",
                table: "matter",
                type: "character varying(60)",
                maxLength: 60,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "legacy_id",
                table: "client",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "legacy_source",
                table: "client",
                type: "character varying(60)",
                maxLength: 60,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ix_person_legacy_source_legacy_id",
                table: "person",
                columns: new[] { "legacy_source", "legacy_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_matter_legacy_source_legacy_id",
                table: "matter",
                columns: new[] { "legacy_source", "legacy_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_client_legacy_source_legacy_id",
                table: "client",
                columns: new[] { "legacy_source", "legacy_id" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_person_legacy_source_legacy_id",
                table: "person");

            migrationBuilder.DropIndex(
                name: "ix_matter_legacy_source_legacy_id",
                table: "matter");

            migrationBuilder.DropIndex(
                name: "ix_client_legacy_source_legacy_id",
                table: "client");

            migrationBuilder.DropColumn(
                name: "legacy_id",
                table: "person_address");

            migrationBuilder.DropColumn(
                name: "legacy_id",
                table: "person");

            migrationBuilder.DropColumn(
                name: "legacy_source",
                table: "person");

            migrationBuilder.DropColumn(
                name: "legacy_id",
                table: "matter");

            migrationBuilder.DropColumn(
                name: "legacy_source",
                table: "matter");

            migrationBuilder.DropColumn(
                name: "legacy_id",
                table: "client");

            migrationBuilder.DropColumn(
                name: "legacy_source",
                table: "client");
        }
    }
}
