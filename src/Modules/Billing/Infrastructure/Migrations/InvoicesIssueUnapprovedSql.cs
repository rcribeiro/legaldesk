using Microsoft.EntityFrameworkCore.Migrations;

namespace LegalDesk.Modules.Billing.Infrastructure.Migrations;

/// <summary>
/// The raw part of the <c>InvoicesIssueUnapproved</c> migration on both databases (docs/specs/invoices.md §3.4.6, §3.13). <b>Frozen:</b>
/// never edit once released. The built-in grant of <c>invoices.issue-unapproved</c> to the Administrador de faturamento only (owner
/// decision 2026-12-05, option B), as <see cref="InvoicesFromPrebillSql"/>: a Profiles history row by "system" first, then the grant; the
/// Administrator has every Permission already. <c>Down</c> revokes only this grant on that built-in Profile.
/// </summary>
internal static class InvoicesIssueUnapprovedSql
{
    private const string Permission = "invoices.issue-unapproved";

    private const string Profile = "billing-admin";

    public static void Up(MigrationBuilder migrationBuilder, bool oracle)
    {
        var missing = $"NOT EXISTS (SELECT 1 FROM profile_permission pp WHERE pp.profile_id = p.id AND pp.permission = '{Permission}')";
        var builtIn = $"p.built_in_key = '{Profile}' AND p.all_permissions = {(oracle ? "0" : "FALSE")} AND {missing}";
        migrationBuilder.Sql(
            "INSERT INTO access_change (id, occurred_at, changed_by, kind, profile_id, profile_name, login, detail) " +
            $"SELECT {(oracle ? "SYS_GUID()" : "gen_random_uuid()")}, CURRENT_TIMESTAMP, 'system', 'ProfileChanged', p.id, p.name, NULL, '+{Permission} (invoices)' " +
            $"FROM profile p WHERE {builtIn}");
        migrationBuilder.Sql($"INSERT INTO profile_permission (profile_id, permission) SELECT p.id, '{Permission}' FROM profile p WHERE {builtIn}");
    }

    public static void Down(MigrationBuilder migrationBuilder, bool oracle) =>
        migrationBuilder.Sql(
            $"DELETE FROM profile_permission WHERE permission = '{Permission}' AND profile_id IN (SELECT id FROM profile WHERE built_in_key = '{Profile}')");
}
