using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.Legal.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class ReferenceListUniqueness : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Entries created here have a unique code and name per list (a sub-area's name per Practice Area), ignoring case and accents
            // (the search key); migrated rows keep their legacy duplicates until a Tenant Admin renames them (ADR-0028). Integrity only.
            migrationBuilder.Sql("CREATE UNIQUE INDEX ux_office_native_name ON office (name_search) WHERE legacy_source IS NULL");
            migrationBuilder.Sql("CREATE UNIQUE INDEX ux_office_native_code ON office (UPPER(code)) WHERE legacy_source IS NULL AND code IS NOT NULL");
            migrationBuilder.Sql("CREATE UNIQUE INDEX ux_practice_area_native_name ON practice_area (name_search) WHERE legacy_source IS NULL");
            migrationBuilder.Sql("CREATE UNIQUE INDEX ux_practice_area_native_code ON practice_area (UPPER(code)) WHERE legacy_source IS NULL AND code IS NOT NULL");
            migrationBuilder.Sql("CREATE UNIQUE INDEX ux_practice_group_native_name ON practice_group (name_search) WHERE legacy_source IS NULL");
            migrationBuilder.Sql("CREATE UNIQUE INDEX ux_practice_group_native_code ON practice_group (UPPER(code)) WHERE legacy_source IS NULL AND code IS NOT NULL");
            migrationBuilder.Sql("CREATE UNIQUE INDEX ux_client_group_native_name ON client_group (name_search) WHERE legacy_source IS NULL");
            migrationBuilder.Sql("CREATE UNIQUE INDEX ux_client_group_native_code ON client_group (UPPER(code)) WHERE legacy_source IS NULL AND code IS NOT NULL");
            migrationBuilder.Sql("CREATE UNIQUE INDEX ux_practice_subarea_native_name ON practice_subarea (practice_area_id, name_search) WHERE legacy_source IS NULL");
            migrationBuilder.Sql("CREATE UNIQUE INDEX ux_practice_subarea_native_code ON practice_subarea (UPPER(code)) WHERE legacy_source IS NULL AND code IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP INDEX IF EXISTS ux_office_native_name");
            migrationBuilder.Sql("DROP INDEX IF EXISTS ux_office_native_code");
            migrationBuilder.Sql("DROP INDEX IF EXISTS ux_practice_area_native_name");
            migrationBuilder.Sql("DROP INDEX IF EXISTS ux_practice_area_native_code");
            migrationBuilder.Sql("DROP INDEX IF EXISTS ux_practice_group_native_name");
            migrationBuilder.Sql("DROP INDEX IF EXISTS ux_practice_group_native_code");
            migrationBuilder.Sql("DROP INDEX IF EXISTS ux_client_group_native_name");
            migrationBuilder.Sql("DROP INDEX IF EXISTS ux_client_group_native_code");
            migrationBuilder.Sql("DROP INDEX IF EXISTS ux_practice_subarea_native_name");
            migrationBuilder.Sql("DROP INDEX IF EXISTS ux_practice_subarea_native_code");
        }
    }
}
