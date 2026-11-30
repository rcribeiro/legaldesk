using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Platform.Identity.Infrastructure.Migrations
{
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
                    $"INSERT INTO profile_permission (profile_id, permission) " +
                    $"SELECT id, '{permission}' FROM profile WHERE built_in_key IN ('partner', 'billing-clerk') " +
                    $"AND NOT EXISTS (SELECT 1 FROM profile_permission pp WHERE pp.profile_id = profile.id AND pp.permission = '{permission}')");
            }

        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Only the grants Up added: built-in Profiles. Grants a Tenant Admin gave other Profiles stay.
            migrationBuilder.Sql("DELETE FROM profile_permission WHERE permission IN ('time-entries.unlock-periods', 'time-entries.manage-reclassification') " +
                "AND profile_id IN (SELECT id FROM profile WHERE built_in_key IN ('partner', 'billing-clerk'))");

        }
    }
}
