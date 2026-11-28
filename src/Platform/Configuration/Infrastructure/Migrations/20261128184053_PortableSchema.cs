using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Platform.Configuration.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class PortableSchema : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_configuration_version_number",
                table: "configuration_version");

            migrationBuilder.DropIndex(
                name: "ux_configuration_version_current",
                table: "configuration_version");

            migrationBuilder.RenameColumn(
                name: "number",
                table: "configuration_version",
                newName: "version_number");

            migrationBuilder.RenameColumn(
                name: "comment",
                table: "configuration_version",
                newName: "publish_comment");

            migrationBuilder.AddColumn<string>(
                name: "current_slot",
                table: "configuration_version",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            // Existing current versions take their slot before the unique index exists.
            migrationBuilder.Sql("UPDATE configuration_version SET current_slot = lower(status) WHERE status IN ('Draft', 'Published')");

            migrationBuilder.CreateIndex(
                name: "ix_configuration_version_current_slot",
                table: "configuration_version",
                column: "current_slot",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_configuration_version_version_number",
                table: "configuration_version",
                column: "version_number",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_configuration_version_current_slot",
                table: "configuration_version");

            migrationBuilder.DropIndex(
                name: "ix_configuration_version_version_number",
                table: "configuration_version");

            migrationBuilder.DropColumn(
                name: "current_slot",
                table: "configuration_version");

            migrationBuilder.RenameColumn(
                name: "version_number",
                table: "configuration_version",
                newName: "number");

            migrationBuilder.RenameColumn(
                name: "publish_comment",
                table: "configuration_version",
                newName: "comment");

            migrationBuilder.CreateIndex(
                name: "ix_configuration_version_number",
                table: "configuration_version",
                column: "number",
                unique: true,
                filter: "number IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ux_configuration_version_current",
                table: "configuration_version",
                column: "status",
                unique: true,
                filter: "status IN ('Draft', 'Published')");
        }
    }
}
