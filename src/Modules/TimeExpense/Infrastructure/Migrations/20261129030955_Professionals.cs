using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.TimeExpense.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class Professionals : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "category",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    code = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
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
                    table.PrimaryKey("pk_category", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "professional",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    person_id = table.Column<Guid>(type: "uuid", nullable: false),
                    initials = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    display_name = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    bar_number = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    reviewer = table.Column<bool>(type: "boolean", nullable: false),
                    started_on = table.Column<DateOnly>(type: "date", nullable: false),
                    left_on = table.Column<DateOnly>(type: "date", nullable: true),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    login = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    notes = table.Column<string>(type: "character varying(10000)", maxLength: 10000, nullable: true),
                    custom_fields = table.Column<string>(type: "jsonb", nullable: false),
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
                    table.PrimaryKey("pk_professional", x => x.id);
                    table.CheckConstraint("CK_PROFESSIONAL_STATUS", "status IN ('Active', 'Inactive')");
                });

            migrationBuilder.CreateTable(
                name: "professional_period",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    starts_on = table.Column<DateOnly>(type: "date", nullable: false),
                    category_id = table.Column<Guid>(type: "uuid", nullable: false),
                    partner = table.Column<bool>(type: "boolean", nullable: false),
                    daily_hours = table.Column<decimal>(type: "numeric(4,2)", precision: 4, scale: 2, nullable: false),
                    professional_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_professional_period", x => x.id);
                    table.CheckConstraint("CK_PROFESSIONAL_PERIOD_DAILY_HOURS", "daily_hours BETWEEN 0 AND 24");
                    table.ForeignKey(
                        name: "fk_professional_period_category_category_id",
                        column: x => x.category_id,
                        principalTable: "category",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_professional_period_professional_professional_id",
                        column: x => x.professional_id,
                        principalTable: "professional",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "professional_status_change",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    professional_id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    reason = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    changed_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    changed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_professional_status_change", x => x.id);
                    table.CheckConstraint("CK_PROFESSIONAL_STATUS_CHANGE_KIND", "kind IN ('Deactivated', 'Reactivated')");
                    table.ForeignKey(
                        name: "fk_professional_status_change_professional_professional_id",
                        column: x => x.professional_id,
                        principalTable: "professional",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_category_code",
                table: "category",
                column: "code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_category_legacy_source_legacy_id",
                table: "category",
                columns: new[] { "legacy_source", "legacy_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_professional_initials",
                table: "professional",
                column: "initials",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_professional_legacy_source_legacy_id",
                table: "professional",
                columns: new[] { "legacy_source", "legacy_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_professional_login",
                table: "professional",
                column: "login",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_professional_person_id",
                table: "professional",
                column: "person_id");

            migrationBuilder.CreateIndex(
                name: "ix_professional_period_category_id",
                table: "professional_period",
                column: "category_id");

            migrationBuilder.CreateIndex(
                name: "ix_professional_period_professional_id_starts_on",
                table: "professional_period",
                columns: new[] { "professional_id", "starts_on" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_professional_status_change_professional_id_changed_at",
                table: "professional_status_change",
                columns: new[] { "professional_id", "changed_at" });

            // A Professional is a role of a Person in Legal: a cross-module foreign key (ADR-0031, ADR-0033). Legal is migrated first.
            migrationBuilder.Sql("ALTER TABLE professional ADD CONSTRAINT fk_professional_person FOREIGN KEY (person_id) REFERENCES person (id) ON DELETE RESTRICT");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("ALTER TABLE professional DROP CONSTRAINT fk_professional_person");

            migrationBuilder.DropTable(
                name: "professional_period");

            migrationBuilder.DropTable(
                name: "professional_status_change");

            migrationBuilder.DropTable(
                name: "category");

            migrationBuilder.DropTable(
                name: "professional");
        }
    }
}
