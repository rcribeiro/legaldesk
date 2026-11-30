using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.TimeExpense.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class CutoffExceptions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "cutoff_unlock",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    professional_id = table.Column<Guid>(type: "uuid", nullable: false),
                    from_day = table.Column<DateOnly>(type: "date", nullable: false),
                    to_day = table.Column<DateOnly>(type: "date", nullable: false),
                    valid_until = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    reason = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    created_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ended_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    ended_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    legacy_source = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    legacy_id = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_cutoff_unlock", x => x.id);
                    table.ForeignKey(
                        name: "fk_cutoff_unlock_professional_professional_id",
                        column: x => x.professional_id,
                        principalTable: "professional",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "reclassification_window",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    client_id = table.Column<Guid>(type: "uuid", nullable: true),
                    matter_id = table.Column<Guid>(type: "uuid", nullable: true),
                    professional_id = table.Column<Guid>(type: "uuid", nullable: true),
                    from_day = table.Column<DateOnly>(type: "date", nullable: false),
                    to_day = table.Column<DateOnly>(type: "date", nullable: false),
                    valid_until = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    reason = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    created_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ended_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    ended_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    legacy_source = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    legacy_id = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_reclassification_window", x => x.id);
                    table.ForeignKey(
                        name: "fk_reclassification_window_professional_professional_id",
                        column: x => x.professional_id,
                        principalTable: "professional",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "time_entry_cutoff_use",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    time_entry_id = table.Column<Guid>(type: "uuid", nullable: false),
                    action = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    bypass = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    exception_id = table.Column<Guid>(type: "uuid", nullable: true),
                    permission = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    reason = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    used_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    used_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_time_entry_cutoff_use", x => x.id);
                    table.CheckConstraint("CK_TIME_ENTRY_CUTOFF_USE_BYPASS", "bypass IN ('Unlock', 'ReclassificationWindow', 'Permission')");
                });

            migrationBuilder.CreateTable(
                name: "reclassification_window_user",
                columns: table => new
                {
                    login = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    window_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_reclassification_window_user", x => new { x.window_id, x.login });
                    table.ForeignKey(
                        name: "fk_reclassification_window_user_reclassification_window_window",
                        column: x => x.window_id,
                        principalTable: "reclassification_window",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_cutoff_unlock_legacy_source_legacy_id",
                table: "cutoff_unlock",
                columns: new[] { "legacy_source", "legacy_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_cutoff_unlock_professional_id_until",
                table: "cutoff_unlock",
                columns: new[] { "professional_id", "valid_until" });

            migrationBuilder.CreateIndex(
                name: "ix_reclassification_window_legacy_source_legacy_id",
                table: "reclassification_window",
                columns: new[] { "legacy_source", "legacy_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_reclassification_window_professional_id",
                table: "reclassification_window",
                column: "professional_id");

            migrationBuilder.CreateIndex(
                name: "ix_reclassification_window_until",
                table: "reclassification_window",
                column: "valid_until");

            migrationBuilder.CreateIndex(
                name: "ix_time_entry_cutoff_use_time_entry_id_used_at",
                table: "time_entry_cutoff_use",
                columns: new[] { "time_entry_id", "used_at" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "cutoff_unlock");

            migrationBuilder.DropTable(
                name: "reclassification_window_user");

            migrationBuilder.DropTable(
                name: "time_entry_cutoff_use");

            migrationBuilder.DropTable(
                name: "reclassification_window");
        }
    }
}
