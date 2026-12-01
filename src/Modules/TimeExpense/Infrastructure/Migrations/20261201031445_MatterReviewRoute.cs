using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.TimeExpense.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class MatterReviewRoute : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "matter_review_route",
                columns: table => new
                {
                    professional_id = table.Column<Guid>(type: "uuid", nullable: false),
                    matter_id = table.Column<Guid>(type: "uuid", nullable: false),
                    role = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    matter_code = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    client_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_matter_review_route", x => new { x.professional_id, x.matter_id, x.role });
                    table.CheckConstraint("CK_MATTER_REVIEW_ROUTE_ROLE", "role IN ('Responsible', 'Reviewer', 'Other')");
                    table.ForeignKey(
                        name: "fk_matter_review_route_professional_professional_id",
                        column: x => x.professional_id,
                        principalTable: "professional",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_matter_review_route_matter_id",
                table: "matter_review_route",
                column: "matter_id");

            migrationBuilder.CreateIndex(
                name: "ix_matter_review_route_professional_id_matter_code_matter_id",
                table: "matter_review_route",
                columns: new[] { "professional_id", "matter_code", "matter_id" });
            // matter_id references Legal's matter: a cross-module foreign key written as SQL (ADR-0031).
            migrationBuilder.Sql("ALTER TABLE matter_review_route ADD CONSTRAINT fk_matter_review_route_matter FOREIGN KEY (matter_id) REFERENCES matter (id) ON DELETE RESTRICT");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "matter_review_route");
        }
    }
}
