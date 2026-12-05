using Microsoft.EntityFrameworkCore.Migrations;

namespace LegalDesk.Modules.Billing.Infrastructure.Migrations;

/// <summary>
/// The raw parts of the <c>InvoicesFromPrebill</c> migration on both databases (docs/specs/invoices.md §3.4.4, §3.13). <b>Frozen:</b>
/// never edit once released.
/// <list type="bullet">
/// <item>The cross-module keys from <c>invoice.client_id</c> to Legal's <c>client</c> and <c>office_id</c> to its <c>office</c> (ADR-0031).</item>
/// <item>The built-in grant of <c>invoices.issue</c> to the Faturista and the Administrador de faturamento (§3.13), as
/// <see cref="DraftInvoicesSql"/>: a Profiles history row by "system" first, then the grant; the Administrator has every Permission
/// already. <c>Down</c> revokes only this grant on those built-in Profiles.</item>
/// </list>
/// </summary>
internal static class InvoicesFromPrebillSql
{
    private const string Issue = "invoices.issue";

    private static readonly string[] Profiles = ["billing-clerk", "billing-admin"];

    public static void Up(MigrationBuilder migrationBuilder, bool oracle)
    {
        migrationBuilder.Sql(oracle
            ? "ALTER TABLE INVOICE ADD CONSTRAINT FK_INVOICE_CLIENT FOREIGN KEY (CLIENT_ID) REFERENCES CLIENT (ID)"
            : "ALTER TABLE invoice ADD CONSTRAINT fk_invoice_client FOREIGN KEY (client_id) REFERENCES client (id)");
        migrationBuilder.Sql(oracle
            ? "ALTER TABLE INVOICE ADD CONSTRAINT FK_INVOICE_OFFICE FOREIGN KEY (OFFICE_ID) REFERENCES OFFICE (ID)"
            : "ALTER TABLE invoice ADD CONSTRAINT fk_invoice_office FOREIGN KEY (office_id) REFERENCES office (id)");

        foreach (var key in Profiles)
        {
            var missing = "NOT " + Has("p.id");
            migrationBuilder.Sql(
                "INSERT INTO access_change (id, occurred_at, changed_by, kind, profile_id, profile_name, login, detail) " +
                $"SELECT {(oracle ? "SYS_GUID()" : "gen_random_uuid()")}, CURRENT_TIMESTAMP, 'system', 'ProfileChanged', p.id, p.name, NULL, '+{Issue} (invoices)' " +
                $"FROM profile p WHERE p.built_in_key = '{key}' AND p.all_permissions = {(oracle ? "0" : "FALSE")} AND {missing}");
            migrationBuilder.Sql(
                $"INSERT INTO profile_permission (profile_id, permission) SELECT p.id, '{Issue}' FROM profile p " +
                $"WHERE p.built_in_key = '{key}' AND p.all_permissions = {(oracle ? "0" : "FALSE")} AND {missing}");
        }
    }

    public static void Down(MigrationBuilder migrationBuilder, bool oracle)
    {
        foreach (var key in Profiles)
        {
            migrationBuilder.Sql(
                $"DELETE FROM profile_permission WHERE permission = '{Issue}' AND profile_id IN (SELECT id FROM profile WHERE built_in_key = '{key}')");
        }

        migrationBuilder.Sql(oracle ? "ALTER TABLE INVOICE DROP CONSTRAINT FK_INVOICE_OFFICE" : "ALTER TABLE invoice DROP CONSTRAINT fk_invoice_office");
        migrationBuilder.Sql(oracle ? "ALTER TABLE INVOICE DROP CONSTRAINT FK_INVOICE_CLIENT" : "ALTER TABLE invoice DROP CONSTRAINT fk_invoice_client");
    }

    private static string Has(string profileId) =>
        $"EXISTS (SELECT 1 FROM profile_permission pp WHERE pp.profile_id = {profileId} AND pp.permission = '{Issue}')";
}
