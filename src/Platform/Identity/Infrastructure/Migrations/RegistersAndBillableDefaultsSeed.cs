#nullable enable

using Microsoft.EntityFrameworkCore.Migrations;

namespace LegalDesk.Platform.Identity.Infrastructure.Migrations;

/// <summary>
/// The product owner's 2026-11-30 defaults (ADR-0036 §8, amendment): only the Administrador de faturamento and the Faturista
/// register Clients and Matters, and <c>time-entries.set-billable</c> goes to the Administrador de faturamento, the Faturista and
/// the Sócio revisor. Applied by the <c>RegistersAndBillableDefaults</c> migration on both databases. <b>Frozen:</b> never edit
/// once released.
/// <para>
/// It touches only built-in Profiles (by <c>built_in_key</c>), never a Tenant's own. Revocations and descriptions apply only to a
/// Profile nobody has edited since it shipped (<c>updated_by = 'system'</c>; a Tenant Admin's save records their sign-in): a
/// customised Profile keeps what the Tenant chose. Grants apply where missing, as earlier grant migrations do. A Permission is
/// revoked only if granted, and a description replaced only if it is still the shipped text.
/// </para>
/// <para>
/// What it changes on each Profile is first recorded as one <c>access_change</c> row by "system" (the Profiles history), tagged
/// <see cref="UpTag"/>; the changes are then made from that row. <c>Down</c> appends a compensating row tagged
/// <see cref="DownTag"/> with the inverse of what is still in place, then makes those changes from it: the history stays
/// append-only, and Down undoes exactly what Up did, and only that.
/// </para>
/// </summary>
internal static class RegistersAndBillableDefaultsSeed
{
    private const string ClientsEdit = "clients.edit";
    private const string MattersEdit = "matters.edit";
    private const string SetBillable = "time-entries.set-billable";
    private const string DescriptionToken = "(description)";

    /// <summary>Ends the detail of the history row Up writes; the Profiles history shows it translated.</summary>
    internal const string UpTag = "(defaults-2026-11-30)";

    /// <summary>Ends the detail of the compensating row Down writes.</summary>
    internal const string DownTag = "(defaults-2026-11-30-undone)";

    private sealed record Change(string Key, string[] Revoke, string[] Grant, (string Old, string New)? Description = null);

    private static readonly Change[] Changes =
    [
        new("partner", [ClientsEdit, MattersEdit], [SetBillable],
            ("Cadastra clientes e casos, lança as próprias horas, vê as horas de todos e altera o profissional revisado. Sujeito às regras de lançamento.",
             "Lança as próprias horas, vê as horas de todos, altera o profissional revisado e define se as horas são cobráveis. Consulta clientes e casos. Sujeito às regras de lançamento.")),
        new("lawyer", [ClientsEdit, MattersEdit], [],
            ("Cadastra clientes e casos e lança as próprias horas, sujeito às regras de lançamento. Perfil de quem ainda não tem perfil.",
             "Lança as próprias horas, sujeito às regras de lançamento, e consulta clientes e casos. Perfil de quem ainda não tem perfil.")),
        new("paralegal", [ClientsEdit, MattersEdit], [],
            ("Cadastra clientes e casos e lança as próprias horas, sujeito às regras de lançamento.",
             "Lança as próprias horas, sujeito às regras de lançamento, e consulta clientes e casos.")),
        new("trainee", [ClientsEdit, MattersEdit], []),
        new("secretary", [ClientsEdit, MattersEdit], [],
            ("Cadastra clientes e casos e lança horas para outros profissionais (por exemplo, para um sócio), sujeito às regras de lançamento.",
             "Lança horas para outros profissionais (por exemplo, para um sócio), sujeito às regras de lançamento, e consulta clientes e casos.")),
        new("billing-clerk", [], [ClientsEdit, MattersEdit, SetBillable],
            ("Vê e corrige as horas de todos, altera o profissional revisado e não está sujeito às regras de caso encerrado, período fechado e limite diário.",
             "Cadastra clientes e casos, vê e corrige as horas de todos, define se são cobráveis, altera o profissional revisado e não está sujeito às regras de caso encerrado, período fechado e limite diário.")),
        new("billing-admin", [], [SetBillable],
            ("Mantém os cadastros do faturamento: clientes, casos, regras de faturamento, tabelas de honorários e e-billing. Não lança nem revisa horas de outros.",
             "Mantém os cadastros do faturamento: clientes, casos, regras de faturamento, tabelas de honorários e e-billing, e pode definir se as horas são cobráveis. Não lança horas de outros.")),
    ];

