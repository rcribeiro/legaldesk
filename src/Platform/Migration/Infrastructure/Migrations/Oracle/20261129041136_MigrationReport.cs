using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.LegacyArchiveMigrations.Oracle;

/// <inheritdoc />
public partial class MigrationReport : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "MIGRATION_RUN",
            columns: table => new
            {
                ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                KIND = table.Column<string>(type: "NVARCHAR2(20)", maxLength: 20, nullable: false),
                STARTED_AT = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: false),
                FINISHED_AT = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: true),
                READY = table.Column<bool>(type: "NUMBER(1)", nullable: true),
                SUMMARY = table.Column<string>(type: "CLOB", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_MIGRATION_RUN", x => x.ID);
                table.CheckConstraint("CK_MIGRATION_RUN_SUMMARY", "SUMMARY IS JSON");
            });

        // Runs recorded before the Migration Report (archive counts only) are kept, as kind "archive".
        migrationBuilder.Sql("INSERT INTO MIGRATION_RUN (ID, KIND, STARTED_AT, FINISHED_AT, READY, SUMMARY) SELECT ID, 'archive', STARTED_AT, FINISHED_AT, NULL, TO_CLOB('{\"legacyTables\":') || SUMMARY || TO_CLOB('}') FROM LEGACY_ARCHIVE_RUN");

        migrationBuilder.DropTable(
            name: "LEGACY_ARCHIVE_RUN");

        migrationBuilder.CreateTable(
            name: "MIGRATION_REPORT_ACCEPTANCE",
            columns: table => new
            {
                ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                RUN_ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                ACCEPTED_BY = table.Column<string>(type: "NVARCHAR2(200)", maxLength: 200, nullable: false),
                SIGNER_NAME = table.Column<string>(type: "NVARCHAR2(200)", maxLength: 200, nullable: false),
                SIGNER_ROLE = table.Column<string>(type: "NVARCHAR2(200)", maxLength: 200, nullable: true),
                NOTE = table.Column<string>(type: "NVARCHAR2(2000)", maxLength: 2000, nullable: true),
                ACCEPTED_AT = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_MIGRATION_REPORT_ACCEPTANCE", x => x.ID);
                table.ForeignKey(
                    name: "FK_MIGRATION_REPORT_ACCEPTANCE_MIGRATION_RUN_RUN_ID",
                    column: x => x.RUN_ID,
                    principalTable: "MIGRATION_RUN",
                    principalColumn: "ID",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "IX_MIGRATION_REPORT_ACCEPTANCE_RUN_ID",
            table: "MIGRATION_REPORT_ACCEPTANCE",
            column: "RUN_ID",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_MIGRATION_RUN_STARTED_AT",
            table: "MIGRATION_RUN",
            column: "STARTED_AT");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "LEGACY_ARCHIVE_RUN",
            columns: table => new
            {
                ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                FINISHED_AT = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: true),
                STARTED_AT = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: false),
                SUMMARY = table.Column<string>(type: "CLOB", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_LEGACY_ARCHIVE_RUN", x => x.ID);
                table.CheckConstraint("CK_LEGACY_ARCHIVE_RUN_SUMMARY", "SUMMARY IS JSON");
            });

        migrationBuilder.Sql("INSERT INTO LEGACY_ARCHIVE_RUN (ID, STARTED_AT, FINISHED_AT, SUMMARY) SELECT ID, STARTED_AT, FINISHED_AT, COALESCE(JSON_QUERY(SUMMARY, '$.legacyTables' RETURNING CLOB), TO_CLOB('{}')) FROM MIGRATION_RUN WHERE KIND = 'archive'");

        migrationBuilder.DropTable(
            name: "MIGRATION_REPORT_ACCEPTANCE");

        migrationBuilder.DropTable(
            name: "MIGRATION_RUN");
    }
}
