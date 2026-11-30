using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Platform.Identity.Infrastructure.Migrations;

/// <inheritdoc />
public partial class GrantEbillingManage : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        // ADR-0036 §10 (the ebilling.* family) and ADR-0037: Code Sets and Clients' E-billing Profiles. The Administrator has every
        // Permission already; the built-in Administrador de faturamento gets it, if the Tenant still has it.
        migrationBuilder.Sql(
            "INSERT INTO profile_permission (profile_id, permission) " +
            "SELECT id, 'ebilling.manage' FROM profile WHERE built_in_key = 'billing-admin' " +
            "AND NOT EXISTS (SELECT 1 FROM profile_permission pp WHERE pp.profile_id = profile.id AND pp.permission = 'ebilling.manage')");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        // Only from the built-in Profile this migration granted it to: a Tenant's own grants stay.
        migrationBuilder.Sql(
            "DELETE FROM profile_permission WHERE permission = 'ebilling.manage' " +
            "AND profile_id IN (SELECT id FROM profile WHERE built_in_key = 'billing-admin')");
    }
}
