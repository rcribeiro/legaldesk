using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.Billing.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class PrebillInstructions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_PREBILL_EVENT_KIND",
                table: "prebill_event");

            migrationBuilder.CreateTable(
                name: "prebill_instruction",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    prebill_id = table.Column<Guid>(type: "uuid", nullable: false),
                    instruction_level = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    section_id = table.Column<Guid>(type: "uuid", nullable: true),
                    matter_id = table.Column<Guid>(type: "uuid", nullable: true),
                    line_id = table.Column<Guid>(type: "uuid", nullable: true),
                    source_id = table.Column<Guid>(type: "uuid", nullable: true),
                    payor_position = table.Column<int>(type: "integer", nullable: true),
                    instruction_text = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: false),
                    text_key = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    request_key = table.Column<string>(type: "character varying(400)", maxLength: 400, nullable: true),
                    created_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    edited_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    edited_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_prebill_instruction", x => x.id);
                    table.CheckConstraint("CK_PREBILL_INSTRUCTION_INSTRUCTION_LEVEL", "instruction_level IN ('Prebill', 'Matter', 'Line', 'Payor', 'Instalment')");
                    table.CheckConstraint("CK_PREBILL_INSTRUCTION_KIND", "kind IN ('Instruction', 'InvoiceText', 'ServicePhrase')");
                    table.ForeignKey(
                        name: "fk_prebill_instruction_prebill_line_line_id",
                        column: x => x.line_id,
                        principalTable: "prebill_line",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_prebill_instruction_prebill_matter_section_id",
                        column: x => x.section_id,
                        principalTable: "prebill_matter",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_prebill_instruction_prebill_prebill_id",
                        column: x => x.prebill_id,
                        principalTable: "prebill",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.AddCheckConstraint(
                name: "CK_PREBILL_EVENT_KIND",
                table: "prebill_event",
                sql: "kind IN ('Generated', 'ValuesChanged', 'Canceled', 'Instruction')");

            migrationBuilder.CreateIndex(
                name: "ix_prebill_instruction_line_id",
                table: "prebill_instruction",
                column: "line_id");

            migrationBuilder.CreateIndex(
                name: "ix_prebill_instruction_prebill_id_created_at_id",
                table: "prebill_instruction",
                columns: new[] { "prebill_id", "created_at", "id" });

            migrationBuilder.CreateIndex(
                name: "ix_prebill_instruction_request_key",
                table: "prebill_instruction",
                column: "request_key",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_prebill_instruction_section_id_created_at_id",
                table: "prebill_instruction",
                columns: new[] { "section_id", "created_at", "id" });

            migrationBuilder.CreateIndex(
                name: "ix_prebill_instruction_text_key",
                table: "prebill_instruction",
                column: "text_key",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "prebill_instruction");

            migrationBuilder.DropCheckConstraint(
                name: "CK_PREBILL_EVENT_KIND",
                table: "prebill_event");

            migrationBuilder.AddCheckConstraint(
                name: "CK_PREBILL_EVENT_KIND",
                table: "prebill_event",
                sql: "kind IN ('Generated', 'ValuesChanged', 'Canceled')");
        }
    }
}
