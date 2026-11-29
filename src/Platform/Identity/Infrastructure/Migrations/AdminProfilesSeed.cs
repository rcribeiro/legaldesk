using Microsoft.EntityFrameworkCore.Migrations;

namespace LegalDesk.Platform.Identity.Infrastructure.Migrations;

/// <summary>
/// The Administrador de faturamento and Administrador financeiro built-in Profiles (ADR-0036 §10), added by the
/// <c>BillingAndFinanceAdminProfiles</c> migration on both databases. <b>Frozen:</b> never edit once released.
/// <para>
/// Raw SQL rather than InsertData, because a Tenant may already have a Profile of its own with the same name (names are unique
/// ignoring case): then the built-in one gets " (LegalDesk)" after its name, and the Tenant's Profile is left alone. A Tenant
/// that already has the built-in key (re-run) gets nothing.
/// </para>
/// </summary>
internal static class AdminProfilesSeed
{
    private static readonly (Guid Id, string Key, string Name, string Description, string[] Permissions)[] Profiles =
    [
        (new("0192b5c0-0000-7000-8000-000000000009"), "billing-admin", "Administrador de faturamento",
            "Mantém os cadastros do faturamento: clientes, casos, regras de faturamento, tabelas de honorários e e-billing. Não lança nem revisa horas de outros.",
            ["clients.edit", "clients.export-tax-ids", "matters.edit", "persons.merge", "activity-types.manage"]),
        (new("0192b5c0-0000-7000-8000-00000000000a"), "finance-admin", "Administrador financeiro",
            "Mantém os cadastros do financeiro: contas bancárias, contas financeiras, formas de pagamento, contas a pagar e a receber.",
            []),
    ];

    private const string At = "2026-11-30 00:00:00";

    public static void Up(MigrationBuilder migrationBuilder, bool oracle)
    {
        foreach (var p in Profiles)
        {
            var name = Text(p.Name, oracle);
            var renamed = Text(p.Name + " (LegalDesk)", oracle);
            var nameKey = Text(p.Name.ToUpperInvariant(), oracle);
            var renamedKey = Text((p.Name + " (LegalDesk)").ToUpperInvariant(), oracle);
            var taken = $"EXISTS (SELECT 1 FROM profile WHERE name_key = {nameKey})";
            var id = oracle ? $"HEXTORAW('{Convert.ToHexString(p.Id.ToByteArray())}')" : $"'{p.Id}'";
            var at = oracle ? $"TIMESTAMP '{At} +00:00'" : $"TIMESTAMPTZ '{At}+00'";
            var no = oracle ? "0" : "FALSE";
            var from = oracle ? " FROM DUAL" : "";
            migrationBuilder.Sql(
                "INSERT INTO profile (id, built_in_key, name, name_key, description, default_slot, all_permissions, created_by, created_at, updated_by, updated_at, version) " +
                $"SELECT {id}, '{p.Key}', CASE WHEN {taken} THEN {renamed} ELSE {name} END, CASE WHEN {taken} THEN {renamedKey} ELSE {nameKey} END, " +
                $"{Text(p.Description, oracle)}, NULL, {no}, 'system', {at}, 'system', {at}, 0{from} " +
                $"WHERE NOT EXISTS (SELECT 1 FROM profile WHERE built_in_key = '{p.Key}')");
            foreach (var permission in p.Permissions)
            {
                migrationBuilder.Sql(
                    $"INSERT INTO profile_permission (profile_id, permission) SELECT id, '{permission}' FROM profile WHERE built_in_key = '{p.Key}' " +
                    $"AND NOT EXISTS (SELECT 1 FROM profile_permission pp WHERE pp.profile_id = profile.id AND pp.permission = '{permission}')");
            }
        }
    }

    public static void Down(MigrationBuilder migrationBuilder)
    {
        foreach (var p in Profiles)
        {
            // Only while nobody holds it: a held Profile stays (the foreign key would refuse anyway).
            migrationBuilder.Sql(
                $"DELETE FROM profile_permission WHERE profile_id IN (SELECT id FROM profile WHERE built_in_key = '{p.Key}' " +
                "AND NOT EXISTS (SELECT 1 FROM user_profile up WHERE up.profile_id = profile.id))");
            migrationBuilder.Sql(
                $"DELETE FROM profile WHERE built_in_key = '{p.Key}' AND NOT EXISTS (SELECT 1 FROM user_profile up WHERE up.profile_id = profile.id)");
        }
    }

    /// <summary>A constant text literal (no user input reaches this SQL); national characters on Oracle (NVARCHAR2).</summary>
    private static string Text(string value, bool oracle) => (oracle ? "N'" : "'") + value.Replace("'", "''", StringComparison.Ordinal) + "'";
}
