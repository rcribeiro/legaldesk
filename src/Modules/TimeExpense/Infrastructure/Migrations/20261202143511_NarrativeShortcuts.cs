using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.TimeExpense.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class NarrativeShortcuts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "narrative_shortcut",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    abbreviation = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    abbreviation_key = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    expansion = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: false),
                    active = table.Column<bool>(type: "boolean", nullable: false),
                    active_key = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    legacy_source = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    legacy_id = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    created_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_narrative_shortcut", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_narrative_shortcut_abbreviation_key_id",
                table: "narrative_shortcut",
                columns: new[] { "abbreviation_key", "id" });

            migrationBuilder.CreateIndex(
                name: "ix_narrative_shortcut_active_key",
                table: "narrative_shortcut",
                column: "active_key",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_narrative_shortcut_legacy_source_legacy_id",
                table: "narrative_shortcut",
                columns: new[] { "legacy_source", "legacy_id" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "narrative_shortcut");
        }
    }
}
