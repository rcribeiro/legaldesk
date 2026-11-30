using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Platform.Identity.Infrastructure.Migrations.Oracle;

/// <inheritdoc />
public partial class GrantApproveAnyPermission : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        // ADR-0042 §5, docs/specs/timesheet-policies.md: the built-in Sócio revisor approves anyone's time, if the Tenant still
        // has it. The Administrator has every Permission already; everyone else approves only as a Work Group Leader.
        migrationBuilder.Sql(
            "INSERT INTO PROFILE_PERMISSION (PROFILE_ID, PERMISSION) " +
            "SELECT ID, 'time-entries.approve-any' FROM PROFILE WHERE BUILT_IN_KEY = 'partner' " +
            "AND NOT EXISTS (SELECT 1 FROM PROFILE_PERMISSION pp WHERE pp.PROFILE_ID = PROFILE.ID AND pp.PERMISSION = 'time-entries.approve-any')");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        // Only the grant Up added: grants a Tenant Admin gave other Profiles stay.
        migrationBuilder.Sql("DELETE FROM PROFILE_PERMISSION WHERE PERMISSION = 'time-entries.approve-any' " +
            "AND PROFILE_ID IN (SELECT ID FROM PROFILE WHERE BUILT_IN_KEY = 'partner')");
    }
}
