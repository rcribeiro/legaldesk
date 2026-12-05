using Microsoft.EntityFrameworkCore.Migrations;

namespace LegalDesk.Modules.Billing.Infrastructure.Migrations;

/// <summary>
/// The <c>PrebillEditTotal</c> migration's data, on both databases (docs/specs/prebill-review.md §3.5, §3.13). <b>Frozen:</b> never edit
/// once released. The built-in grants (§3.13, default for the owner to confirm, §7 O5): <c>prebills.lower-total</c> to the Sócio revisor,
/// the Faturista and the Administrador de faturamento; <c>prebills.raise-total</c> to the Sócio revisor and the Administrador de
/// faturamento. As <see cref="PrebillReviewPermissionsSql"/>: a Profiles history row by "system" first, then the grants; the Administrator
/// has every Permission already. <c>Down</c> revokes only these grants on the built-in Profiles.
/// </summary>
internal static class PrebillEditTotalSql
{
    private const string Lower = "prebills.lower-total";
    private const string Raise = "prebills.raise-total";

    private static readonly (string Key, string[] Grant)[] Grants =
    [
        ("partner", [Lower, Raise]),
        ("billing-clerk", [Lower]),
        ("billing-admin", [Lower, Raise]),
    ];

    public static void Up(MigrationBuilder migrationBuilder, bool oracle)
    {
        foreach (var (key, grant) in Grants)
        {
            var missing = string.Join(" OR ", grant.Select(p => "NOT " + Has("p.id", p)));
            var detail = string.Join(" || ", grant.Select(p => $"CASE WHEN NOT {Has("p.id", p)} THEN '+{p} ' ELSE '' END")) + " || '(edit-total)'";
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
