using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.Legal.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class ReferenceLists : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "client_group",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    code = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    name_search = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    name_en = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    name_es = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    active = table.Column<bool>(type: "boolean", nullable: false),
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
                    table.PrimaryKey("pk_client_group", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "office",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    code = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    name_search = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    name_en = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    name_es = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    active = table.Column<bool>(type: "boolean", nullable: false),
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
                    table.PrimaryKey("pk_office", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "practice_area",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    code = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    name_search = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    name_en = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    name_es = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    active = table.Column<bool>(type: "boolean", nullable: false),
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
                    table.PrimaryKey("pk_practice_area", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "practice_group",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    code = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    name_search = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    name_en = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    name_es = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    active = table.Column<bool>(type: "boolean", nullable: false),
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
                    table.PrimaryKey("pk_practice_group", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "practice_subarea",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    practice_area_id = table.Column<Guid>(type: "uuid", nullable: false),
                    code = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    name_search = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    name_en = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    name_es = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    active = table.Column<bool>(type: "boolean", nullable: false),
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
                    table.PrimaryKey("pk_practice_subarea", x => x.id);
                    table.ForeignKey(
                        name: "fk_practice_subarea_practice_area_practice_area_id",
                        column: x => x.practice_area_id,
                        principalTable: "practice_area",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_client_group_code",
                table: "client_group",
                column: "code");

            migrationBuilder.CreateIndex(
                name: "ix_client_group_legacy_source_legacy_id",
                table: "client_group",
                columns: new[] { "legacy_source", "legacy_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_client_group_name_search",
                table: "client_group",
                column: "name_search");

            migrationBuilder.CreateIndex(
                name: "ix_office_code",
                table: "office",
                column: "code");

            migrationBuilder.CreateIndex(
                name: "ix_office_legacy_source_legacy_id",
                table: "office",
                columns: new[] { "legacy_source", "legacy_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_office_name_search",
                table: "office",
                column: "name_search");

            migrationBuilder.CreateIndex(
                name: "ix_practice_area_code",
                table: "practice_area",
                column: "code");

            migrationBuilder.CreateIndex(
                name: "ix_practice_area_legacy_source_legacy_id",
                table: "practice_area",
                columns: new[] { "legacy_source", "legacy_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_practice_area_name_search",
                table: "practice_area",
                column: "name_search");

            migrationBuilder.CreateIndex(
                name: "ix_practice_group_code",
                table: "practice_group",
                column: "code");

            migrationBuilder.CreateIndex(
                name: "ix_practice_group_legacy_source_legacy_id",
                table: "practice_group",
                columns: new[] { "legacy_source", "legacy_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_practice_group_name_search",
                table: "practice_group",
                column: "name_search");

            migrationBuilder.CreateIndex(
                name: "ix_practice_subarea_code",
                table: "practice_subarea",
                column: "code");

            migrationBuilder.CreateIndex(
                name: "ix_practice_subarea_legacy_source_legacy_id",
                table: "practice_subarea",
                columns: new[] { "legacy_source", "legacy_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_practice_subarea_name_search",
                table: "practice_subarea",
                column: "name_search");

            migrationBuilder.CreateIndex(
                name: "ix_practice_subarea_practice_area_id_name_search",
                table: "practice_subarea",
                columns: new[] { "practice_area_id", "name_search" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Time & Expense's foreign keys to these tables (Professional Periods), guarded so either rollback order works.
            migrationBuilder.Sql("ALTER TABLE professional_period DROP CONSTRAINT IF EXISTS fk_professional_period_office");
            migrationBuilder.Sql("ALTER TABLE professional_period DROP CONSTRAINT IF EXISTS fk_professional_period_practice_group");

            migrationBuilder.DropTable(
                name: "client_group");

            migrationBuilder.DropTable(
                name: "office");

            migrationBuilder.DropTable(
                name: "practice_group");

            migrationBuilder.DropTable(
                name: "practice_subarea");

            migrationBuilder.DropTable(
                name: "practice_area");
        }
    }
}
