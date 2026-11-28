using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.LegacyArchiveMigrations.Oracle;

/// <inheritdoc />
public partial class Initial : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "LEGACY_ARCHIVE_ROW",
            columns: table => new
            {
                ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                SOURCE_SCHEMA = table.Column<string>(type: "NVARCHAR2(128)", maxLength: 128, nullable: false),
                SOURCE_TABLE = table.Column<string>(type: "NVARCHAR2(128)", maxLength: 128, nullable: false),
                LEGACY_KEY = table.Column<string>(type: "NVARCHAR2(400)", maxLength: 400, nullable: false),
                ROW_DATA = table.Column<string>(type: "CLOB", nullable: false),
                ROW_HASH = table.Column<string>(type: "NVARCHAR2(64)", maxLength: 64, nullable: false),
                RUN_ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                ARCHIVED_AT = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: false),
                DELETED_IN_SOURCE_AT = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_LEGACY_ARCHIVE_ROW", x => x.ID);
                table.CheckConstraint("CK_LEGACY_ARCHIVE_ROW_ROW_DATA", "ROW_DATA IS JSON");
            });

        migrationBuilder.CreateTable(
            name: "LEGACY_ARCHIVE_RUN",
            columns: table => new
            {
                ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                STARTED_AT = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: false),
                FINISHED_AT = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: true),
                SUMMARY = table.Column<string>(type: "CLOB", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_LEGACY_ARCHIVE_RUN", x => x.ID);
                table.CheckConstraint("CK_LEGACY_ARCHIVE_RUN_SUMMARY", "SUMMARY IS JSON");
            });

        migrationBuilder.CreateIndex(
            name: "IX_LEGACY_ARCHIVE_ROW_SOURCE_SCHEMA_SOURCE_TABLE_LEGACY_KEY",
            table: "LEGACY_ARCHIVE_ROW",
            columns: new[] { "SOURCE_SCHEMA", "SOURCE_TABLE", "LEGACY_KEY" },
            unique: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "LEGACY_ARCHIVE_ROW");

        migrationBuilder.DropTable(
            name: "LEGACY_ARCHIVE_RUN");
    }
}
