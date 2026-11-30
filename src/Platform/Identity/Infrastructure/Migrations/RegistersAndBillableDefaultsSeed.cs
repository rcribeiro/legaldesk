#nullable enable

using Microsoft.EntityFrameworkCore.Migrations;

namespace LegalDesk.Platform.Identity.Infrastructure.Migrations;

/// <summary>
/// The product owner's 2026-11-30 defaults (ADR-0036 §8, amendment): only the Administrador de faturamento and the Faturista
/// register Clients and Matters, and <c>time-entries.set-billable</c> goes to the Administrador de faturamento, the Faturista and
/// the Sócio revisor. Applied by the <c>RegistersAndBillableDefaults</c> migration on both databases. <b>Frozen:</b> never edit
/// once released.
/// <para>
/// It touches only built-in Profiles (by <c>built_in_key</c>), never a Tenant's own, and only where the Profile still is as
/// shipped: a Permission is revoked only if granted, granted only if missing, and a description replaced only if it is still
/// the shipped text. What it changed on each Profile is recorded first as one <c>access_change</c> row (the Profiles history),
/// with a fixed id per Profile; the changes are then made from that row, and <c>Down</c> reads it back to undo exactly those
/// changes, and only those, before removing it.
/// </para>
/// </summary>
internal static class RegistersAndBillableDefaultsSeed
{
    private const string ClientsEdit = "clients.edit";
    private const string MattersEdit = "matters.edit";
    private const string SetBillable = "time-entries.set-billable";
    private const string DescriptionToken = "(description)";

    private sealed record Change(Guid Marker, string Key, string[] Revoke, string[] Grant, (string Old, string New)? Description = null);

    private static readonly Change[] Changes =
    [
        new(new("0192b5c0-0001-7000-8000-000000000002"), "partner", [ClientsEdit, MattersEdit], [SetBillable],
            ("Cadastra clientes e casos, lança as próprias horas, vê as horas de todos e altera o profissional revisado. Sujeito às regras de lançamento.",
             "Lança as próprias horas, vê as horas de todos, altera o profissional revisado e define se as horas são cobráveis. Consulta clientes e casos. Sujeito às regras de lançamento.")),
        new(new("0192b5c0-0001-7000-8000-000000000003"), "lawyer", [ClientsEdit, MattersEdit], [],
            ("Cadastra clientes e casos e lança as próprias horas, sujeito às regras de lançamento. Perfil de quem ainda não tem perfil.",
             "Lança as próprias horas, sujeito às regras de lançamento, e consulta clientes e casos. Perfil de quem ainda não tem perfil.")),
        new(new("0192b5c0-0001-7000-8000-000000000004"), "paralegal", [ClientsEdit, MattersEdit], [],
            ("Cadastra clientes e casos e lança as próprias horas, sujeito às regras de lançamento.",
             "Lança as próprias horas, sujeito às regras de lançamento, e consulta clientes e casos.")),
        new(new("0192b5c0-0001-7000-8000-000000000005"), "trainee", [ClientsEdit, MattersEdit], []),
        new(new("0192b5c0-0001-7000-8000-000000000006"), "secretary", [ClientsEdit, MattersEdit], [],
            ("Cadastra clientes e casos e lança horas para outros profissionais (por exemplo, para um sócio), sujeito às regras de lançamento.",
             "Lança horas para outros profissionais (por exemplo, para um sócio), sujeito às regras de lançamento, e consulta clientes e casos.")),
        new(new("0192b5c0-0001-7000-8000-000000000007"), "billing-clerk", [], [ClientsEdit, MattersEdit, SetBillable],
            ("Vê e corrige as horas de todos, altera o profissional revisado e não está sujeito às regras de caso encerrado, período fechado e limite diário.",
             "Cadastra clientes e casos, vê e corrige as horas de todos, define se são cobráveis, altera o profissional revisado e não está sujeito às regras de caso encerrado, período fechado e limite diário.")),
        new(new("0192b5c0-0001-7000-8000-000000000009"), "billing-admin", [], [SetBillable]),
    ];

