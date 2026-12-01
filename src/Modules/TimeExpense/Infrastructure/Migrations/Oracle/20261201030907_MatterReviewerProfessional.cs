using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.TimeExpense.Infrastructure.Migrations.Oracle;

/// <inheritdoc />
public partial class MatterReviewerProfessional : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        // ADR-0051, ADR-0053 §3: Legal's matter_reviewer (migration OtherReviewers) references a Professional; its foreign key is
        // added here, since Time & Expense is migrated after Legal.
        migrationBuilder.Sql("ALTER TABLE MATTER_REVIEWER ADD CONSTRAINT FK_MATTER_REVIEWER_ROW_PROFESSIONAL FOREIGN KEY (PROFESSIONAL_ID) REFERENCES PROFESSIONAL (ID)");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        // Guarded: Legal's OtherReviewers rollback may have dropped the table already (either order works).
        migrationBuilder.Sql("BEGIN EXECUTE IMMEDIATE 'ALTER TABLE MATTER_REVIEWER DROP CONSTRAINT FK_MATTER_REVIEWER_ROW_PROFESSIONAL'; EXCEPTION WHEN OTHERS THEN IF SQLCODE NOT IN (-2443, -942) THEN RAISE; END IF; END;");
    }
}
