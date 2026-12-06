using Microsoft.EntityFrameworkCore.Migrations;

namespace LegalDesk.Modules.Billing.Infrastructure.Migrations;

/// <summary>
/// The raw part of the <c>InvoiceCancelReissue</c> migration on both databases (docs/specs/invoices.md §3.7.5, §3.13). <b>Frozen:</b>
/// never edit once released. The built-in grants of <c>invoices.reissue</c> and <c>invoices.cancel</c> to the Faturista and the
/// Administrador de faturamento (owner decision 2026-12-03: the Faturista cancels), as <see cref="InvoicesIssueUnapprovedSql"/>: a Profiles
/// history row by "system" first, then the grant; the Administrator has every Permission already. <c>Down</c> revokes only these grants on
/// those built-in Profiles.
/// </summary>
internal static class InvoiceCancelPermissionsSql
{
    private static readonly string[] Granted = ["invoices.reissue", "invoices.cancel"];

    private static readonly string[] Profiles = ["billing-clerk", "billing-admin"];

    public static void Up(MigrationBuilder migrationBuilder, bool oracle)
    {
        foreach (var permission in Granted)
        {
            var missing = $"NOT EXISTS (SELECT 1 FROM profile_permission pp WHERE pp.profile_id = p.id AND pp.permission = '{permission}')";
            var builtIn = $"p.built_in_key IN ({string.Join(", ", Profiles.Select(k => $"'{k}'"))}) AND p.all_permissions = {(oracle ? "0" : "FALSE")} AND {missing}";
            migrationBuilder.Sql(
                "INSERT INTO access_change (id, occurred_at, changed_by, kind, profile_id, profile_name, login, detail) " +
                $"SELECT {(oracle ? "SYS_GUID()" : "gen_random_uuid()")}, CURRENT_TIMESTAMP, 'system', 'ProfileChanged', p.id, p.name, NULL, '+{permission} (invoices)' " +
                $"FROM profile p WHERE {builtIn}");
            migrationBuilder.Sql($"INSERT INTO profile_permission (profile_id, permission) SELECT p.id, '{permission}' FROM profile p WHERE {builtIn}");
        }
    }

    public static void Down(MigrationBuilder migrationBuilder, bool oracle)
    {
        foreach (var permission in Granted)
        {
            migrationBuilder.Sql(
                $"DELETE FROM profile_permission WHERE permission = '{permission}' AND profile_id IN " +
                $"(SELECT id FROM profile WHERE built_in_key IN ({string.Join(", ", Profiles.Select(k => $"'{k}'"))}))");
        }
    }
}