    public static void Up(MigrationBuilder migrationBuilder, bool oracle)
    {
        foreach (var c in Changes)
        {
            // 1. Record what will change on this Profile, as it stands now. No row when nothing applies (or no such Profile).
            var parts = c.Revoke.Select(p => (Test: Has(p), Token: "-" + p))
                .Concat(c.Grant.Select(p => (Test: "NOT " + Has(p), Token: "+" + p)))
                .Concat(c.Description is { } d ? [(Test: $"p.description = {Text(d.Old, oracle)}", Token: DescriptionToken)] : [])
                .ToList();
            var detail = string.Join(" || ", parts.Select(x => $"CASE WHEN {x.Test} THEN '{x.Token} ' ELSE '' END"));
            migrationBuilder.Sql(
                "INSERT INTO access_change (id, occurred_at, changed_by, kind, profile_id, profile_name, login, detail) " +
                $"SELECT {Id(c.Marker, oracle)}, CURRENT_TIMESTAMP, 'system', 'ProfileChanged', p.id, p.name, NULL, TRIM({detail}) " +
                $"FROM profile p WHERE p.built_in_key = '{c.Key}' AND p.all_permissions = {No(oracle)} " +
                $"AND ({string.Join(" OR ", parts.Select(x => x.Test))})");

            // 2. Make exactly the recorded changes.
            foreach (var permission in c.Revoke)
            {
                migrationBuilder.Sql(
                    $"DELETE FROM profile_permission WHERE permission = '{permission}' AND profile_id IN ({Marked(c, "-" + permission, oracle)})");
            }

            foreach (var permission in c.Grant)
            {
                migrationBuilder.Sql(
                    $"INSERT INTO profile_permission (profile_id, permission) SELECT m.profile_id, '{permission}' FROM access_change m " +
                    $"WHERE m.id = {Id(c.Marker, oracle)} AND m.detail LIKE '%+{permission}%'");
            }

            if (c.Description is { } text)
            {
                migrationBuilder.Sql(
                    $"UPDATE profile SET description = {Text(text.New, oracle)} WHERE id IN ({Marked(c, DescriptionToken, oracle)})");
            }

            // 3. A Tenant Admin editing the Profile meanwhile gets a conflict instead of overwriting the change unseen.
            migrationBuilder.Sql(
                $"UPDATE profile SET version = version + 1, updated_by = 'system', updated_at = CURRENT_TIMESTAMP WHERE id IN ({Marked(c, null, oracle)})");
        }
    }

    public static void Down(MigrationBuilder migrationBuilder, bool oracle)
    {
        foreach (var c in Changes)
        {
            foreach (var permission in c.Revoke)
            {
                migrationBuilder.Sql(
                    $"INSERT INTO profile_permission (profile_id, permission) SELECT m.profile_id, '{permission}' FROM access_change m " +
                    $"WHERE m.id = {Id(c.Marker, oracle)} AND m.detail LIKE '%-{permission}%' " +
                    $"AND NOT EXISTS (SELECT 1 FROM profile_permission pp WHERE pp.profile_id = m.profile_id AND pp.permission = '{permission}')");
            }

            foreach (var permission in c.Grant)
            {
                migrationBuilder.Sql(
                    $"DELETE FROM profile_permission WHERE permission = '{permission}' AND profile_id IN ({Marked(c, "+" + permission, oracle)})");
            }

            if (c.Description is { } text)
            {
                // Only while it is still the text this migration wrote: a description the Tenant changed since stays.
                migrationBuilder.Sql(
                    $"UPDATE profile SET description = {Text(text.Old, oracle)} " +
                    $"WHERE description = {Text(text.New, oracle)} AND id IN ({Marked(c, DescriptionToken, oracle)})");
            }

            migrationBuilder.Sql(
                $"UPDATE profile SET version = version + 1, updated_by = 'system', updated_at = CURRENT_TIMESTAMP WHERE id IN ({Marked(c, null, oracle)})");
            migrationBuilder.Sql($"DELETE FROM access_change WHERE id = {Id(c.Marker, oracle)}");
        }
    }

    private static string Has(string permission) =>
        $"EXISTS (SELECT 1 FROM profile_permission pp WHERE pp.profile_id = p.id AND pp.permission = '{permission}')";

    /// <summary>The Profile this change's history row names, if the row records <paramref name="token"/> (any change when null).</summary>
    private static string Marked(Change c, string? token, bool oracle) =>
        $"SELECT m.profile_id FROM access_change m WHERE m.id = {Id(c.Marker, oracle)}" + (token is null ? "" : $" AND m.detail LIKE '%{token}%'");

    private static string Id(Guid id, bool oracle) => oracle ? $"HEXTORAW('{Convert.ToHexString(id.ToByteArray())}')" : $"'{id}'";

    private static string No(bool oracle) => oracle ? "0" : "FALSE";

    /// <summary>A constant text literal (no user input reaches this SQL); national characters on Oracle (NVARCHAR2).</summary>
    private static string Text(string value, bool oracle) => (oracle ? "N'" : "'") + value.Replace("'", "''", StringComparison.Ordinal) + "'";
}
