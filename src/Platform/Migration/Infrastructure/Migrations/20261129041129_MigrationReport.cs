using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.LegacyArchiveMigrations
{
    /// <inheritdoc />
    public partial class MigrationReport : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "migration_run",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    started_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    finished_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ready = table.Column<bool>(type: "boolean", nullable: true),
                    summary = table.Column<string>(type: "jsonb", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_migration_run", x => x.id);
                });

            // Runs recorded before the Migration Report (archive counts only) are kept, as kind "archive".
            migrationBuilder.Sql("INSERT INTO migration_run (id, kind, started_at, finished_at, ready, summary) SELECT id, 'archive', started_at, finished_at, NULL, jsonb_build_object('legacyTables', summary) FROM legacy_archive_run");

            migrationBuilder.DropTable(
                name: "legacy_archive_run");

            migrationBuilder.CreateTable(
                name: "migration_report_acceptance",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    run_id = table.Column<Guid>(type: "uuid", nullable: false),
                    accepted_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    signer_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    signer_role = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    note = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    accepted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_migration_report_acceptance", x => x.id);
                    table.ForeignKey(
                        name: "fk_migration_report_acceptance_migration_run_run_id",
                        column: x => x.run_id,
                        principalTable: "migration_run",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_migration_report_acceptance_run_id",
                table: "migration_report_acceptance",
                column: "run_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_migration_run_started_at",
                table: "migration_run",
                column: "started_at");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "legacy_archive_run",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    finished_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    started_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    summary = table.Column<string>(type: "jsonb", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_legacy_archive_run", x => x.id);
                });

            migrationBuilder.Sql("INSERT INTO legacy_archive_run (id, started_at, finished_at, summary) SELECT id, started_at, finished_at, COALESCE(summary -> 'legacyTables', '{}'::jsonb) FROM migration_run WHERE kind = 'archive'");

            migrationBuilder.DropTable(
                name: "migration_report_acceptance");

            migrationBuilder.DropTable(
                name: "migration_run");
        }
    }
}
