using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.TimeExpense.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class MatterReviewerProfessional : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // ADR-0051, ADR-0053 §3: Legal's matter_reviewer (migration OtherReviewers) references a Professional; its foreign key is
            // added here, since Time & Expense is migrated after Legal, and named apart from matter.reviewer_professional_id's
            // fk_matter_reviewer_professional (Oracle names constraints per schema).
            migrationBuilder.Sql("ALTER TABLE matter_reviewer ADD CONSTRAINT fk_matter_reviewer_row_professional FOREIGN KEY (professional_id) REFERENCES professional (id) ON DELETE RESTRICT");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Guarded: Legal's OtherReviewers rollback may have dropped the table already (either order works).
            migrationBuilder.Sql("ALTER TABLE IF EXISTS matter_reviewer DROP CONSTRAINT IF EXISTS fk_matter_reviewer_row_professional");
        }
    }
}
