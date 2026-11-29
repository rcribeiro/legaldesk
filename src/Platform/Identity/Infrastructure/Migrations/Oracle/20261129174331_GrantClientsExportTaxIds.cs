using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Platform.Identity.Infrastructure.Migrations.Oracle;

/// <inheritdoc />
public partial class GrantClientsExportTaxIds : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        // ADR-0036 §8 amendment (docs/ux/list-parity.md): full CPFs in the Clients export. The Administrator has every Permission
        // already; the built-in Faturista gets it, if the Tenant still has it.
        migrationBuilder.Sql(
            "INSERT INTO PROFILE_PERMISSION (PROFILE_ID, PERMISSION) " +
            "SELECT ID, 'clients.export-tax-ids' FROM PROFILE WHERE BUILT_IN_KEY = 'billing-clerk' " +
            "AND NOT EXISTS (SELECT 1 FROM PROFILE_PERMISSION pp WHERE pp.PROFILE_ID = PROFILE.ID AND pp.PERMISSION = 'clients.export-tax-ids')");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("DELETE FROM PROFILE_PERMISSION WHERE PERMISSION = 'clients.export-tax-ids'");
    }
}
