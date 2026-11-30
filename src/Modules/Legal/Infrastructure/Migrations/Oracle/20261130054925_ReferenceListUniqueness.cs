using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.Legal.Infrastructure.Migrations.Oracle;

/// <inheritdoc />
public partial class ReferenceListUniqueness : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        // Entries created here have a unique code and name per list (a sub-area's name per Practice Area), ignoring case and accents
        // (the search key); migrated rows keep their legacy duplicates until a Tenant Admin renames them (ADR-0028). Integrity only.
        migrationBuilder.Sql("CREATE UNIQUE INDEX UX_OFFICE_NATIVE_NAME ON OFFICE (CASE WHEN LEGACY_SOURCE IS NULL THEN NAME_SEARCH END)");
        migrationBuilder.Sql("CREATE UNIQUE INDEX UX_OFFICE_NATIVE_CODE ON OFFICE (CASE WHEN LEGACY_SOURCE IS NULL THEN UPPER(CODE) END)");
        migrationBuilder.Sql("CREATE UNIQUE INDEX UX_PRACTICE_AREA_NATIVE_NAME ON PRACTICE_AREA (CASE WHEN LEGACY_SOURCE IS NULL THEN NAME_SEARCH END)");
        migrationBuilder.Sql("CREATE UNIQUE INDEX UX_PRACTICE_AREA_NATIVE_CODE ON PRACTICE_AREA (CASE WHEN LEGACY_SOURCE IS NULL THEN UPPER(CODE) END)");
        migrationBuilder.Sql("CREATE UNIQUE INDEX UX_PRACTICE_GROUP_NATIVE_NAME ON PRACTICE_GROUP (CASE WHEN LEGACY_SOURCE IS NULL THEN NAME_SEARCH END)");
        migrationBuilder.Sql("CREATE UNIQUE INDEX UX_PRACTICE_GROUP_NATIVE_CODE ON PRACTICE_GROUP (CASE WHEN LEGACY_SOURCE IS NULL THEN UPPER(CODE) END)");
        migrationBuilder.Sql("CREATE UNIQUE INDEX UX_CLIENT_GROUP_NATIVE_NAME ON CLIENT_GROUP (CASE WHEN LEGACY_SOURCE IS NULL THEN NAME_SEARCH END)");
        migrationBuilder.Sql("CREATE UNIQUE INDEX UX_CLIENT_GROUP_NATIVE_CODE ON CLIENT_GROUP (CASE WHEN LEGACY_SOURCE IS NULL THEN UPPER(CODE) END)");
        migrationBuilder.Sql("CREATE UNIQUE INDEX UX_PRACTICE_SUBAREA_NATIVE_NAME ON PRACTICE_SUBAREA (CASE WHEN LEGACY_SOURCE IS NULL THEN PRACTICE_AREA_ID END, CASE WHEN LEGACY_SOURCE IS NULL THEN NAME_SEARCH END)");
        migrationBuilder.Sql("CREATE UNIQUE INDEX UX_PRACTICE_SUBAREA_NATIVE_CODE ON PRACTICE_SUBAREA (CASE WHEN LEGACY_SOURCE IS NULL THEN UPPER(CODE) END)");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("DROP INDEX UX_OFFICE_NATIVE_NAME");
        migrationBuilder.Sql("DROP INDEX UX_OFFICE_NATIVE_CODE");
        migrationBuilder.Sql("DROP INDEX UX_PRACTICE_AREA_NATIVE_NAME");
        migrationBuilder.Sql("DROP INDEX UX_PRACTICE_AREA_NATIVE_CODE");
        migrationBuilder.Sql("DROP INDEX UX_PRACTICE_GROUP_NATIVE_NAME");
        migrationBuilder.Sql("DROP INDEX UX_PRACTICE_GROUP_NATIVE_CODE");
        migrationBuilder.Sql("DROP INDEX UX_CLIENT_GROUP_NATIVE_NAME");
        migrationBuilder.Sql("DROP INDEX UX_CLIENT_GROUP_NATIVE_CODE");
        migrationBuilder.Sql("DROP INDEX UX_PRACTICE_SUBAREA_NATIVE_NAME");
        migrationBuilder.Sql("DROP INDEX UX_PRACTICE_SUBAREA_NATIVE_CODE");
    }
}
