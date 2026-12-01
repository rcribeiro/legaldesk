using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.TimeExpense.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class Timers : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "timer",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    owner = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    professional_id = table.Column<Guid>(type: "uuid", nullable: false),
                    matter_id = table.Column<Guid>(type: "uuid", nullable: true),
                    activity_type_id = table.Column<Guid>(type: "uuid", nullable: true),
                    narrative = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    note = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    title = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    worked_on = table.Column<DateOnly>(type: "date", nullable: false),
                    elapsed_seconds = table.Column<long>(type: "bigint", nullable: false),
                    running_since = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    running_owner = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    legacy_source = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    legacy_id = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_timer", x => x.id);
                    table.CheckConstraint("CK_TIMER_ELAPSED_SECONDS", "elapsed_seconds BETWEEN 0 AND 86400");
                    table.ForeignKey(
                        name: "fk_timer_activity_type_activity_type_id",
                        column: x => x.activity_type_id,
                        principalTable: "activity_type",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_timer_professional_professional_id",
                        column: x => x.professional_id,
                        principalTable: "professional",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_timer_activity_type_id",
                table: "timer",
                column: "activity_type_id");

            migrationBuilder.CreateIndex(
                name: "ix_timer_legacy_source_legacy_id",
                table: "timer",
                columns: new[] { "legacy_source", "legacy_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_timer_owner",
                table: "timer",
                column: "owner");

            migrationBuilder.CreateIndex(
                name: "ix_timer_professional_id",
                table: "timer",
                column: "professional_id");

            migrationBuilder.CreateIndex(
                name: "ix_timer_running_owner",
                table: "timer",
                column: "running_owner",
                unique: true);

            // Legal's matter, registered earlier (ADR-0031).
            migrationBuilder.Sql("ALTER TABLE timer ADD CONSTRAINT fk_timer_matter FOREIGN KEY (matter_id) REFERENCES matter (id) ON DELETE RESTRICT");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("ALTER TABLE timer DROP CONSTRAINT fk_timer_matter");
            migrationBuilder.DropTable(
                name: "timer");
        }
    }
}
