using Microsoft.EntityFrameworkCore.Migrations;

namespace LegalDesk.Modules.Billing.Infrastructure.Migrations;

/// <summary>
/// The <c>BillingIssuesList</c> migration's data, on both databases (spec billing-arrangements §13a). <b>Frozen:</b> never edit
/// once released.
/// <list type="bullet">
/// <item>Existing issues get the day they were raised (Brasília), their Matter's Client and, for <c>arrangement-repaired</c>, the
/// arrangement covering the Matter's fees (the one the repair made), and a "Raised" history row.</item>
/// <item>The <c>billing-issues.*</c> Permissions for the built-in Profiles that still exist (ADR-0036 §10: a module grants its
/// Permission family in the migration that introduces it): view for the Faturista, Sócio revisor and Administrador de
/// faturamento, dismiss for the Faturista. Each Profile that gains something gets a Profiles history row by "system" first.</item>
/// </list>
/// </summary>
internal static class BillingIssuesListSql
{
    private const string View = "billing-issues.view";
    private const string Dismiss = "billing-issues.dismiss";

    private static readonly (string Key, string[] Grant)[] Grants =
    [
        ("billing-clerk", [View, Dismiss]),
        ("partner", [View]),
        ("billing-admin", [View]),
    ];

    public static void Up(MigrationBuilder migrationBuilder, bool oracle)
    {
        migrationBuilder.Sql(oracle
            ? "UPDATE billing_issue SET opened_on = TO_CHAR(opened_at AT TIME ZONE 'America/Sao_Paulo', 'YYYY-MM-DD')"
            : "UPDATE billing_issue SET opened_on = CAST(opened_at AT TIME ZONE 'America/Sao_Paulo' AS date)");
        migrationBuilder.Sql("UPDATE billing_issue SET client_id = (SELECT m.client_id FROM matter m WHERE m.id = billing_issue.matter_id)");
        migrationBuilder.Sql(oracle
            ? "UPDATE billing_issue SET arrangement_id = (SELECT MIN(c.arrangement_id) KEEP (DENSE_RANK FIRST ORDER BY c.from_month) FROM billing_coverage c " +
              "WHERE c.matter_id = billing_issue.matter_id AND c.item_kind = 'Fees') WHERE code = 'arrangement-repaired'"
            : "UPDATE billing_issue SET arrangement_id = (SELECT c.arrangement_id FROM billing_coverage c " +
              "WHERE c.matter_id = billing_issue.matter_id AND c.item_kind = 'Fees' ORDER BY c.from_month LIMIT 1) WHERE code = 'arrangement-repaired'");

        // Their history starts with the moment they were raised.
        migrationBuilder.Sql(
            "INSERT INTO billing_issue_event (id, issue_id, kind, occurred_at, changed_by, reason, items) " +
            $"SELECT {(oracle ? "SYS_GUID()" : "gen_random_uuid()")}, i.id, 'Raised', i.opened_at, i.opened_by, NULL, i.items FROM billing_issue i " +
            "WHERE NOT EXISTS (SELECT 1 FROM billing_issue_event e WHERE e.issue_id = i.id)");

        foreach (var (key, grant) in Grants)
        {
            var missing = string.Join(" OR ", grant.Select(p => "NOT " + Has("p.id", p)));
            var detail = string.Join(" || ", grant.Select(p => $"CASE WHEN NOT {Has("p.id", p)} THEN '+{p} ' ELSE '' END")) + " || '(billing-issues)'";
            migrationBuilder.Sql(
                "INSERT INTO access_change (id, occurred_at, changed_by, kind, profile_id, profile_name, login, detail) " +
                $"SELECT {(oracle ? "SYS_GUID()" : "gen_random_uuid()")}, CURRENT_TIMESTAMP, 'system', 'ProfileChanged', p.id, p.name, NULL, {detail} " +
                $"FROM profile p WHERE p.built_in_key = '{key}' AND p.all_permissions = {(oracle ? "0" : "FALSE")} AND ({missing})");
            foreach (var permission in grant)
            {
                migrationBuilder.Sql(
                    $"INSERT INTO profile_permission (profile_id, permission) SELECT p.id, '{permission}' FROM profile p " +
                    $"WHERE p.built_in_key = '{key}' AND p.all_permissions = {(oracle ? "0" : "FALSE")} AND NOT {Has("p.id", permission)}");
            }
        }
    }

    /// <summary>Only the grants Up made on built-in Profiles; grants a Tenant Admin gave other Profiles stay.</summary>
    public static void Down(MigrationBuilder migrationBuilder)
    {
        foreach (var (key, grant) in Grants)
        {
            foreach (var permission in grant)
            {
                migrationBuilder.Sql(
                    $"DELETE FROM profile_permission WHERE permission = '{permission}' AND profile_id IN (SELECT id FROM profile WHERE built_in_key = '{key}')");
            }
        }
    }

    private static string Has(string profileId, string permission) =>
        $"EXISTS (SELECT 1 FROM profile_permission pp WHERE pp.profile_id = {profileId} AND pp.permission = '{permission}')";
}
