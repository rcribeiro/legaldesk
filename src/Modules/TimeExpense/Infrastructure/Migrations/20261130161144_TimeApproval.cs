using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.TimeExpense.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class TimeApproval : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Time Approval (ADR-0042 §5): every existing entry is Pending; the default makes adding the column a metadata change.
            migrationBuilder.DropCheckConstraint(
                name: "CK_TIME_ENTRY_CUTOFF_USE_BYPASS",
                table: "time_entry_cutoff_use");

            migrationBuilder.AddColumn<string>(
                name: "approval_response",
                table: "time_entry",
                type: "character varying(2000)",
                maxLength: 2000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "approval_status",
                table: "time_entry",
                type: "character varying(10)",
                maxLength: 10,
                nullable: false,
                defaultValue: "Pending");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "approved_at",
                table: "time_entry",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "approved_by",
                table: "time_entry",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "rejected_at",
                table: "time_entry",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "rejected_by",
                table: "time_entry",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "rejection_note",
                table: "time_entry",
                type: "character varying(2000)",
                maxLength: 2000,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "resubmitted_at",
                table: "time_entry",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "rejection_reason",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    name_search = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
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
                    table.PrimaryKey("pk_rejection_reason", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "time_entry_approval_history",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    time_entry_id = table.Column<Guid>(type: "uuid", nullable: false),
                    action = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    status = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    reasons = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    change_text = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    changed_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    changed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_time_entry_approval_history", x => x.id);
                    table.CheckConstraint("CK_TIME_ENTRY_APPROVAL_HISTORY_STATUS", "status IN ('Pending', 'Approved', 'Rejected')");
                });

            migrationBuilder.CreateTable(
                name: "time_entry_rejection_reason",
                columns: table => new
                {
                    time_entry_id = table.Column<Guid>(type: "uuid", nullable: false),
                    rejection_reason_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_time_entry_rejection_reason", x => new { x.time_entry_id, x.rejection_reason_id });
                    table.ForeignKey(
                        name: "fk_time_entry_rejection_reason_rejection_reason_rejection_reas",
                        column: x => x.rejection_reason_id,
                        principalTable: "rejection_reason",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_time_entry_rejection_reason_time_entry_time_entry_id",
                        column: x => x.time_entry_id,
                        principalTable: "time_entry",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.AddCheckConstraint(
                name: "CK_TIME_ENTRY_CUTOFF_USE_BYPASS",
                table: "time_entry_cutoff_use",
                sql: "bypass IN ('Unlock', 'ReclassificationWindow', 'Permission', 'GraceWindow')");

            migrationBuilder.CreateIndex(
                name: "ix_time_entry_approval_status_worked_on_created_at_id",
                table: "time_entry",
                columns: new[] { "approval_status", "worked_on", "created_at", "id" });

            migrationBuilder.AddCheckConstraint(
                name: "CK_TIME_ENTRY_APPROVAL_STATUS",
                table: "time_entry",
                sql: "approval_status IN ('Pending', 'Approved', 'Rejected')");

            migrationBuilder.CreateIndex(
                name: "ix_rejection_reason_legacy_source_legacy_id",
                table: "rejection_reason",
                columns: new[] { "legacy_source", "legacy_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_time_entry_approval_history_time_entry_id_changed_at",
                table: "time_entry_approval_history",
                columns: new[] { "time_entry_id", "changed_at" });

            migrationBuilder.CreateIndex(
                name: "ix_time_entry_rejection_reason_rejection_reason_id",
                table: "time_entry_rejection_reason",
                column: "rejection_reason_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "time_entry_approval_history");

            migrationBuilder.DropTable(
                name: "time_entry_rejection_reason");

            migrationBuilder.DropTable(
                name: "rejection_reason");

            migrationBuilder.DropCheckConstraint(
                name: "CK_TIME_ENTRY_CUTOFF_USE_BYPASS",
                table: "time_entry_cutoff_use");

            migrationBuilder.DropIndex(
                name: "ix_time_entry_approval_status_worked_on_created_at_id",
                table: "time_entry");

            migrationBuilder.DropCheckConstraint(
                name: "CK_TIME_ENTRY_APPROVAL_STATUS",
                table: "time_entry");

            migrationBuilder.DropColumn(
                name: "approval_response",
                table: "time_entry");

            migrationBuilder.DropColumn(
                name: "approval_status",
                table: "time_entry");

            migrationBuilder.DropColumn(
                name: "approved_at",
                table: "time_entry");

            migrationBuilder.DropColumn(
                name: "approved_by",
                table: "time_entry");

            migrationBuilder.DropColumn(
                name: "rejected_at",
                table: "time_entry");

            migrationBuilder.DropColumn(
                name: "rejected_by",
                table: "time_entry");

            migrationBuilder.DropColumn(
                name: "rejection_note",
                table: "time_entry");

            migrationBuilder.DropColumn(
                name: "resubmitted_at",
                table: "time_entry");

            migrationBuilder.AddCheckConstraint(
                name: "CK_TIME_ENTRY_CUTOFF_USE_BYPASS",
                table: "time_entry_cutoff_use",
                sql: "bypass IN ('Unlock', 'ReclassificationWindow', 'Permission')");
        }
    }
}
