using Microsoft.EntityFrameworkCore.Migrations;

namespace LegalDesk.Modules.Billing.Infrastructure.Migrations;

/// <summary>
/// The <c>GrantPrebillBatchesRunToBillingAdmin</c> migration on both databases (docs/specs/prebill-emission.md §3.12). <b>Frozen:</b>
/// never edit once released.
/// <para>
/// The built-in Administrador de faturamento, if the Tenant still has it, gets <c>prebill-batches.run</c>: who manages billing also
/// generates pre-bills (owner, 2026-12-01). As <see cref="PrebillCoreSql"/>: a Profiles history row by "system" first, then the
/// grant; the Administrator has every Permission already. <c>Down</c> appends a compensating history row and revokes exactly the
/// grant this migration made.
/// </para>
/// </summary>
internal static class PrebillBatchesRunGrantSql
{
    private const string Run = "prebill-batches.run";
    private const string UpTag = "(prebill-batches-run-2026-12-01)";
    private const string DownTag = "(prebill-batches-run-2026-12-01-undone)";

    public static void Up(MigrationBuilder migrationBuilder, bool oracle)
    {
        migrationBuilder.Sql(
            "INSERT INTO access_change (id, occurred_at, changed_by, kind, profile_id, profile_name, login, detail) " +
            $"SELECT {NewId(oracle)}, CURRENT_TIMESTAMP, 'system', 'ProfileChanged', p.id, p.name, NULL, '+{Run} {UpTag}' " +
            $"FROM profile p WHERE p.built_in_key = 'billing-admin' AND p.all_permissions = {(oracle ? "0" : "FALSE")} AND NOT {Has("p.id")}");
        migrationBuilder.Sql(
            $"INSERT INTO profile_permission (profile_id, permission) SELECT p.id, '{Run}' FROM profile p " +
            $"WHERE p.id IN ({Latest(UpTag)}) AND NOT {Has("p.id")}");
    }

    public static void Down(MigrationBuilder migrationBuilder, bool oracle)
    {
        migrationBuilder.Sql(
            "INSERT INTO access_change (id, occurred_at, changed_by, kind, profile_id, profile_name, login, detail) " +
            $"SELECT {NewId(oracle)}, CURRENT_TIMESTAMP, 'system', 'ProfileChanged', p.id, p.name, NULL, '-{Run} {DownTag}' " +
            $"FROM profile p WHERE p.id IN ({Latest(UpTag)}) AND {Has("p.id")}");
        migrationBuilder.Sql($"DELETE FROM profile_permission WHERE permission = '{Run}' AND profile_id IN ({Latest(DownTag)})");
    }

    /// <summary>The Profiles whose latest "system" row of this migration carries <paramref name="tag"/>.</summary>
    private static string Latest(string tag) =>
        $"SELECT m.profile_id FROM access_change m WHERE m.changed_by = 'system' AND m.detail LIKE '%{tag}' " +
        "AND NOT EXISTS (SELECT 1 FROM access_change n WHERE n.profile_id = m.profile_id AND n.changed_by = 'system' " +
        $"AND (n.detail LIKE '%{UpTag}' OR n.detail LIKE '%{DownTag}') AND n.occurred_at > m.occurred_at)";

    private static string Has(string profileId) =>
        $"EXISTS (SELECT 1 FROM profile_permission h WHERE h.profile_id = {profileId} AND h.permission = '{Run}')";

    private static string NewId(bool oracle) => oracle ? "SYS_GUID()" : "gen_random_uuid()";
}
