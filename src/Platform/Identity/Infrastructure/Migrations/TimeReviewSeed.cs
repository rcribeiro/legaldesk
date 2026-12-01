#nullable enable

using Microsoft.EntityFrameworkCore.Migrations;

namespace LegalDesk.Platform.Identity.Infrastructure.Migrations;

/// <summary>
/// The review-by-Matter Permissions' built-in grants (ADR-0053 §3; docs/specs/time-review-by-matter.md §3.10, accepted by the
/// product owner on 2026-12-01): the billing and review-edit Permissions to Sócio revisor, and <c>time-entries.view-all</c> to
/// Administrador de faturamento. <c>time-entries.billing-review-any</c> goes to no built-in Profile (the Administrator has
/// every Permission). Applied by the <c>TimeReviewPermissions</c> migration on both databases. <b>Frozen:</b> never edit once
/// released.
/// <para>
/// As <see cref="TeamReviewSeed"/>: grants touch built-in Profiles only (by <c>built_in_key</c>) and only add what is missing;
/// each Profile that gets something gets one <c>access_change</c> row by "system" first, tagged <see cref="UpTag"/>, and exactly
/// what it records is then granted. <c>Down</c> appends a compensating row tagged <see cref="DownTag"/> and removes exactly that.
/// </para>
/// </summary>
internal static class TimeReviewSeed
{
    internal const string UpTag = "(time-review-2026-12-01)";
    internal const string DownTag = "(time-review-2026-12-01-undone)";

    private static readonly (string Key, string[] Permissions)[] Grants =
    [
        ("partner", ["time-entries.billing-review", "time-entries.edit-billable-time", "time-entries.edit-narrative",
            "time-entries.transfer", "time-entries.edit-day", "time-entries.record-on-review"]),
        ("billing-admin", ["time-entries.view-all"]),
    ];

    public static void Up(MigrationBuilder migrationBuilder, bool oracle)
    {
        foreach (var (key, permissions) in Grants)
        {
            var parts = permissions.Select(x => (Test: "NOT " + Has("p.id", x), Token: "+" + x)).ToList();
            migrationBuilder.Sql(
                "INSERT INTO access_change (id, occurred_at, changed_by, kind, profile_id, profile_name, login, detail) " +
                $"SELECT {NewId(oracle)}, CURRENT_TIMESTAMP, 'system', 'ProfileChanged', p.id, p.name, NULL, {Detail(parts, UpTag)} " +
                $"FROM profile p WHERE p.built_in_key = '{key}' AND p.all_permissions = {No(oracle)} AND ({string.Join(" OR ", parts.Select(x => x.Test))})");
            foreach (var permission in permissions)
            {
                migrationBuilder.Sql(
                    $"INSERT INTO profile_permission (profile_id, permission) SELECT p.id, '{permission}' FROM profile p " +
                    $"WHERE p.id IN ({Recorded(key, UpTag, "+" + permission)}) AND NOT {Has("p.id", permission)}");
            }

            // A Tenant Admin editing the Profile meanwhile gets a conflict instead of overwriting the grant unseen.
            migrationBuilder.Sql($"UPDATE profile SET version = version + 1 WHERE id IN ({Recorded(key, UpTag, null)})");
        }
    }

    public static void Down(MigrationBuilder migrationBuilder, bool oracle)
    {
        foreach (var (key, permissions) in Grants)
        {
            var parts = permissions.Select(x => (Test: $"u.detail LIKE '%+{x} %' AND {Has("p.id", x)}", Token: "-" + x)).ToList();
            migrationBuilder.Sql(
                "INSERT INTO access_change (id, occurred_at, changed_by, kind, profile_id, profile_name, login, detail) " +
                $"SELECT {NewId(oracle)}, CURRENT_TIMESTAMP, 'system', 'ProfileChanged', p.id, p.name, NULL, {Detail(parts, DownTag)} " +
                $"FROM profile p JOIN access_change u ON u.profile_id = p.id WHERE u.id IN ({Recorded(key, UpTag, null, "m.id")})");
            foreach (var permission in permissions)
            {
                migrationBuilder.Sql(
                    $"DELETE FROM profile_permission WHERE permission = '{permission}' AND profile_id IN ({Recorded(key, DownTag, "-" + permission)})");
            }

            migrationBuilder.Sql($"UPDATE profile SET version = version + 1 WHERE id IN ({Recorded(key, DownTag, null)})");
        }
    }

    private static string Has(string profileId, string permission) =>
        $"EXISTS (SELECT 1 FROM profile_permission pp WHERE pp.profile_id = {profileId} AND pp.permission = '{permission}')";

    /// <summary>The detail: the tokens whose test holds, then the tag.</summary>
    private static string Detail(IEnumerable<(string Test, string Token)> parts, string tag) =>
        string.Concat(parts.Select(x => $"CASE WHEN {x.Test} THEN '{x.Token} ' ELSE '' END || ")) + $"'{tag}'";

    /// <summary>The built-in Profile <paramref name="key"/> when this migration's newest row with <paramref name="tag"/> for it records <paramref name="token"/>.</summary>
    /// <remarks>Selects <paramref name="column"/>; a second Down finds its own newer row, so it writes and removes nothing.</remarks>
    private static string Recorded(string key, string tag, string? token, string column = "m.profile_id") =>
        $"SELECT {column} FROM access_change m WHERE m.changed_by = 'system' AND m.detail LIKE '%{tag}' " +
        (token is null ? "" : $"AND m.detail LIKE '%{token} %' ") +
        $"AND m.profile_id IN (SELECT id FROM profile WHERE built_in_key = '{key}') " +
        $"AND NOT EXISTS (SELECT 1 FROM access_change n WHERE n.profile_id = m.profile_id AND n.changed_by = 'system' " +
        $"AND (n.detail LIKE '%{UpTag}' OR n.detail LIKE '%{DownTag}') AND n.occurred_at > m.occurred_at)";

    private static string NewId(bool oracle) => oracle ? "SYS_GUID()" : "gen_random_uuid()";

    private static string No(bool oracle) => oracle ? "0" : "FALSE";

}
