using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.Billing.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class ArrangementPrebillReviewers : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "billing_arrangement_reviewer",
                columns: table => new
                {
                    arrangement_id = table.Column<Guid>(type: "uuid", nullable: false),
                    professional_id = table.Column<Guid>(type: "uuid", nullable: false),
                    position = table.Column<int>(type: "integer", nullable: false),
                    added_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    added_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    legacy_source = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    legacy_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_billing_arrangement_reviewer", x => new { x.arrangement_id, x.professional_id });
                    table.CheckConstraint("CK_BILLING_ARRANGEMENT_REVIEWER_POSITION", "position BETWEEN 0 AND 9");
                });

            migrationBuilder.CreateIndex(
                name: "ix_billing_arrangement_reviewer_professional_id",
                table: "billing_arrangement_reviewer",
                column: "professional_id");

            // ADR-0051: the arrangement within Billing; the Professional across modules (Time & Expense, registered earlier).
            migrationBuilder.Sql("ALTER TABLE billing_arrangement_reviewer ADD CONSTRAINT fk_billing_arrangement_reviewer_arrangement FOREIGN KEY (arrangement_id) REFERENCES billing_arrangement (id) ON DELETE CASCADE");
            migrationBuilder.Sql("ALTER TABLE billing_arrangement_reviewer ADD CONSTRAINT fk_billing_arrangement_reviewer_professional FOREIGN KEY (professional_id) REFERENCES professional (id) ON DELETE RESTRICT");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "billing_arrangement_reviewer");
        }
    }
}
