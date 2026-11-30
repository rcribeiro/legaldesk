using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Platform.Identity.Infrastructure.Migrations.Oracle;

/// <inheritdoc />
public partial class GrantEbillingManage : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        // ADR-0036 §10 (the ebilling.* family) and ADR-0037: Code Sets and Clients' E-billing Profiles. The Administrator has every
        // Permission already; the built-in Administrador de faturamento gets it, if the Tenant still has it.
        migrationBuilder.Sql(
            "INSERT INTO PROFILE_PERMISSION (PROFILE_ID, PERMISSION) " +
            "SELECT ID, 'ebilling.manage' FROM PROFILE WHERE BUILT_IN_KEY = 'billing-admin' " +
            "AND NOT EXISTS (SELECT 1 FROM PROFILE_PERMISSION pp WHERE pp.PROFILE_ID = PROFILE.ID AND pp.PERMISSION = 'ebilling.manage')");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        // Only from the built-in Profile this migration granted it to: a Tenant's own grants stay.
        migrationBuilder.Sql(
            "DELETE FROM PROFILE_PERMISSION WHERE PERMISSION = 'ebilling.manage' " +
            "AND PROFILE_ID IN (SELECT ID FROM PROFILE WHERE BUILT_IN_KEY = 'billing-admin')");
    }
}
