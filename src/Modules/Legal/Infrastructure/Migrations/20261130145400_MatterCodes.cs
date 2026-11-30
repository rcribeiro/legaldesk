using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.Legal.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class MatterCodes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "code",
                table: "matter",
                type: "character varying(120)",
                maxLength: 120,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "code_format",
                table: "matter",
                type: "character varying(40)",
                maxLength: 40,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "code_key",
                table: "matter",
                type: "character varying(120)",
                maxLength: 120,
                nullable: true,
                collation: "C");

            // The codes of the Matters already here, in the default format (set-based); keys two Matters share are set apart
            // for the background rewrite, so the unique index never stops the migration (ADR-0052).
            foreach (var sql in LegalDesk.Modules.Legal.Infrastructure.MatterCodesBackfill.Sql(oracle: false))
            {
                migrationBuilder.Sql(sql);
            }

            migrationBuilder.Sql("ALTER TABLE matter ALTER COLUMN code SET NOT NULL, ALTER COLUMN code_format SET NOT NULL, ALTER COLUMN code_key SET NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_matter_code_format",
                table: "matter",
                column: "code_format");

            migrationBuilder.CreateIndex(
                name: "ix_matter_code_key",
                table: "matter",
                column: "code_key",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_matter_matter_number",
                table: "matter",
                column: "matter_number");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_matter_code_format",
                table: "matter");

            migrationBuilder.DropIndex(
                name: "ix_matter_code_key",
                table: "matter");

            migrationBuilder.DropIndex(
                name: "ix_matter_matter_number",
                table: "matter");

            migrationBuilder.DropColumn(
                name: "code",
                table: "matter");

            migrationBuilder.DropColumn(
                name: "code_format",
                table: "matter");

            migrationBuilder.DropColumn(
                name: "code_key",
                table: "matter");
        }
    }
}
