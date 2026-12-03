using Microsoft.EntityFrameworkCore.Migrations;

namespace LegalDesk.Modules.Billing.Infrastructure.Migrations;

/// <summary>
/// The <c>PrebillSectionReview</c> migration's data, on both databases (docs/specs/prebill-review.md §3.13, §3.3). <b>Frozen:</b> never
/// edit once released.
/// <list type="bullet">
/// <item>Every Pre-bill's open-section counter: all its sections start <i>Pendente</i>, so the counter is its section count.</item>
/// <item>The built-in grants (owner default 2026-12-02): the Faturista and the Administrador de faturamento get
/// <c>prebills.review-edit</c>, <c>prebills.delegate</c> and <c>prebills.recall</c>; the Sócio revisor reviews only its own sections and
/// gets none. As <see cref="PrebillCoreSql"/>: a Profiles history row by "system" first, then the grants; the Administrator has every
/// Permission already. <c>Down</c> revokes only these grants on the built-in Profiles.</item>
/// </list>
/// </summary>
internal static class PrebillReviewPermissionsSql
{
    private const string ReviewEdit = "prebills.review-edit";
    private const string Delegate = "prebills.delegate";
    private const string Recall = "prebills.recall";

    private static readonly (string Key, string[] Grant)[] Grants =
    [
        ("billing-clerk", [ReviewEdit, Delegate, Recall]),
        ("billing-admin", [ReviewEdit, Delegate, Recall]),
    ];

    public static void Up(MigrationBuilder migrationBuilder, bool oracle)
    {
        migrationBuilder.Sql(oracle
            ? "UPDATE PREBILL_TOTALS t SET OPEN_SECTIONS = (SELECT COUNT(*) FROM PREBILL_MATTER s WHERE s.PREBILL_ID = t.PREBILL_ID)"
            : "UPDATE prebill_totals t SET open_sections = (SELECT COUNT(*) FROM prebill_matter s WHERE s.prebill_id = t.prebill_id)");

        foreach (var (key, grant) in Grants)
        {
            var missing = string.Join(" OR ", grant.Select(p => "NOT " + Has("p.id", p)));
            var detail = string.Join(" || ", grant.Select(p => $"CASE WHEN NOT {Has("p.id", p)} THEN '+{p} ' ELSE '' END")) + " || '(prebill-review)'";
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

    public static void Down(MigrationBuilder migrationBuilder, bool oracle)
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
