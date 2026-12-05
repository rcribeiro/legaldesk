using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.Legal.Infrastructure.Migrations.Oracle
{
    /// <inheritdoc />
    public partial class MatterReviewerPosition : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "POSITION",
                table: "MATTER_REVIEWER",
                type: "NUMBER(10)",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddCheckConstraint(
                name: "CK_MATTER_REVIEWER_POSITION",
                table: "MATTER_REVIEWER",
                sql: "POSITION BETWEEN 0 AND 9999");

            // As the PostgreSQL migration: number the rows saved before per Matter by when they were added, then by Professional.
            migrationBuilder.Sql("""
                MERGE INTO MATTER_REVIEWER r
                USING (SELECT MATTER_ID, PROFESSIONAL_ID,
                              ROW_NUMBER() OVER (PARTITION BY MATTER_ID ORDER BY ADDED_AT, PROFESSIONAL_ID) - 1 AS RN
                       FROM MATTER_REVIEWER) n
                ON (r.MATTER_ID = n.MATTER_ID AND r.PROFESSIONAL_ID = n.PROFESSIONAL_ID)
                WHEN MATCHED THEN UPDATE SET r.POSITION = n.RN
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_MATTER_REVIEWER_POSITION",
                table: "MATTER_REVIEWER");

            migrationBuilder.DropColumn(
                name: "POSITION",
                table: "MATTER_REVIEWER");
        }
    }
}
