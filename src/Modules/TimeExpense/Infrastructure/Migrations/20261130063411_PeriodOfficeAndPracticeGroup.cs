using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.TimeExpense.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class PeriodOfficeAndPracticeGroup : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "office_id",
                table: "professional_period",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "practice_group_id",
                table: "professional_period",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ix_professional_period_office_id",
                table: "professional_period",
                column: "office_id");

            migrationBuilder.CreateIndex(
                name: "ix_professional_period_practice_group_id",
                table: "professional_period",
                column: "practice_group_id");

            // Legal's Reference Lists (ADR-0031): Legal is migrated first, and entries are never deleted.
            migrationBuilder.Sql("ALTER TABLE professional_period ADD CONSTRAINT fk_professional_period_office FOREIGN KEY (office_id) REFERENCES office (id) ON DELETE RESTRICT");
            migrationBuilder.Sql("ALTER TABLE professional_period ADD CONSTRAINT fk_professional_period_practice_group FOREIGN KEY (practice_group_id) REFERENCES practice_group (id) ON DELETE RESTRICT");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Guarded: Legal's ReferenceLists rollback may have dropped them already (either order works).
            migrationBuilder.Sql("ALTER TABLE professional_period DROP CONSTRAINT IF EXISTS fk_professional_period_office");
            migrationBuilder.Sql("ALTER TABLE professional_period DROP CONSTRAINT IF EXISTS fk_professional_period_practice_group");


            migrationBuilder.DropIndex(
                name: "ix_professional_period_office_id",
                table: "professional_period");

            migrationBuilder.DropIndex(
                name: "ix_professional_period_practice_group_id",
                table: "professional_period");

            migrationBuilder.DropColumn(
                name: "office_id",
                table: "professional_period");

            migrationBuilder.DropColumn(
                name: "practice_group_id",
                table: "professional_period");
        }
    }
}
