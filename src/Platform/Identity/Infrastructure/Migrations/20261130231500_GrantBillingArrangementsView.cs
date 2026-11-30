using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Platform.Identity.Infrastructure.Migrations;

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
            "INSERT INTO profile_permission (profile_id, permission) " +
            "SELECT id, 'billing-arrangements.view' FROM profile WHERE built_in_key IN ('partner', 'billing-clerk', 'billing-admin') " +
            "AND NOT EXISTS (SELECT 1 FROM profile_permission pp WHERE pp.profile_id = profile.id AND pp.permission = 'billing-arrangements.view')");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        // Only from the built-in Profiles this migration granted it to: a Tenant's own grants stay.
        migrationBuilder.Sql(
            "DELETE FROM profile_permission WHERE permission = 'billing-arrangements.view' " +
            "AND profile_id IN (SELECT id FROM profile WHERE built_in_key IN ('partner', 'billing-clerk', 'billing-admin'))");
    }
}