    public static void Up(MigrationBuilder migrationBuilder, bool oracle)
    {
        const string Pristine = "p.updated_by = 'system'";
        foreach (var c in Changes)
        {
            // 1. Record what will change on this Profile, as it stands now. No row when nothing applies (or no such Profile).
            var parts = c.Revoke.Select(p => (Test: $"{Pristine} AND {Has("p.id", p)}", Token: "-" + p))
                .Concat(c.Grant.Select(p => (Test: "NOT " + Has("p.id", p), Token: "+" + p)))
                .Concat(c.Description is { } d ? [(Test: $"{Pristine} AND p.description = {Text(d.Old, oracle)}", Token: DescriptionToken)] : [])
                .ToList();
            migrationBuilder.Sql(
                "INSERT INTO access_change (id, occurred_at, changed_by, kind, profile_id, profile_name, login, detail) " +
                $"SELECT {NewId(oracle)}, CURRENT_TIMESTAMP, 'system', 'ProfileChanged', p.id, p.name, NULL, {Detail(parts, UpTag)} " +
                $"FROM profile p WHERE p.built_in_key = '{c.Key}' AND p.all_permissions = {No(oracle)} " +
                $"AND ({string.Join(" OR ", parts.Select(x => x.Test))})");

            // 2. Make exactly the recorded changes.
            foreach (var permission in c.Revoke)
            {
                migrationBuilder.Sql($"DELETE FROM profile_permission WHERE permission = '{permission}' AND profile_id IN ({Latest(c, UpTag, "-" + permission)})");
            }

            foreach (var permission in c.Grant)
            {
                migrationBuilder.Sql(
                    $"INSERT INTO profile_permission (profile_id, permission) SELECT p.id, '{permission}' FROM profile p " +
                    $"WHERE p.id IN ({Latest(c, UpTag, "+" + permission)}) AND NOT {Has("p.id", permission)}");
            }

            if (c.Description is { } text)
            {
                migrationBuilder.Sql($"UPDATE profile SET description = {Text(text.New, oracle)} WHERE id IN ({Latest(c, UpTag, DescriptionToken)})");
            }

            // 3. A Tenant Admin editing the Profile meanwhile gets a conflict instead of overwriting the change unseen. updated_by
            // stays: it is how a later run tells a Profile a Tenant Admin has customised.
            migrationBuilder.Sql(
                $"UPDATE profile SET version = version + 1 WHERE id IN ({Latest(c, UpTag, null)})");
        }
    }

    public static void Down(MigrationBuilder migrationBuilder, bool oracle)
    {
        foreach (var c in Changes)
        {
            // 1. The compensating row: the inverse of what Up's row recorded and is still in place on a Profile that still exists.
            const string Up = "u.detail";
            var parts = c.Revoke.Select(p => (Test: $"{Up} LIKE '%-{p}%' AND NOT {Has("p.id", p)}", Token: "+" + p))
                .Concat(c.Grant.Select(p => (Test: $"{Up} LIKE '%+{p}%' AND {Has("p.id", p)}", Token: "-" + p)))
                .Concat(c.Description is { } d
                    ? [(Test: $"{Up} LIKE '%{DescriptionToken}%' AND p.description = {Text(d.New, oracle)}", Token: DescriptionToken)]
                    : [])
                .ToList();
            migrationBuilder.Sql(
                "INSERT INTO access_change (id, occurred_at, changed_by, kind, profile_id, profile_name, login, detail) " +
                $"SELECT {NewId(oracle)}, CURRENT_TIMESTAMP, 'system', 'ProfileChanged', p.id, p.name, NULL, {Detail(parts, DownTag)} " +
                $"FROM profile p JOIN access_change u ON u.profile_id = p.id WHERE u.id IN ({Latest(c, UpTag, null, "m.id")})");

            // 2. Make exactly the changes it records.
            foreach (var permission in c.Revoke)
            {
                migrationBuilder.Sql(
                    $"INSERT INTO profile_permission (profile_id, permission) SELECT p.id, '{permission}' FROM profile p " +
                    $"WHERE p.id IN ({Latest(c, DownTag, "+" + permission)}) AND NOT {Has("p.id", permission)}");
            }

            foreach (var permission in c.Grant)
            {
                migrationBuilder.Sql($"DELETE FROM profile_permission WHERE permission = '{permission}' AND profile_id IN ({Latest(c, DownTag, "-" + permission)})");
            }

            if (c.Description is { } text)
            {
                migrationBuilder.Sql(
                    $"UPDATE profile SET description = {Text(text.Old, oracle)} WHERE description = {Text(text.New, oracle)} AND id IN ({Latest(c, DownTag, DescriptionToken)})");
            }

            migrationBuilder.Sql(
                $"UPDATE profile SET version = version + 1 WHERE id IN ({Latest(c, DownTag, null)})");
        }
    }

    private static string Has(string profileId, string permission) =>
        $"EXISTS (SELECT 1 FROM profile_permission pp WHERE pp.profile_id = {profileId} AND pp.permission = '{permission}')";

    /// <summary>The detail: the tokens whose test holds, then the tag.</summary>
    private static string Detail(IEnumerable<(string Test, string Token)> parts, string tag) =>
        string.Concat(parts.Select(x => $"CASE WHEN {x.Test} THEN '{x.Token} ' ELSE '' END || ")) + $"'{tag}'";

    /// <summary>
    /// The newest of this migration's history rows for the Profile, when it carries <paramref name="tag"/> (and
    /// <paramref name="token"/>, if given): the row Up or Down just wrote, or, for Down, the Up row not yet undone. Selects
    /// <paramref name="column"/> (the Profile's id by default).
    /// </summary>
    private static string Latest(Change c, string tag, string? token, string column = "m.profile_id") =>
        $"SELECT {column} FROM access_change m WHERE m.changed_by = 'system' AND m.detail LIKE '%{tag}' " +
        (token is null ? "" : $"AND m.detail LIKE '%{token}%' ") +
        $"AND m.profile_id IN (SELECT id FROM profile WHERE built_in_key = '{c.Key}') " +
        $"AND NOT EXISTS (SELECT 1 FROM access_change n WHERE n.profile_id = m.profile_id AND n.changed_by = 'system' " +
        $"AND (n.detail LIKE '%{UpTag}' OR n.detail LIKE '%{DownTag}') AND n.occurred_at > m.occurred_at)";

    private static string NewId(bool oracle) => oracle ? "SYS_GUID()" : "gen_random_uuid()";

    private static string No(bool oracle) => oracle ? "0" : "FALSE";

    /// <summary>A constant text literal (no user input reaches this SQL); national characters on Oracle (NVARCHAR2).</summary>
    private static string Text(string value, bool oracle) => (oracle ? "N'" : "'") + value.Replace("'", "''", StringComparison.Ordinal) + "'";
}
