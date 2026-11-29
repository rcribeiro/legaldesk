using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.TimeExpense.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class TimeEntries : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "activity_type",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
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
                    table.PrimaryKey("pk_activity_type", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "time_entry",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    professional_id = table.Column<Guid>(type: "uuid", nullable: false),
                    billed_as_professional_id = table.Column<Guid>(type: "uuid", nullable: false),
                    matter_id = table.Column<Guid>(type: "uuid", nullable: false),
                    activity_type_id = table.Column<Guid>(type: "uuid", nullable: false),
                    worked_on = table.Column<DateOnly>(type: "date", nullable: false),
                    duration_minutes = table.Column<int>(type: "integer", nullable: false),
                    narrative = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    note = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    billable = table.Column<bool>(type: "boolean", nullable: false),
                    billing_status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    reviewed = table.Column<bool>(type: "boolean", nullable: false),
                    on_pre_bill = table.Column<bool>(type: "boolean", nullable: false),
                    legacy_source = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    legacy_id = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    created_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    open_data_issues = table.Column<int>(type: "integer", nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_time_entry", x => x.id);
                    table.CheckConstraint("CK_TIME_ENTRY_BILLING_STATUS", "billing_status IN ('Unbilled', 'Billed', 'WrittenOff')");
                    table.CheckConstraint("CK_TIME_ENTRY_DURATION_MINUTES", "duration_minutes BETWEEN 0 AND 1440");
                    table.ForeignKey(
                        name: "fk_time_entry_activity_type_activity_type_id",
                        column: x => x.activity_type_id,
                        principalTable: "activity_type",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_time_entry_professional_billed_as_professional_id",
                        column: x => x.billed_as_professional_id,
                        principalTable: "professional",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_time_entry_professional_professional_id",
                        column: x => x.professional_id,
                        principalTable: "professional",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_activity_type_legacy_source_legacy_id",
                table: "activity_type",
                columns: new[] { "legacy_source", "legacy_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_time_entry_activity_type_id",
                table: "time_entry",
                column: "activity_type_id");

            migrationBuilder.CreateIndex(
                name: "ix_time_entry_billed_as_professional_id",
                table: "time_entry",
                column: "billed_as_professional_id");

            migrationBuilder.CreateIndex(
                name: "ix_time_entry_legacy_source_legacy_id",
                table: "time_entry",
                columns: new[] { "legacy_source", "legacy_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_time_entry_matter_id_worked_on",
                table: "time_entry",
                columns: new[] { "matter_id", "worked_on" });

            migrationBuilder.CreateIndex(
                name: "ix_time_entry_professional_id_worked_on",
                table: "time_entry",
                columns: new[] { "professional_id", "worked_on" });

            // A Time Entry is recorded against a Matter in Legal: a cross-module foreign key (ADR-0031). Legal is migrated first.
            migrationBuilder.Sql("ALTER TABLE time_entry ADD CONSTRAINT fk_time_entry_matter FOREIGN KEY (matter_id) REFERENCES matter (id) ON DELETE RESTRICT");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("ALTER TABLE time_entry DROP CONSTRAINT fk_time_entry_matter");

            migrationBuilder.DropTable(
                name: "time_entry");

            migrationBuilder.DropTable(
                name: "activity_type");
        }
    }
}
