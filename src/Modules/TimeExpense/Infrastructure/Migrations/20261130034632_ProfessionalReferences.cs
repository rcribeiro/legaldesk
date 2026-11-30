using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.TimeExpense.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class ProfessionalReferences : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // ADR-0051: Legal's columns that reference a Professional (Legal's migration PilotFields) get their foreign keys here,
            // since Time & Expense is migrated after Legal. Professionals are never deleted, so the restriction never blocks.
            migrationBuilder.Sql("ALTER TABLE client ADD CONSTRAINT fk_client_responsible_professional FOREIGN KEY (responsible_professional_id) REFERENCES professional (id) ON DELETE RESTRICT");
            migrationBuilder.Sql("ALTER TABLE matter ADD CONSTRAINT fk_matter_responsible_professional FOREIGN KEY (responsible_professional_id) REFERENCES professional (id) ON DELETE RESTRICT");
            migrationBuilder.Sql("ALTER TABLE matter ADD CONSTRAINT fk_matter_requesting_professional FOREIGN KEY (requesting_professional_id) REFERENCES professional (id) ON DELETE RESTRICT");
            migrationBuilder.Sql("ALTER TABLE matter ADD CONSTRAINT fk_matter_originating_professional FOREIGN KEY (originating_professional_id) REFERENCES professional (id) ON DELETE RESTRICT");
            migrationBuilder.Sql("ALTER TABLE matter ADD CONSTRAINT fk_matter_reviewer_professional FOREIGN KEY (reviewer_professional_id) REFERENCES professional (id) ON DELETE RESTRICT");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Guarded: Legal's PilotFields rollback may have dropped them already (either order works).
            migrationBuilder.Sql("ALTER TABLE client DROP CONSTRAINT IF EXISTS fk_client_responsible_professional");
            migrationBuilder.Sql("ALTER TABLE matter DROP CONSTRAINT IF EXISTS fk_matter_responsible_professional");
            migrationBuilder.Sql("ALTER TABLE matter DROP CONSTRAINT IF EXISTS fk_matter_requesting_professional");
            migrationBuilder.Sql("ALTER TABLE matter DROP CONSTRAINT IF EXISTS fk_matter_originating_professional");
            migrationBuilder.Sql("ALTER TABLE matter DROP CONSTRAINT IF EXISTS fk_matter_reviewer_professional");

        }
    }
}
