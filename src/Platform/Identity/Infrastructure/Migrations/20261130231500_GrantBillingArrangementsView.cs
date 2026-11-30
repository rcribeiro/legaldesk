using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Platform.Identity.Infrastructure.Migrations;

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
            "INSERT INTO profile_permission (profile_id, permission) " +
            "SELECT id, 'billing-arrangements.view' FROM profile WHERE (built_in_key IN ('partner', 'billing-clerk', 'billing-admin', 'finance-admin') " +
            "OR id IN (SELECT profile_id FROM profile_permission WHERE permission IN ('billing-arrangements.edit', 'billing-arrangements.fee-types'))) " +
            "AND NOT EXISTS (SELECT 1 FROM profile_permission pp WHERE pp.profile_id = profile.id AND pp.permission = 'billing-arrangements.view')");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        // Only from the built-in Profiles named above: grants that kept a Profile's screens, and a Tenant's own, stay.
        migrationBuilder.Sql(
            "DELETE FROM profile_permission WHERE permission = 'billing-arrangements.view' " +
            "AND profile_id IN (SELECT id FROM profile WHERE built_in_key IN ('partner', 'billing-clerk', 'billing-admin', 'finance-admin'))");
    }
}
