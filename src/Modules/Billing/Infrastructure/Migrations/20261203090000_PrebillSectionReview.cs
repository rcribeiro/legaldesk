using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.Billing.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class PrebillSectionReview : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_PREBILL_EVENT_KIND",
                table: "prebill_event");

            migrationBuilder.DropCheckConstraint(
                name: "CK_PREBILL_STATE",
                table: "prebill");

            migrationBuilder.AlterColumn<string>(
                name: "state",
                table: "prebill",
                type: "character varying(30)",
                maxLength: 30,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(20)",
                oldMaxLength: 20);

            migrationBuilder.AddColumn<int>(
                name: "open_sections",
                table: "prebill_totals",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "restricted_sections",
                table: "prebill_totals",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "concluded_at",
                table: "prebill_matter",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "concluded_by",
                table: "prebill_matter",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "restriction",
                table: "prebill_matter",
                type: "character varying(2000)",
                maxLength: 2000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "return_instruction",
                table: "prebill_matter",
                type: "character varying(2000)",
                maxLength: 2000,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "returned_at",
                table: "prebill_matter",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "returned_by",
                table: "prebill_matter",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "reviewer_flow",
                table: "prebill_matter",
                type: "character varying(1400)",
                maxLength: 1400,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "reviewer_professional_id",
                table: "prebill_matter",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "reviewer_step",
                table: "prebill_matter",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "state",
                table: "prebill_matter",
                type: "character varying(30)",
                maxLength: 30,
                nullable: false,
                defaultValue: "Pending");

            migrationBuilder.CreateTable(
                name: "prebill_reviewer",
                columns: table => new
                {
                    prebill_id = table.Column<Guid>(type: "uuid", nullable: false),
                    matter_position = table.Column<int>(type: "integer", nullable: false),
                    professional_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_prebill_reviewer", x => new { x.prebill_id, x.matter_position, x.professional_id });
                    table.ForeignKey(
                        name: "fk_prebill_reviewer_prebill_prebill_id",
                        column: x => x.prebill_id,
                        principalTable: "prebill",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_prebill_matter_prebill_id_state",
                table: "prebill_matter",
                columns: new[] { "prebill_id", "state" });

            migrationBuilder.CreateIndex(
                name: "ix_prebill_matter_reviewer_professional_id_state_prebill_id",
                table: "prebill_matter",
                columns: new[] { "reviewer_professional_id", "state", "prebill_id" });

            migrationBuilder.AddCheckConstraint(
                name: "CK_PREBILL_MATTER_STATE",
                table: "prebill_matter",
                sql: "state IN ('Pending', 'InReview', 'Returned', 'Concluded', 'ConcludedWithRestrictions')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_PREBILL_EVENT_KIND",
                table: "prebill_event",
                sql: "kind IN ('Generated', 'ValuesChanged', 'Canceled', 'Instruction', 'SectionConcluded', 'SectionReopened', 'SectionReturned', 'ReviewerChanged', 'RolledUp')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_PREBILL_STATE",
                table: "prebill",
                sql: "state IN ('InReview', 'Canceled', 'Reviewed', 'ReviewedWithRestrictions')");

            migrationBuilder.CreateIndex(
                name: "ix_prebill_reviewer_professional_id_prebill_id",
                table: "prebill_reviewer",
                columns: new[] { "professional_id", "prebill_id" });

            // Every Pre-bill's open-section counter and the built-in grants (prebill-review §3.3, §3.13).
            PrebillReviewPermissionsSql.Up(migrationBuilder, oracle: false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            PrebillReviewPermissionsSql.Down(migrationBuilder, oracle: false);

            migrationBuilder.DropTable(
                name: "prebill_reviewer");

            migrationBuilder.DropIndex(
                name: "ix_prebill_matter_prebill_id_state",
                table: "prebill_matter");

            migrationBuilder.DropIndex(
                name: "ix_prebill_matter_reviewer_professional_id_state_prebill_id",
                table: "prebill_matter");

            migrationBuilder.DropCheckConstraint(
                name: "CK_PREBILL_MATTER_STATE",
                table: "prebill_matter");

            migrationBuilder.DropCheckConstraint(
                name: "CK_PREBILL_EVENT_KIND",
                table: "prebill_event");

            migrationBuilder.DropCheckConstraint(
                name: "CK_PREBILL_STATE",
                table: "prebill");

            migrationBuilder.DropColumn(
                name: "open_sections",
                table: "prebill_totals");

            migrationBuilder.DropColumn(
                name: "restricted_sections",
                table: "prebill_totals");

            migrationBuilder.DropColumn(
                name: "concluded_at",
                table: "prebill_matter");

            migrationBuilder.DropColumn(
                name: "concluded_by",
                table: "prebill_matter");

            migrationBuilder.DropColumn(
                name: "restriction",
                table: "prebill_matter");

            migrationBuilder.DropColumn(
                name: "return_instruction",
                table: "prebill_matter");

            migrationBuilder.DropColumn(
                name: "returned_at",
                table: "prebill_matter");

            migrationBuilder.DropColumn(
                name: "returned_by",
                table: "prebill_matter");

            migrationBuilder.DropColumn(
                name: "reviewer_flow",
                table: "prebill_matter");

            migrationBuilder.DropColumn(
                name: "reviewer_professional_id",
                table: "prebill_matter");

            migrationBuilder.DropColumn(
                name: "reviewer_step",
                table: "prebill_matter");

            migrationBuilder.DropColumn(
                name: "state",
                table: "prebill_matter");

            migrationBuilder.AddCheckConstraint(
                name: "CK_PREBILL_EVENT_KIND",
                table: "prebill_event",
                sql: "kind IN ('Generated', 'ValuesChanged', 'Canceled', 'Instruction')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_PREBILL_STATE",
                table: "prebill",
                sql: "state IN ('InReview', 'Canceled')");

            migrationBuilder.AlterColumn<string>(
                name: "state",
                table: "prebill",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(30)",
                oldMaxLength: 30);
        }
    }
}
