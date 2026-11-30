using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Platform.Exports.Infrastructure.Migrations.Oracle;

/// <inheritdoc />
public partial class ExportsInitial : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "EXPORT",
            columns: table => new
            {
                ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                LIST_KEY = table.Column<string>(type: "NVARCHAR2(60)", maxLength: 60, nullable: false),
                LIST_QUERY = table.Column<string>(type: "NVARCHAR2(2000)", maxLength: 2000, nullable: true),
                FORMAT = table.Column<string>(type: "NVARCHAR2(10)", maxLength: 10, nullable: false),
                EXPORT_MODE = table.Column<string>(type: "NVARCHAR2(20)", maxLength: 20, nullable: false),
                REQUESTED_BY = table.Column<string>(type: "NVARCHAR2(200)", maxLength: 200, nullable: false),
                PROFILE_ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                SIGN_IN_ADMINISTRATOR = table.Column<bool>(type: "NUMBER(1)", nullable: false),
                FULL_TAX_IDS = table.Column<bool>(type: "NUMBER(1)", nullable: false),
                STATE = table.Column<string>(type: "NVARCHAR2(20)", maxLength: 20, nullable: false),
                ROWS_EXPECTED = table.Column<int>(type: "NUMBER(10)", nullable: false),
                ROWS_WRITTEN = table.Column<int>(type: "NUMBER(10)", nullable: false),
                BYTES = table.Column<long>(type: "NUMBER(19)", nullable: false),
                FILE_KEY = table.Column<string>(type: "NVARCHAR2(400)", maxLength: 400, nullable: true),
                FILE_NAME = table.Column<string>(type: "NVARCHAR2(200)", maxLength: 200, nullable: false),
                ERROR_CODE = table.Column<string>(type: "NVARCHAR2(60)", maxLength: 60, nullable: true),
                REQUESTED_AT = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: false),
                STARTED_AT = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: true),
                FINISHED_AT = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: true),
                EXPIRES_AT = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: true),
                CANCELED_BY = table.Column<string>(type: "NVARCHAR2(200)", maxLength: 200, nullable: true),
                JOB_ID = table.Column<Guid>(type: "RAW(16)", nullable: true),
                DOWNLOAD_TOKEN_HASH = table.Column<string>(type: "NVARCHAR2(64)", maxLength: 64, nullable: true),
                DOWNLOAD_TOKEN_EXPIRES_AT = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: true),
                DOWNLOAD_TOKEN_FOR = table.Column<string>(type: "NVARCHAR2(200)", maxLength: 200, nullable: true),
                FILES_CLEARED = table.Column<bool>(type: "NUMBER(1)", nullable: false),
                NOTIFIED_AT = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: true),
                VERSION = table.Column<int>(type: "NUMBER(10)", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_EXPORT", x => x.ID);
                table.CheckConstraint("CK_EXPORT_EXPORT_MODE", "EXPORT_MODE IN ('Inline', 'Background')");
                table.CheckConstraint("CK_EXPORT_STATE", "STATE IN ('Queued', 'Running', 'Ready', 'Failed', 'Canceled', 'Expired')");
            });

        migrationBuilder.CreateTable(
            name: "EXPORT_DOWNLOAD",
            columns: table => new
            {
                ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                EXPORT_ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                DOWNLOADED_BY = table.Column<string>(type: "NVARCHAR2(200)", maxLength: 200, nullable: false),
                DOWNLOADED_AT = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: false),
                VIA = table.Column<string>(type: "NVARCHAR2(20)", maxLength: 20, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_EXPORT_DOWNLOAD", x => x.ID);
                table.CheckConstraint("CK_EXPORT_DOWNLOAD_VIA", "VIA IN ('Api', 'SignedLink')");
                table.ForeignKey(
                    name: "FK_EXPORT_DOWNLOAD_EXPORT_EXPORT_ID",
                    column: x => x.EXPORT_ID,
                    principalTable: "EXPORT",
                    principalColumn: "ID",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_EXPORT_NOTIFIED_AT_FINISHED_AT",
            table: "EXPORT",
            columns: new[] { "NOTIFIED_AT", "FINISHED_AT" });

        migrationBuilder.CreateIndex(
            name: "IX_EXPORT_REQUESTED_AT",
            table: "EXPORT",
            column: "REQUESTED_AT");

        migrationBuilder.CreateIndex(
            name: "IX_EXPORT_REQUESTED_BY_REQUESTED_AT",
            table: "EXPORT",
            columns: new[] { "REQUESTED_BY", "REQUESTED_AT" });

        migrationBuilder.CreateIndex(
            name: "IX_EXPORT_STATE_EXPIRES_AT",
            table: "EXPORT",
            columns: new[] { "STATE", "EXPIRES_AT" });

        migrationBuilder.CreateIndex(
            name: "IX_EXPORT_STATE_FILES_CLEARED",
            table: "EXPORT",
            columns: new[] { "STATE", "FILES_CLEARED" });

        migrationBuilder.CreateIndex(
            name: "IX_EXPORT_DOWNLOAD_EXPORT_ID",
            table: "EXPORT_DOWNLOAD",
            column: "EXPORT_ID");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "EXPORT_DOWNLOAD");

        migrationBuilder.DropTable(
            name: "EXPORT");
    }
}
