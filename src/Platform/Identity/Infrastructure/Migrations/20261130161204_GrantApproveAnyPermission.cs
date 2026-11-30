using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Platform.Identity.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class GrantApproveAnyPermission : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // ADR-0042 §5, docs/specs/timesheet-policies.md: the built-in Sócio revisor approves anyone's time, if the Tenant still
            // has it. The Administrator has every Permission already; everyone else approves only as a Work Group Leader.
            migrationBuilder.Sql(
                "INSERT INTO profile_permission (profile_id, permission) " +
                "SELECT id, 'time-entries.approve-any' FROM profile WHERE built_in_key = 'partner' " +
                "AND NOT EXISTS (SELECT 1 FROM profile_permission pp WHERE pp.profile_id = profile.id AND pp.permission = 'time-entries.approve-any')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Only the grant Up added: grants a Tenant Admin gave other Profiles stay.
            migrationBuilder.Sql("DELETE FROM profile_permission WHERE permission = 'time-entries.approve-any' " +
                "AND profile_id IN (SELECT id FROM profile WHERE built_in_key = 'partner')");
        }
    }
}
