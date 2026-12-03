using Microsoft.EntityFrameworkCore.Migrations;

namespace LegalDesk.Platform.Identity.Infrastructure.Migrations;

/// <summary>
/// The <c>GrantPrebillsReviewEdit</c> migration on both databases (docs/specs/prebill-review.md §3.13, §3.7):
/// <c>prebills.review-edit</c> goes to the built-in Faturista and Administrador de faturamento, if the Tenant still has them (the
/// Sócio revisor reviews only their own sections, which needs nothing). The Administrator has every Permission already. Each grant is
/// first recorded as one <c>access_change</c> row by "system" per Profile, tagged <see cref="UpTag"/>, then made from those rows;
/// <c>Down</c> appends a compensating row and revokes exactly that. <b>Frozen:</b> never edit once released.
/// </summary>
internal static class PrebillsReviewEditSeed
{
    private const string UpTag = "(prebills-review-edit-2026-12-03)";
    private const string DownTag = "(prebills-review-edit-2026-12-03-undone)";
    private const string Permission = "prebills.review-edit";
    private const string Who = "p.built_in_key IN ('billing-clerk', 'billing-admin')";

    public static void Up(MigrationBuilder migrationBuilder, bool oracle)
    {
        var no = oracle ? "0" : "FALSE";
        migrationBuilder.Sql(
            "INSERT INTO access_change (id, occurred_at, changed_by, kind, profile_id, profile_name, login, detail) " +
            $"SELECT {NewId(oracle)}, CURRENT_TIMESTAMP, 'system', 'ProfileChanged', p.id, p.name, NULL, '+{Permission} {UpTag}' " +
            $"FROM profile p WHERE p.all_permissions = {no} AND {Who} AND NOT {Has("p.id")}");
        migrationBuilder.Sql(
            $"INSERT INTO profile_permission (profile_id, permission) SELECT p.id, '{Permission}' FROM profile p " +
            $"WHERE p.id IN ({Latest(UpTag)}) AND NOT {Has("p.id")}");

        // A Tenant Admin editing the Profile meanwhile gets a conflict instead of overwriting the grant unseen.
        migrationBuilder.Sql($"UPDATE profile SET version = version + 1 WHERE id IN ({Latest(UpTag)})");
    }

    public static void Down(MigrationBuilder migrationBuilder, bool oracle)
    {
        migrationBuilder.Sql(
            "INSERT INTO access_change (id, occurred_at, changed_by, kind, profile_id, profile_name, login, detail) " +
            $"SELECT {NewId(oracle)}, CURRENT_TIMESTAMP, 'system', 'ProfileChanged', p.id, p.name, NULL, '-{Permission} {DownTag}' " +
            $"FROM profile p WHERE p.id IN ({Latest(UpTag)}) AND {Has("p.id")}");
        migrationBuilder.Sql($"DELETE FROM profile_permission WHERE permission = '{Permission}' AND profile_id IN ({Latest(DownTag)})");
        migrationBuilder.Sql($"UPDATE profile SET version = version + 1 WHERE id IN ({Latest(DownTag)})");
    }

    /// <summary>The Profiles whose latest "system" row of this migration carries <paramref name="tag"/>.</summary>
    private static string Latest(string tag) =>
        $"SELECT m.profile_id FROM access_change m WHERE m.changed_by = 'system' AND m.detail LIKE '%{Permission} {tag}' " +
        "AND NOT EXISTS (SELECT 1 FROM access_change n WHERE n.profile_id = m.profile_id AND n.changed_by = 'system' " +
        $"AND (n.detail LIKE '%{Permission} {UpTag}' OR n.detail LIKE '%{Permission} {DownTag}') AND n.occurred_at > m.occurred_at)";

    private static string Has(string profileId) =>
        $"EXISTS (SELECT 1 FROM profile_permission h WHERE h.profile_id = {profileId} AND h.permission = '{Permission}')";

    private static string NewId(bool oracle) => oracle ? "SYS_GUID()" : "gen_random_uuid()";
}
