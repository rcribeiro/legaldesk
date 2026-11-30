using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.TimeExpense.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class WorkGroups : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "work_group",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    name_search = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    active = table.Column<bool>(type: "boolean", nullable: false),
                    for_time_entries = table.Column<bool>(type: "boolean", nullable: false),
                    for_expenses = table.Column<bool>(type: "boolean", nullable: false),
                    for_agenda = table.Column<bool>(type: "boolean", nullable: false),
                    for_deadlines = table.Column<bool>(type: "boolean", nullable: false),
                    for_vacation = table.Column<bool>(type: "boolean", nullable: false),
                    for_hr = table.Column<bool>(type: "boolean", nullable: false),
                    for_legal_team = table.Column<bool>(type: "boolean", nullable: false),
                    members_record = table.Column<bool>(type: "boolean", nullable: false),
                    members_change = table.Column<bool>(type: "boolean", nullable: false),
                    members_delete = table.Column<bool>(type: "boolean", nullable: false),
                    leaders_see_leaders = table.Column<bool>(type: "boolean", nullable: false),
                    leaders_record = table.Column<bool>(type: "boolean", nullable: false),
                    leaders_change = table.Column<bool>(type: "boolean", nullable: false),
                    leaders_delete = table.Column<bool>(type: "boolean", nullable: false),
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
                    table.PrimaryKey("pk_work_group", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "work_group_history",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    work_group_id = table.Column<Guid>(type: "uuid", nullable: false),
                    change_text = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    changed_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    changed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_work_group_history", x => x.id);
                    table.ForeignKey(
                        name: "fk_work_group_history_work_group_work_group_id",
                        column: x => x.work_group_id,
                        principalTable: "work_group",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "work_group_member",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    professional_id = table.Column<Guid>(type: "uuid", nullable: false),
                    role = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    joined_on = table.Column<DateOnly>(type: "date", nullable: false),
                    left_on = table.Column<DateOnly>(type: "date", nullable: true),
                    work_group_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_work_group_member", x => x.id);
                    table.CheckConstraint("CK_WORK_GROUP_MEMBER_ROLE", "role IN ('Leader', 'Member')");
                    table.ForeignKey(
                        name: "fk_work_group_member_professional_professional_id",
                        column: x => x.professional_id,
                        principalTable: "professional",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_work_group_member_work_group_work_group_id",
                        column: x => x.work_group_id,
                        principalTable: "work_group",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_work_group_legacy_source_legacy_id",
                table: "work_group",
                columns: new[] { "legacy_source", "legacy_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_work_group_history_work_group_id_changed_at",
                table: "work_group_history",
                columns: new[] { "work_group_id", "changed_at" });

            migrationBuilder.CreateIndex(
                name: "ix_work_group_member_professional_id",
                table: "work_group_member",
                column: "professional_id");

            migrationBuilder.CreateIndex(
                name: "ix_work_group_member_work_group_id",
                table: "work_group_member",
                column: "work_group_id");

            // Integrity only (ADR-0003): a native group's name is unique ignoring case and accents (migrated groups keep LegalDesk 12's
            // duplicates, ADR-0028), and a Professional has at most one current membership per group.
            migrationBuilder.Sql("CREATE UNIQUE INDEX ux_work_group_native_name ON work_group (name_search) WHERE legacy_source IS NULL");
            migrationBuilder.Sql("CREATE UNIQUE INDEX ux_work_group_member_current ON work_group_member (work_group_id, professional_id) WHERE left_on IS NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP INDEX IF EXISTS ux_work_group_native_name");
            migrationBuilder.Sql("DROP INDEX IF EXISTS ux_work_group_member_current");

            migrationBuilder.DropTable(
                name: "work_group_history");

            migrationBuilder.DropTable(
                name: "work_group_member");

            migrationBuilder.DropTable(
                name: "work_group");
        }
    }
}
