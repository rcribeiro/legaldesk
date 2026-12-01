using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Platform.Identity.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class GrantRatesPermissions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // docs/specs/rates-and-valuation.md §3: rates and amounts. The Administrator has every Permission already; the built-in
            // Sócio revisor, Faturista and Administrador de faturamento read rates (the last two change them), and the Administrador
            // financeiro sees amounts, if the Tenant still has them.
            migrationBuilder.Sql(
                "INSERT INTO profile_permission (profile_id, permission) " +
                "SELECT id, 'rates.view' FROM profile WHERE built_in_key IN ('partner', 'billing-clerk', 'billing-admin') " +
                "AND NOT EXISTS (SELECT 1 FROM profile_permission pp WHERE pp.profile_id = profile.id AND pp.permission = 'rates.view')");
            migrationBuilder.Sql(
                "INSERT INTO profile_permission (profile_id, permission) " +
                "SELECT id, 'rates.edit' FROM profile WHERE built_in_key IN ('billing-clerk', 'billing-admin') " +
                "AND NOT EXISTS (SELECT 1 FROM profile_permission pp WHERE pp.profile_id = profile.id AND pp.permission = 'rates.edit')");
            migrationBuilder.Sql(
                "INSERT INTO profile_permission (profile_id, permission) " +
                "SELECT id, 'billing.view-amounts' FROM profile WHERE built_in_key IN ('partner', 'billing-clerk', 'billing-admin', 'finance-admin') " +
                "AND NOT EXISTS (SELECT 1 FROM profile_permission pp WHERE pp.profile_id = profile.id AND pp.permission = 'billing.view-amounts')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Only from the built-in Profiles this migration granted them to: a Tenant's own grants stay.
            migrationBuilder.Sql("DELETE FROM profile_permission WHERE permission = 'rates.view' AND profile_id IN (SELECT id FROM profile WHERE built_in_key IN ('partner', 'billing-clerk', 'billing-admin'))");
            migrationBuilder.Sql("DELETE FROM profile_permission WHERE permission = 'rates.edit' AND profile_id IN (SELECT id FROM profile WHERE built_in_key IN ('billing-clerk', 'billing-admin'))");
            migrationBuilder.Sql("DELETE FROM profile_permission WHERE permission = 'billing.view-amounts' AND profile_id IN (SELECT id FROM profile WHERE built_in_key IN ('partner', 'billing-clerk', 'billing-admin', 'finance-admin'))");
        }
    }
}
