using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.TimeExpense.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class EbillingCodes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "ebilling_activity",
                table: "time_entry",
                type: "character varying(10)",
                maxLength: 10,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ebilling_code_set",
                table: "time_entry",
                type: "character varying(30)",
                maxLength: 30,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ebilling_phase",
                table: "time_entry",
                type: "character varying(10)",
                maxLength: 10,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ebilling_task",
                table: "time_entry",
                type: "character varying(10)",
                maxLength: 10,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "ebilling_code_set",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    set_key = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    description = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    active = table.Column<bool>(type: "boolean", nullable: false),
                    source = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    source_version = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    notice = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    seed_key = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                    created_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_ebilling_code_set", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "ebilling_code",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    code_set_id = table.Column<Guid>(type: "uuid", nullable: false),
                    code_type = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    code_text = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    phase_id = table.Column<Guid>(type: "uuid", nullable: true),
                    active = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_ebilling_code", x => x.id);
                    table.CheckConstraint("CK_EBILLING_CODE_CODE_TYPE", "code_type IN ('Phase', 'Task', 'Activity', 'Expense')");
                    table.ForeignKey(
                        name: "fk_ebilling_code_ebilling_code_phase_id",
                        column: x => x.phase_id,
                        principalTable: "ebilling_code",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_ebilling_code_ebilling_code_set_code_set_id",
                        column: x => x.code_set_id,
                        principalTable: "ebilling_code_set",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_ebilling_code_code_set_id_code_type_code_text",
                table: "ebilling_code",
                columns: new[] { "code_set_id", "code_type", "code_text" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_ebilling_code_phase_id",
                table: "ebilling_code",
                column: "phase_id");

            migrationBuilder.CreateIndex(
                name: "ix_ebilling_code_set_set_key",
                table: "ebilling_code_set",
                column: "set_key",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ebilling_code");

            migrationBuilder.DropTable(
                name: "ebilling_code_set");

            migrationBuilder.DropColumn(
                name: "ebilling_activity",
                table: "time_entry");

            migrationBuilder.DropColumn(
                name: "ebilling_code_set",
                table: "time_entry");

            migrationBuilder.DropColumn(
                name: "ebilling_phase",
                table: "time_entry");

            migrationBuilder.DropColumn(
                name: "ebilling_task",
                table: "time_entry");
        }
    }
}
