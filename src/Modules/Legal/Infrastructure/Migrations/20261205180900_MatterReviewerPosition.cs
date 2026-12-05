using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.Legal.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class MatterReviewerPosition : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "position",
                table: "matter_reviewer",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddCheckConstraint(
                name: "CK_MATTER_REVIEWER_POSITION",
                table: "matter_reviewer",
                sql: "position BETWEEN 0 AND 9999");

            // The rows saved before had no order: number them per Matter by when they were added (then by Professional), so every
            // reader gets the same order; a Pre-load rerun puts migrated ones in the legacy order (prebill-review.md §3.2).
            migrationBuilder.Sql("""
                UPDATE matter_reviewer r SET position = n.rn
                FROM (SELECT matter_id, professional_id,
                             ROW_NUMBER() OVER (PARTITION BY matter_id ORDER BY added_at, professional_id) - 1 AS rn
                      FROM matter_reviewer) n
                WHERE r.matter_id = n.matter_id AND r.professional_id = n.professional_id
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_MATTER_REVIEWER_POSITION",
                table: "matter_reviewer");

            migrationBuilder.DropColumn(
                name: "position",
                table: "matter_reviewer");
        }
    }
}
