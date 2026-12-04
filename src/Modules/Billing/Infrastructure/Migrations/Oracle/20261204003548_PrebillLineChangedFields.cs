using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.Billing.Infrastructure.Migrations.Oracle
{
    /// <inheritdoc />
    public partial class PrebillLineChangedFields : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "EDITED_LINES",
                table: "PREBILL_MATTER",
                type: "NUMBER(10)",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "CHANGED_FIELDS",
                table: "PREBILL_LINE",
                type: "NUMBER(10)",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "ORIGINAL_NARRATIVE_HASH",
                table: "PREBILL_LINE",
                type: "NVARCHAR2(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ORIGINAL_PRODUCTIVE_MINUTES",
                table: "PREBILL_LINE",
                type: "NUMBER(10)",
                nullable: true);

            // Every edited line compared with its originals now (ux-v2 §8), in batches; then each section's edited lines.
            PrebillLineChangedFieldsSql.Up(migrationBuilder, oracle: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "EDITED_LINES",
                table: "PREBILL_MATTER");

            migrationBuilder.DropColumn(
                name: "CHANGED_FIELDS",
                table: "PREBILL_LINE");

            migrationBuilder.DropColumn(
                name: "ORIGINAL_NARRATIVE_HASH",
                table: "PREBILL_LINE");

            migrationBuilder.DropColumn(
                name: "ORIGINAL_PRODUCTIVE_MINUTES",
                table: "PREBILL_LINE");
        }
    }
}
