using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.LegacyArchiveMigrations
{
    /// <inheritdoc />
    public partial class Initial : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "legacy_archive_row",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    source_schema = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    source_table = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    legacy_key = table.Column<string>(type: "character varying(400)", maxLength: 400, nullable: false),
                    row_data = table.Column<string>(type: "jsonb", nullable: false),
                    row_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    run_id = table.Column<Guid>(type: "uuid", nullable: false),
                    archived_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    deleted_in_source_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_legacy_archive_row", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "legacy_archive_run",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    started_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    finished_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    summary = table.Column<string>(type: "jsonb", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_legacy_archive_run", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_legacy_archive_row_source_schema_source_table_legacy_key",
                table: "legacy_archive_row",
                columns: new[] { "source_schema", "source_table", "legacy_key" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "legacy_archive_row");

            migrationBuilder.DropTable(
                name: "legacy_archive_run");
        }
    }
}
