using Microsoft.EntityFrameworkCore.Migrations;

namespace LegalDesk.Platform.Identity.Infrastructure.Migrations;

/// <summary>
/// The <c>GrantViewBilling</c> migration on both databases (ADR-0036 §11; docs/specs/access-by-permission.md §3.2, §3.3, §3.5, §7).
/// <b>Frozen:</b> never edit once released.
/// <para>
/// Who gets <c>time-entries.view-billing</c>: the built-in Sócio revisor, Faturista and Administrador de faturamento, if the Tenant
/// still has them, and every Profile, built-in or the Tenant's, that already changes how time is billed
/// (<c>time-entries.set-billable</c>, <c>time-entries.change-billed-as</c>, or the Billing Review set: <c>billing-review</c>,
/// <c>billing-review-any</c>, <c>edit-billable-time</c>; this runs after <c>TimeReviewPermissions</c>), so it keeps seeing what it changes. The Administrator
/// has every Permission already. <c>time-entries.view-own-billable-time</c> is granted to no Profile: the Tenant decides per role
/// (owner, 2026-12-01). As <see cref="BillingArrangementsViewSeed"/>: one <c>access_change</c> row by "system" per Profile, tagged
/// <see cref="UpTag"/>, then the grant from those rows; <c>Down</c> appends a compensating row and revokes exactly that.
/// </para>
/// </summary>
internal static class ViewBillingSeed
{
    private const string View = "time-entries.view-billing";
    private const string UpTag = "(view-billing-2026-12-01)";
    private const string DownTag = "(view-billing-2026-12-01-undone)";

    public static void Up(MigrationBuilder migrationBuilder, bool oracle)
    {
        var no = oracle ? "0" : "FALSE";
        migrationBuilder.Sql(
            "INSERT INTO access_change (id, occurred_at, changed_by, kind, profile_id, profile_name, login, detail) " +
            $"SELECT {NewId(oracle)}, CURRENT_TIMESTAMP, 'system', 'ProfileChanged', p.id, p.name, NULL, '+{View} {UpTag}' " +
            $"FROM profile p WHERE p.all_permissions = {no} " +
            "AND (p.built_in_key IN ('partner', 'billing-clerk', 'billing-admin') " +
            "OR p.id IN (SELECT e.profile_id FROM profile_permission e WHERE e.permission IN ('time-entries.set-billable', 'time-entries.change-billed-as', " +
            "'time-entries.billing-review', 'time-entries.billing-review-any', 'time-entries.edit-billable-time'))) " +
            $"AND NOT {Has("p.id")}");
        migrationBuilder.Sql(
            $"INSERT INTO profile_permission (profile_id, permission) SELECT p.id, '{View}' FROM profile p " +
            $"WHERE p.id IN ({Latest(UpTag)}) AND NOT {Has("p.id")}");
    }

    public static void Down(MigrationBuilder migrationBuilder, bool oracle)
    {
        migrationBuilder.Sql(
            "INSERT INTO access_change (id, occurred_at, changed_by, kind, profile_id, profile_name, login, detail) " +
            $"SELECT {NewId(oracle)}, CURRENT_TIMESTAMP, 'system', 'ProfileChanged', p.id, p.name, NULL, '-{View} {DownTag}' " +
            $"FROM profile p WHERE p.id IN ({Latest(UpTag)}) AND {Has("p.id")}");
        migrationBuilder.Sql($"DELETE FROM profile_permission WHERE permission = '{View}' AND profile_id IN ({Latest(DownTag)})");
    }

    /// <summary>The Profiles whose latest "system" row of this migration carries <paramref name="tag"/>.</summary>
    private static string Latest(string tag) =>
        $"SELECT m.profile_id FROM access_change m WHERE m.changed_by = 'system' AND m.detail LIKE '%{tag}' " +
        "AND NOT EXISTS (SELECT 1 FROM access_change n WHERE n.profile_id = m.profile_id AND n.changed_by = 'system' " +
        $"AND (n.detail LIKE '%{UpTag}' OR n.detail LIKE '%{DownTag}') AND n.occurred_at > m.occurred_at)";

    private static string Has(string profileId) =>
        $"EXISTS (SELECT 1 FROM profile_permission h WHERE h.profile_id = {profileId} AND h.permission = '{View}')";

    private static string NewId(bool oracle) => oracle ? "SYS_GUID()" : "gen_random_uuid()";
}
