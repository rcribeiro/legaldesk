using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Platform.Identity.Infrastructure.Migrations.Oracle;

/// <inheritdoc />
public partial class GrantBillingArrangementsView : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        // ADR-0036 §10: who sees which Billing Arrangements bill a Matter (docs/specs/billing-arrangements.md §7.1). The
        // Administrator has every Permission already; the built-in Sócio revisor, Faturista and Administrador de faturamento get
        // it, if the Tenant still has them. Advogado, Paralegal, Estagiário, Secretariado and Somente consulta don't.
        migrationBuilder.Sql(
            "INSERT INTO PROFILE_PERMISSION (PROFILE_ID, PERMISSION) " +
            "SELECT ID, 'billing-arrangements.view' FROM PROFILE WHERE BUILT_IN_KEY IN ('partner', 'billing-clerk', 'billing-admin') " +
            "AND NOT EXISTS (SELECT 1 FROM PROFILE_PERMISSION pp WHERE pp.PROFILE_ID = PROFILE.ID AND pp.PERMISSION = 'billing-arrangements.view')");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        // Only from the built-in Profiles this migration granted it to: a Tenant's own grants stay.
        migrationBuilder.Sql(
            "DELETE FROM PROFILE_PERMISSION WHERE PERMISSION = 'billing-arrangements.view' " +
            "AND PROFILE_ID IN (SELECT ID FROM PROFILE WHERE BUILT_IN_KEY IN ('partner', 'billing-clerk', 'billing-admin'))");
    }
}
