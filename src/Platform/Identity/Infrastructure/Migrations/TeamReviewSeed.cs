#nullable enable

using Microsoft.EntityFrameworkCore.Migrations;

namespace LegalDesk.Platform.Identity.Infrastructure.Migrations;

/// <summary>
/// The product owner's 2026-12-01 decisions (ADR-0036 §11, docs/specs/access-by-permission.md): team review is a Permission of
/// its own (<c>time-entries.approve</c>, <c>.reject</c>, <c>.edit-team</c>, <c>.unlock-team-periods</c>; the Administrator has
/// every Permission, including <c>.unlock-own-periods</c>), and two built-in Profiles, Coordenador and Gerente jurídico. Applied
/// by the <c>TeamReviewPermissions</c> migration on both databases. <b>Frozen:</b> never edit once released.
/// <para>
/// New Profiles are inserted as <see cref="AdminProfilesSeed"/> does (a Tenant's own Profile with the same name keeps its name;
/// the built-in one gets " (LegalDesk)"; a Tenant that already has the key gets nothing). Grants touch built-in Profiles only
/// (by <c>built_in_key</c>) and only add what is missing: these keys are new, so nothing a Tenant chose is overwritten. Each
/// Profile that gets something gets one <c>access_change</c> row by "system" first, tagged <see cref="UpTag"/>, and exactly
/// what it records is then granted. <c>Down</c> appends a compensating row tagged <see cref="DownTag"/> and removes exactly
/// that; the new Profiles are deleted only while nobody holds them.
/// </para>
/// </summary>
internal static class TeamReviewSeed
{
    internal const string UpTag = "(team-review-2026-12-01)";
    internal const string DownTag = "(team-review-2026-12-01-undone)";

    private const string Approve = "time-entries.approve";
    private const string Reject = "time-entries.reject";
    private const string EditTeam = "time-entries.edit-team";
    private const string UnlockTeam = "time-entries.unlock-team-periods";

    private static readonly (Guid Id, string Key, string Name, string Description, string[] Permissions)[] NewProfiles =
    [
        (new("0192b5c0-0000-7000-8000-00000000000b"), "practice-group-leader", "Gerente jurídico",
            "Chefia uma área: lança as próprias horas, vê as horas de todos, aprova e recusa as horas de qualquer profissional, corrige as horas da equipe e desbloqueia períodos. Não vê dados de faturamento. Sujeito às regras de lançamento.",
            ["time-entries.record", "time-entries.view-all", "time-entries.approve-any", Approve, Reject, EditTeam, UnlockTeam,
             "time-entries.unlock-periods", "time-entries.manage-reclassification"]),
        (new("0192b5c0-0000-7000-8000-00000000000c"), "coordinator", "Coordenador",
            "Lidera uma equipe (grupo de trabalho): lança as próprias horas e aprova, recusa, corrige e desbloqueia as horas dos integrantes. Também para supervisores. Sujeito às regras de lançamento.",
            ["time-entries.record", Approve, Reject, EditTeam, UnlockTeam]),
    ];

    /// <summary>Grants to existing built-in Profiles (Spec §3.2): Sócio revisor reviews and corrects teams; Secretariado corrects the time of those it assists.</summary>
    private static readonly (string Key, string[] Permissions)[] Grants =
    [
        ("partner", [Approve, Reject, EditTeam, UnlockTeam]),
        ("secretary", [EditTeam]),
    ];

    private const string At = "2026-12-01 00:00:00";

    public static void Up(MigrationBuilder migrationBuilder, bool oracle)
    {
        foreach (var p in NewProfiles)
        {
            var name = Text(p.Name, oracle);
            var renamed = Text(p.Name + " (LegalDesk)", oracle);
            var nameKey = Text(p.Name.ToUpperInvariant(), oracle);
            var renamedKey = Text((p.Name + " (LegalDesk)").ToUpperInvariant(), oracle);
            var taken = $"EXISTS (SELECT 1 FROM profile WHERE name_key = {nameKey})";
            var id = oracle ? $"HEXTORAW('{Convert.ToHexString(p.Id.ToByteArray())}')" : $"'{p.Id}'";
            var at = oracle ? $"TIMESTAMP '{At} +00:00'" : $"TIMESTAMPTZ '{At}+00'";
            var from = oracle ? " FROM DUAL" : "";
            var created = $"NOT EXISTS (SELECT 1 FROM profile WHERE built_in_key = '{p.Key}')";

            // The history row first, only when the Profile is really created (the name it gets included).
            migrationBuilder.Sql(
                "INSERT INTO access_change (id, occurred_at, changed_by, kind, profile_id, profile_name, login, detail) " +
                $"SELECT {NewId(oracle)}, CURRENT_TIMESTAMP, 'system', 'ProfileCreated', {id}, CASE WHEN {taken} THEN {renamed} ELSE {name} END, NULL, " +
                $"'{string.Concat(p.Permissions.Select(x => "+" + x + " "))}{UpTag}'{from} WHERE {created}");
            migrationBuilder.Sql(
                "INSERT INTO profile (id, built_in_key, name, name_key, description, default_slot, all_permissions, created_by, created_at, updated_by, updated_at, version) " +
                $"SELECT {id}, '{p.Key}', CASE WHEN {taken} THEN {renamed} ELSE {name} END, CASE WHEN {taken} THEN {renamedKey} ELSE {nameKey} END, " +
                $"{Text(p.Description, oracle)}, NULL, {No(oracle)}, 'system', {at}, 'system', {at}, 0{from} WHERE {created}");
            foreach (var permission in p.Permissions)
            {
                migrationBuilder.Sql(
                    $"INSERT INTO profile_permission (profile_id, permission) SELECT p.id, '{permission}' FROM profile p WHERE p.built_in_key = '{p.Key}' " +
                    $"AND NOT {Has("p.id", permission)}");
            }
        }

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

        foreach (var p in NewProfiles)
        {
            var unheld = "NOT EXISTS (SELECT 1 FROM user_profile up WHERE up.profile_id = profile.id)";
            migrationBuilder.Sql(
                "INSERT INTO access_change (id, occurred_at, changed_by, kind, profile_id, profile_name, login, detail) " +
                $"SELECT {NewId(oracle)}, CURRENT_TIMESTAMP, 'system', 'ProfileDeleted', profile.id, profile.name, NULL, '{DownTag}' " +
                $"FROM profile WHERE built_in_key = '{p.Key}' AND {unheld}");
            migrationBuilder.Sql($"DELETE FROM profile_permission WHERE profile_id IN (SELECT id FROM profile WHERE built_in_key = '{p.Key}' AND {unheld})");
            migrationBuilder.Sql($"DELETE FROM profile WHERE built_in_key = '{p.Key}' AND {unheld}");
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

    /// <summary>A constant text literal (no user input reaches this SQL); national characters on Oracle (NVARCHAR2).</summary>
    private static string Text(string value, bool oracle) => (oracle ? "N'" : "'") + value.Replace("'", "''", StringComparison.Ordinal) + "'";
}
