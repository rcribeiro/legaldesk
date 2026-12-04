using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.Billing.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class PrebillLineChangedFields : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "edited_lines",
                table: "prebill_matter",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "changed_fields",
                table: "prebill_line",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "original_narrative_hash",
                table: "prebill_line",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "original_productive_minutes",
                table: "prebill_line",
                type: "integer",
                nullable: true);

            // Every edited line compared with its originals now (ux-v2 §8), in batches; then each section's edited lines.
            PrebillLineChangedFieldsSql.Up(migrationBuilder, oracle: false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "edited_lines",
                table: "prebill_matter");

            migrationBuilder.DropColumn(
                name: "changed_fields",
                table: "prebill_line");

            migrationBuilder.DropColumn(
                name: "original_narrative_hash",
                table: "prebill_line");

            migrationBuilder.DropColumn(
                name: "original_productive_minutes",
                table: "prebill_line");
        }
    }
}
