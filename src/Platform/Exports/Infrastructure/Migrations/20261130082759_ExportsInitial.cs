using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Platform.Exports.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class ExportsInitial : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "export",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    list_key = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    list_query = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    format = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    export_mode = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    requested_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    profile_id = table.Column<Guid>(type: "uuid", nullable: false),
                    sign_in_administrator = table.Column<bool>(type: "boolean", nullable: false),
                    full_tax_ids = table.Column<bool>(type: "boolean", nullable: false),
                    state = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    rows_expected = table.Column<int>(type: "integer", nullable: false),
                    rows_written = table.Column<int>(type: "integer", nullable: false),
                    bytes = table.Column<long>(type: "bigint", nullable: false),
                    file_key = table.Column<string>(type: "character varying(400)", maxLength: 400, nullable: true),
                    file_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    error_code = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    requested_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    started_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    finished_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    canceled_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    job_id = table.Column<Guid>(type: "uuid", nullable: true),
                    download_token_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    download_token_expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    download_token_for = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    files_cleared = table.Column<bool>(type: "boolean", nullable: false),
                    notified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_export", x => x.id);
                    table.CheckConstraint("CK_EXPORT_EXPORT_MODE", "export_mode IN ('Inline', 'Background')");
                    table.CheckConstraint("CK_EXPORT_STATE", "state IN ('Queued', 'Running', 'Ready', 'Failed', 'Canceled', 'Expired')");
                });

            migrationBuilder.CreateTable(
                name: "export_download",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    export_id = table.Column<Guid>(type: "uuid", nullable: false),
                    downloaded_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    downloaded_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    via = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_export_download", x => x.id);
                    table.CheckConstraint("CK_EXPORT_DOWNLOAD_VIA", "via IN ('Api', 'SignedLink')");
                    table.ForeignKey(
                        name: "fk_export_download_export_export_id",
                        column: x => x.export_id,
                        principalTable: "export",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_export_notified_at_finished_at",
                table: "export",
                columns: new[] { "notified_at", "finished_at" });

            migrationBuilder.CreateIndex(
                name: "ix_export_requested_at",
                table: "export",
                column: "requested_at");

            migrationBuilder.CreateIndex(
                name: "ix_export_requested_by_requested_at",
                table: "export",
                columns: new[] { "requested_by", "requested_at" });

            migrationBuilder.CreateIndex(
                name: "ix_export_state_expires_at",
                table: "export",
                columns: new[] { "state", "expires_at" });

            migrationBuilder.CreateIndex(
                name: "ix_export_state_files_cleared",
                table: "export",
                columns: new[] { "state", "files_cleared" });

            migrationBuilder.CreateIndex(
                name: "ix_export_download_export_id",
                table: "export_download",
                column: "export_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "export_download");

            migrationBuilder.DropTable(
                name: "export");
        }
    }
}
