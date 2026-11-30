using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Platform.Identity.Infrastructure.Migrations.Oracle;

/// <inheritdoc />
public partial class GrantCutoffExceptionPermissions : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        // ADR-0042 §4, §6: Cut-off Unlocks and Reclassification Windows. The Administrator has every Permission already; the
        // built-in Sócio revisor and Faturista get both, if the Tenant still has them (docs/specs/timesheet-policies.md).
        foreach (var permission in new[] { "time-entries.unlock-periods", "time-entries.manage-reclassification" })
        {
            migrationBuilder.Sql(
                $"INSERT INTO PROFILE_PERMISSION (PROFILE_ID, PERMISSION) " +
                $"SELECT ID, '{permission}' FROM PROFILE WHERE BUILT_IN_KEY IN ('partner', 'billing-clerk') " +
                $"AND NOT EXISTS (SELECT 1 FROM PROFILE_PERMISSION pp WHERE pp.PROFILE_ID = PROFILE.ID AND pp.PERMISSION = '{permission}')");
        }

    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        // Only the grants Up added: built-in Profiles. Grants a Tenant Admin gave other Profiles stay.
        migrationBuilder.Sql("DELETE FROM PROFILE_PERMISSION WHERE PERMISSION IN ('time-entries.unlock-periods', 'time-entries.manage-reclassification') " +
            "AND PROFILE_ID IN (SELECT ID FROM PROFILE WHERE BUILT_IN_KEY IN ('partner', 'billing-clerk'))");

    }
}
