using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Platform.Identity.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class GrantClientsExportTaxIds : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // ADR-0036 §8 amendment (docs/ux/list-parity.md): full CPFs in the Clients export. The Administrator has every Permission
            // already; the built-in Faturista gets it, if the Tenant still has it.
            migrationBuilder.Sql(
                "INSERT INTO profile_permission (profile_id, permission) " +
                "SELECT id, 'clients.export-tax-ids' FROM profile WHERE built_in_key = 'billing-clerk' " +
                "AND NOT EXISTS (SELECT 1 FROM profile_permission pp WHERE pp.profile_id = profile.id AND pp.permission = 'clients.export-tax-ids')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DELETE FROM profile_permission WHERE permission = 'clients.export-tax-ids'");
        }
    }
}
