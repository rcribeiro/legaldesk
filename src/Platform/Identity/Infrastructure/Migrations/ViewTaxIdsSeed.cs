using Microsoft.EntityFrameworkCore.Migrations;

namespace LegalDesk.Platform.Identity.Infrastructure.Migrations;

/// <summary>
/// The <c>GrantViewTaxIds</c> migration on both databases (ADR-0036 §11; docs/specs/access-by-permission.md §3.2, §3.5, §7).
/// <b>Frozen:</b> never edit once released.
/// <para>
/// <c>persons.view-tax-ids</c> (full CPFs on screen and in the API) goes to the built-in Faturista, Administrador de faturamento and
/// Administrador financeiro, if the Tenant still has them, and to every Profile, built-in or the Tenant's, that already registers or
/// exports Persons (<c>clients.edit</c>, <c>clients.export-tax-ids</c>, <c>persons.merge</c>, <c>professionals.manage</c>), so nobody
/// who works with CPFs loses them. The Administrador financeiro also gets <c>clients.export-tax-ids</c> (owner, 2026-12-01: receivables
/// and NFS-e are a legal obligation, LGPD art. 7 II). The Administrator has every Permission already. Each grant is first recorded as
/// one <c>access_change</c> row by "system" per Profile, tagged <see cref="UpTag"/>, then made from those rows; <c>Down</c> appends a
/// compensating row and revokes exactly that.
/// </para>
/// </summary>
internal static class ViewTaxIdsSeed
{
    private const string UpTag = "(view-tax-ids-2026-12-01)";
    private const string DownTag = "(view-tax-ids-2026-12-01-undone)";

    private static readonly (string Permission, string Who)[] Grants =
    [
        ("persons.view-tax-ids",
            "(p.built_in_key IN ('billing-clerk', 'billing-admin', 'finance-admin') " +
            "OR p.id IN (SELECT e.profile_id FROM profile_permission e WHERE e.permission IN " +
            "('clients.edit', 'clients.export-tax-ids', 'persons.merge', 'professionals.manage')))"),
        ("clients.export-tax-ids", "p.built_in_key = 'finance-admin'"),
    ];

    public static void Up(MigrationBuilder migrationBuilder, bool oracle)
    {
        var no = oracle ? "0" : "FALSE";
        foreach (var (permission, who) in Grants)
        {
            migrationBuilder.Sql(
                "INSERT INTO access_change (id, occurred_at, changed_by, kind, profile_id, profile_name, login, detail) " +
                $"SELECT {NewId(oracle)}, CURRENT_TIMESTAMP, 'system', 'ProfileChanged', p.id, p.name, NULL, '+{permission} {UpTag}' " +
                $"FROM profile p WHERE p.all_permissions = {no} AND {who} AND NOT {Has("p.id", permission)}");
            migrationBuilder.Sql(
                $"INSERT INTO profile_permission (profile_id, permission) SELECT p.id, '{permission}' FROM profile p " +
                $"WHERE p.id IN ({Latest(permission, UpTag)}) AND NOT {Has("p.id", permission)}");
        }
    }

    public static void Down(MigrationBuilder migrationBuilder, bool oracle)
    {
        foreach (var (permission, _) in Enumerable.Reverse(Grants))
        {
            migrationBuilder.Sql(
                "INSERT INTO access_change (id, occurred_at, changed_by, kind, profile_id, profile_name, login, detail) " +
                $"SELECT {NewId(oracle)}, CURRENT_TIMESTAMP, 'system', 'ProfileChanged', p.id, p.name, NULL, '-{permission} {DownTag}' " +
                $"FROM profile p WHERE p.id IN ({Latest(permission, UpTag)}) AND {Has("p.id", permission)}");
            migrationBuilder.Sql($"DELETE FROM profile_permission WHERE permission = '{permission}' AND profile_id IN ({Latest(permission, DownTag)})");
        }
    }

    /// <summary>The Profiles whose latest "system" row of this migration for <paramref name="permission"/> carries <paramref name="tag"/>.</summary>
    private static string Latest(string permission, string tag) =>
        $"SELECT m.profile_id FROM access_change m WHERE m.changed_by = 'system' AND m.detail LIKE '%{permission} {tag}' " +
        "AND NOT EXISTS (SELECT 1 FROM access_change n WHERE n.profile_id = m.profile_id AND n.changed_by = 'system' " +
        $"AND (n.detail LIKE '%{permission} {UpTag}' OR n.detail LIKE '%{permission} {DownTag}') AND n.occurred_at > m.occurred_at)";

    private static string Has(string profileId, string permission) =>
        $"EXISTS (SELECT 1 FROM profile_permission h WHERE h.profile_id = {profileId} AND h.permission = '{permission}')";

    private static string NewId(bool oracle) => oracle ? "SYS_GUID()" : "gen_random_uuid()";
}
