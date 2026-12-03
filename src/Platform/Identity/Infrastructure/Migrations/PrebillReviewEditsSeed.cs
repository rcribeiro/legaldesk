#nullable enable

using Microsoft.EntityFrameworkCore.Migrations;

namespace LegalDesk.Platform.Identity.Infrastructure.Migrations;

/// <summary>
/// The Pre-bill review edits' built-in grants (docs/specs/prebill-review.md §3.13, plan step 8; owner default O5): the new
/// <c>time-entries.change-activity-type</c> to Sócio revisor, and to Faturista and Administrador de faturamento the time-entry review
/// actions a billing clerk makes on a Pre-bill for the partners (LegalDesk 12 grants them on <c>PreFaturaView</c>): mark reviewed,
/// Billable Time, Narrative, transfer, day, record on review and Activity Type (the transfer and record actions on the Pre-bill come
/// with plan step 9; without a Matter route these Profiles use none of them outside a Pre-bill). The Administrator has every
/// Permission. Applied by the <c>GrantPrebillReviewEdits</c> migration on both databases. <b>Frozen:</b> never edit once released.
/// <para>
/// As <see cref="TimeReviewSeed"/>: grants touch built-in Profiles only (by <c>built_in_key</c>) and only add what is missing;
/// each Profile that gets something gets one <c>access_change</c> row by "system" first, tagged <see cref="UpTag"/>, and exactly
/// what it records is then granted. <c>Down</c> appends a compensating row tagged <see cref="DownTag"/> and removes exactly that.
/// </para>
/// </summary>
internal static class PrebillReviewEditsSeed
{
    internal const string UpTag = "(prebill-review-edits-2026-12-03)";
    internal const string DownTag = "(prebill-review-edits-2026-12-03-undone)";

    private static readonly (string Key, string[] Permissions)[] Grants =
    [
        ("partner", ["time-entries.change-activity-type"]),
        ("billing-clerk", ["time-entries.billing-review", "time-entries.edit-billable-time", "time-entries.edit-narrative", "time-entries.transfer",
            "time-entries.edit-day", "time-entries.record-on-review", "time-entries.change-activity-type"]),
        ("billing-admin", ["time-entries.billing-review", "time-entries.edit-billable-time", "time-entries.edit-narrative", "time-entries.transfer",
            "time-entries.edit-day", "time-entries.record-on-review", "time-entries.change-activity-type"]),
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
