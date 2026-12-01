using Microsoft.EntityFrameworkCore.Migrations;

namespace LegalDesk.Modules.Billing.Infrastructure.Migrations;

/// <summary>
/// The <c>PrebillCore</c> migration's data, on both databases (docs/specs/prebill-emission.md §3.12; ADR-0047 §14). <b>Frozen:</b>
/// never edit once released.
/// <list type="bullet">
/// <item>The cross-module foreign key from <c>prebill.client_id</c> to Legal's <c>client</c> (ADR-0031).</item>
/// <item>The Permissions for the built-in Profiles that still exist: <c>prebills.view</c> for the Sócio revisor, Faturista,
/// Administrador de faturamento and Administrador financeiro; <c>prebills.cancel</c> for the Faturista and Administrador de
/// faturamento; the milestone 2 batch Permissions <c>prebill-batches.run</c> and <c>.view-all</c> for the Faturista. No other Profile
/// can hold the edit Permissions before this migration, so "view follows edit" needs no further grant. Each Profile that gains
/// something gets a Profiles history row by "system" first. The Administrator has every Permission already.</item>
/// </list>
/// </summary>
internal static class PrebillCoreSql
{
    private const string View = "prebills.view";
    private const string Cancel = "prebills.cancel";
    private const string Run = "prebill-batches.run";
    private const string ViewAll = "prebill-batches.view-all";

    private static readonly (string Key, string[] Grant)[] Grants =
    [
        ("billing-clerk", [View, Cancel, Run, ViewAll]),
        ("billing-admin", [View, Cancel]),
        ("partner", [View]),
        ("finance-admin", [View]),
    ];

    public static void Up(MigrationBuilder migrationBuilder, bool oracle)
    {
        migrationBuilder.Sql(oracle
            ? "ALTER TABLE PREBILL ADD CONSTRAINT FK_PREBILL_CLIENT_CLIENT_ID FOREIGN KEY (CLIENT_ID) REFERENCES CLIENT (ID)"
            : "ALTER TABLE prebill ADD CONSTRAINT fk_prebill_client_client_id FOREIGN KEY (client_id) REFERENCES client (id)");

        foreach (var (key, grant) in Grants)
        {
            var missing = string.Join(" OR ", grant.Select(p => "NOT " + Has("p.id", p)));
            var detail = string.Join(" || ", grant.Select(p => $"CASE WHEN NOT {Has("p.id", p)} THEN '+{p} ' ELSE '' END")) + " || '(prebills)'";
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

        migrationBuilder.Sql(oracle ? "ALTER TABLE PREBILL DROP CONSTRAINT FK_PREBILL_CLIENT_CLIENT_ID" : "ALTER TABLE prebill DROP CONSTRAINT fk_prebill_client_client_id");
    }

    private static string Has(string profileId, string permission) =>
        $"EXISTS (SELECT 1 FROM profile_permission pp WHERE pp.profile_id = {profileId} AND pp.permission = '{permission}')";
}
