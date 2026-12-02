using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.TimeExpense.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class SharedEntries : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "shared_entry",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    source_entry_id = table.Column<Guid>(type: "uuid", nullable: false),
                    colleague_professional_id = table.Column<Guid>(type: "uuid", nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    sync_time = table.Column<bool>(type: "boolean", nullable: false),
                    sync_narrative = table.Column<bool>(type: "boolean", nullable: false),
                    colleague_entry_id = table.Column<Guid>(type: "uuid", nullable: true),
                    colleague_entry_version = table.Column<int>(type: "integer", nullable: true),
                    offered_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    offered_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    answered_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    answered_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    rejection_note = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    legacy_source = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    legacy_id = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_shared_entry", x => x.id);
                    table.CheckConstraint("CK_SHARED_ENTRY_STATUS", "status IN ('Pending', 'Accepted', 'Rejected', 'Withdrawn')");
                    table.ForeignKey(
                        name: "fk_shared_entry_professional_colleague_professional_id",
                        column: x => x.colleague_professional_id,
                        principalTable: "professional",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_shared_entry_colleague_entry_id",
                table: "shared_entry",
                column: "colleague_entry_id");

            migrationBuilder.CreateIndex(
                name: "ix_shared_entry_colleague_professional_id_status_offered_at_id",
                table: "shared_entry",
                columns: new[] { "colleague_professional_id", "status", "offered_at", "id" });

            migrationBuilder.CreateIndex(
                name: "ix_shared_entry_legacy_source_legacy_id",
                table: "shared_entry",
                columns: new[] { "legacy_source", "legacy_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_shared_entry_source_entry_id_colleague_professional_id",
                table: "shared_entry",
                columns: new[] { "source_entry_id", "colleague_professional_id" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "shared_entry");
        }
    }
}
