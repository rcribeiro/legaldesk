using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.TimeExpense.Infrastructure.Migrations.Oracle;

/// <inheritdoc />
public partial class ProfessionalPeriodCorrection : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropCheckConstraint(
            name: "CK_PROFESSIONAL_STATUS_CHANGE_KIND",
            table: "PROFESSIONAL_STATUS_CHANGE");

        migrationBuilder.AddCheckConstraint(
            name: "CK_PROFESSIONAL_STATUS_CHANGE_KIND",
            table: "PROFESSIONAL_STATUS_CHANGE",
            sql: "KIND IN ('Deactivated', 'Reactivated', 'PeriodCorrected')");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropCheckConstraint(
            name: "CK_PROFESSIONAL_STATUS_CHANGE_KIND",
            table: "PROFESSIONAL_STATUS_CHANGE");

        migrationBuilder.AddCheckConstraint(
            name: "CK_PROFESSIONAL_STATUS_CHANGE_KIND",
            table: "PROFESSIONAL_STATUS_CHANGE",
            sql: "KIND IN ('Deactivated', 'Reactivated')");
    }
}
