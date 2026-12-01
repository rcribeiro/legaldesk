using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.TimeExpense.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class ScheduledVacations : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "scheduled_vacation_id",
                table: "time_entry",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "scheduled_vacation",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    professional_id = table.Column<Guid>(type: "uuid", nullable: false),
                    from_day = table.Column<DateOnly>(type: "date", nullable: false),
                    to_day = table.Column<DateOnly>(type: "date", nullable: false),
                    daily_minutes = table.Column<int>(type: "integer", nullable: true),
                    matter_id = table.Column<Guid>(type: "uuid", nullable: false),
                    activity_type_id = table.Column<Guid>(type: "uuid", nullable: false),
                    narrative = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: false),
                    note = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    canceled = table.Column<bool>(type: "boolean", nullable: false),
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
                    table.PrimaryKey("pk_scheduled_vacation", x => x.id);
                    table.CheckConstraint("CK_SCHEDULED_VACATION_DAILY_MINUTES", "daily_minutes BETWEEN 1 AND 1440");
                    table.ForeignKey(
                        name: "fk_scheduled_vacation_activity_type_activity_type_id",
                        column: x => x.activity_type_id,
                        principalTable: "activity_type",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_scheduled_vacation_professional_professional_id",
                        column: x => x.professional_id,
                        principalTable: "professional",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "scheduled_vacation_day",
                columns: table => new
                {
                    vacation_id = table.Column<Guid>(type: "uuid", nullable: false),
                    made_on = table.Column<DateOnly>(type: "date", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_scheduled_vacation_day", x => new { x.vacation_id, x.made_on });
                    table.ForeignKey(
                        name: "fk_scheduled_vacation_day_scheduled_vacation_vacation_id",
                        column: x => x.vacation_id,
                        principalTable: "scheduled_vacation",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_time_entry_scheduled_vacation_id",
                table: "time_entry",
                column: "scheduled_vacation_id");

            migrationBuilder.CreateIndex(
                name: "ix_scheduled_vacation_activity_type_id",
                table: "scheduled_vacation",
                column: "activity_type_id");

            migrationBuilder.CreateIndex(
                name: "ix_scheduled_vacation_legacy_source_legacy_id",
                table: "scheduled_vacation",
                columns: new[] { "legacy_source", "legacy_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_scheduled_vacation_professional_id_from_day",
                table: "scheduled_vacation",
                columns: new[] { "professional_id", "from_day" });

            // Legal's matter, registered earlier (ADR-0031).
            migrationBuilder.Sql("ALTER TABLE scheduled_vacation ADD CONSTRAINT fk_scheduled_vacation_matter FOREIGN KEY (matter_id) REFERENCES matter (id) ON DELETE RESTRICT");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("ALTER TABLE scheduled_vacation DROP CONSTRAINT fk_scheduled_vacation_matter");

            migrationBuilder.DropTable(
                name: "scheduled_vacation_day");

            migrationBuilder.DropTable(
                name: "scheduled_vacation");

            migrationBuilder.DropIndex(
                name: "ix_time_entry_scheduled_vacation_id",
                table: "time_entry");

            migrationBuilder.DropColumn(
                name: "scheduled_vacation_id",
                table: "time_entry");
        }
    }
}
