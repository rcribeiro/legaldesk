using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Platform.Identity.Infrastructure.Migrations.Oracle;

/// <inheritdoc />
public partial class GrantBillingArrangementsView : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        // ADR-0036 §11 (docs/specs/access-by-permission.md §3.2, §5): the built-in Sócio revisor, Faturista, Administrador de
        // faturamento and Administrador financeiro get it, if the Tenant still has them, and so does every Profile, built-in or the
        // Tenant's, that edits arrangements or Fee Types (it keeps its screens). The Administrator has every Permission already.
        migrationBuilder.Sql(
            "INSERT INTO PROFILE_PERMISSION (PROFILE_ID, PERMISSION) " +
            "SELECT ID, 'billing-arrangements.view' FROM PROFILE WHERE (BUILT_IN_KEY IN ('partner', 'billing-clerk', 'billing-admin', 'finance-admin') " +
            "OR ID IN (SELECT PROFILE_ID FROM PROFILE_PERMISSION WHERE PERMISSION IN ('billing-arrangements.edit', 'billing-arrangements.fee-types'))) " +
            "AND NOT EXISTS (SELECT 1 FROM PROFILE_PERMISSION pp WHERE pp.PROFILE_ID = PROFILE.ID AND pp.PERMISSION = 'billing-arrangements.view')");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        // Only from the built-in Profiles named above: grants that kept a Profile's screens, and a Tenant's own, stay.
        migrationBuilder.Sql(
            "DELETE FROM PROFILE_PERMISSION WHERE PERMISSION = 'billing-arrangements.view' " +
            "AND PROFILE_ID IN (SELECT ID FROM PROFILE WHERE BUILT_IN_KEY IN ('partner', 'billing-clerk', 'billing-admin', 'finance-admin'))");
    }
}
