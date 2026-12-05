using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.Billing.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class PrebillReviewerOrigin : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "reviewer_origin",
                table: "prebill_matter",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "None");

            migrationBuilder.AddColumn<int>(
                name: "sections_without_reviewer",
                table: "prebill_batch_unit",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            // Sections generated before ADR-0060 took their flow from the Matter route only: Matter when they have one, else None.
            migrationBuilder.Sql("UPDATE prebill_matter SET reviewer_origin = 'Matter' WHERE reviewer_flow IS NOT NULL");

            migrationBuilder.AddCheckConstraint(
                name: "CK_PREBILL_MATTER_REVIEWER_ORIGIN",
                table: "prebill_matter",
                sql: "reviewer_origin IN ('Matter', 'ParentMatter', 'Arrangement', 'Client', 'FirmDefault', 'None')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_PREBILL_MATTER_REVIEWER_ORIGIN",
                table: "prebill_matter");

            migrationBuilder.DropColumn(
                name: "reviewer_origin",
                table: "prebill_matter");

            migrationBuilder.DropColumn(
                name: "sections_without_reviewer",
                table: "prebill_batch_unit");
        }
    }
}
