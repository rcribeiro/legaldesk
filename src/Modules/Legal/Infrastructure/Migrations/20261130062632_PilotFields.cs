using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.Legal.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class PilotFields : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "office_id",
                table: "matter",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "originating_professional_id",
                table: "matter",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "practice_area_id",
                table: "matter",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "practice_subarea_id",
                table: "matter",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "requesting_professional_id",
                table: "matter",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "responsible_professional_id",
                table: "matter",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "reviewer_professional_id",
                table: "matter",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "client_group_id",
                table: "client",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "responsible_professional_id",
                table: "client",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ix_matter_office_id",
                table: "matter",
                column: "office_id");

            migrationBuilder.CreateIndex(
                name: "ix_matter_originating_professional_id",
                table: "matter",
                column: "originating_professional_id");

            migrationBuilder.CreateIndex(
                name: "ix_matter_practice_area_id",
                table: "matter",
                column: "practice_area_id");

            migrationBuilder.CreateIndex(
                name: "ix_matter_practice_subarea_id",
                table: "matter",
                column: "practice_subarea_id");

            migrationBuilder.CreateIndex(
                name: "ix_matter_requesting_professional_id",
                table: "matter",
                column: "requesting_professional_id");

            migrationBuilder.CreateIndex(
                name: "ix_matter_responsible_professional_id",
                table: "matter",
                column: "responsible_professional_id");

            migrationBuilder.CreateIndex(
                name: "ix_matter_reviewer_professional_id",
                table: "matter",
                column: "reviewer_professional_id");

            migrationBuilder.CreateIndex(
                name: "ix_client_client_group_id",
                table: "client",
                column: "client_group_id");

            migrationBuilder.CreateIndex(
                name: "ix_client_responsible_professional_id",
                table: "client",
                column: "responsible_professional_id");

            migrationBuilder.AddForeignKey(
                name: "fk_client_client_groups_client_group_id",
                table: "client",
                column: "client_group_id",
                principalTable: "client_group",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_matter_offices_office_id",
                table: "matter",
                column: "office_id",
                principalTable: "office",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_matter_practice_areas_practice_area_id",
                table: "matter",
                column: "practice_area_id",
                principalTable: "practice_area",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_matter_practice_subareas_practice_subarea_id",
                table: "matter",
                column: "practice_subarea_id",
                principalTable: "practice_subarea",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Time & Expense's foreign keys on these columns (ADR-0051), guarded so either rollback order works.
            migrationBuilder.Sql("ALTER TABLE client DROP CONSTRAINT IF EXISTS fk_client_responsible_professional");
            migrationBuilder.Sql("ALTER TABLE matter DROP CONSTRAINT IF EXISTS fk_matter_responsible_professional");
            migrationBuilder.Sql("ALTER TABLE matter DROP CONSTRAINT IF EXISTS fk_matter_requesting_professional");
            migrationBuilder.Sql("ALTER TABLE matter DROP CONSTRAINT IF EXISTS fk_matter_originating_professional");
            migrationBuilder.Sql("ALTER TABLE matter DROP CONSTRAINT IF EXISTS fk_matter_reviewer_professional");

            migrationBuilder.DropForeignKey(
                name: "fk_client_client_groups_client_group_id",
                table: "client");

            migrationBuilder.DropForeignKey(
                name: "fk_matter_offices_office_id",
                table: "matter");

            migrationBuilder.DropForeignKey(
                name: "fk_matter_practice_areas_practice_area_id",
                table: "matter");

            migrationBuilder.DropForeignKey(
                name: "fk_matter_practice_subareas_practice_subarea_id",
                table: "matter");

            migrationBuilder.DropIndex(
                name: "ix_matter_office_id",
                table: "matter");

            migrationBuilder.DropIndex(
                name: "ix_matter_originating_professional_id",
                table: "matter");

            migrationBuilder.DropIndex(
                name: "ix_matter_practice_area_id",
                table: "matter");

            migrationBuilder.DropIndex(
                name: "ix_matter_practice_subarea_id",
                table: "matter");

            migrationBuilder.DropIndex(
                name: "ix_matter_requesting_professional_id",
                table: "matter");

            migrationBuilder.DropIndex(
                name: "ix_matter_responsible_professional_id",
                table: "matter");

            migrationBuilder.DropIndex(
                name: "ix_matter_reviewer_professional_id",
                table: "matter");

            migrationBuilder.DropIndex(
                name: "ix_client_client_group_id",
                table: "client");

            migrationBuilder.DropIndex(
                name: "ix_client_responsible_professional_id",
                table: "client");

            migrationBuilder.DropColumn(
                name: "office_id",
                table: "matter");

            migrationBuilder.DropColumn(
                name: "originating_professional_id",
                table: "matter");

            migrationBuilder.DropColumn(
                name: "practice_area_id",
                table: "matter");

            migrationBuilder.DropColumn(
                name: "practice_subarea_id",
                table: "matter");

            migrationBuilder.DropColumn(
                name: "requesting_professional_id",
                table: "matter");

            migrationBuilder.DropColumn(
                name: "responsible_professional_id",
                table: "matter");

            migrationBuilder.DropColumn(
                name: "reviewer_professional_id",
                table: "matter");

            migrationBuilder.DropColumn(
                name: "client_group_id",
                table: "client");

            migrationBuilder.DropColumn(
                name: "responsible_professional_id",
                table: "client");
        }
    }
}
