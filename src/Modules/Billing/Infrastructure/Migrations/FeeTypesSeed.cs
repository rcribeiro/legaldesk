using Microsoft.EntityFrameworkCore.Migrations;

namespace LegalDesk.Modules.Billing.Infrastructure.Migrations;

/// <summary>
/// The <c>FeeTypes</c> migration's data, on both databases. <b>Frozen:</b> never edit once released.
/// <list type="bullet">
/// <item>One Fee Type per billing method (ADR-0045 §8), so a new Tenant can name its arrangements from day one. The Tenant renames
/// or deactivates them; the Pre-load adds the legacy ones by legacy key.</item>
/// <item>The <c>billing-arrangements.fee-types</c> Permission for the built-in Administrador de faturamento, if the Tenant still
/// has it (ADR-0036 §10: a module grants its Permission family in the migration that introduces it).</item>
/// </list>
/// </summary>
internal static class FeeTypesSeed
{
    /// <summary>The seeded hourly Fee Type: a Matter's own Billing Arrangement starts with it while it is active.</summary>
    public static readonly Guid Hourly = new("0193a1f0-0000-7000-8000-000000000001");

    private static readonly (Guid Id, string Code, string Method, string Name, string NameEn, string NameEs)[] Types =
    [
        (Hourly, "HORA", "Hourly", "Hora", "Hourly", "Por hora"),
        (new("0193a1f0-0000-7000-8000-000000000002"), "HORA-LG", "HourlyOverallCap", "Hora – limite geral", "Hourly with an overall cap", "Por hora con tope general"),
        (new("0193a1f0-0000-7000-8000-000000000003"), "HORA-LF", "HourlyInvoiceCap", "Hora – limite por fatura", "Hourly with a per-invoice cap", "Por hora con tope por factura"),
        (new("0193a1f0-0000-7000-8000-000000000004"), "FIXO", "FixedInstalments", "Fixo – parcelado", "Flat fee in installments", "Honorario fijo en cuotas"),
        (new("0193a1f0-0000-7000-8000-000000000005"), "MISTO", "Mixed", "Fixo e hora – misto", "Flat fee plus hourly (mixed)", "Fijo más horas (mixto)"),
        (new("0193a1f0-0000-7000-8000-000000000006"), "MINIMO", "MinimumValue", "Valor mínimo", "Minimum fee", "Valor mínimo"),
        (new("0193a1f0-0000-7000-8000-000000000007"), "NCOBRAR", "NoCharge", "Não cobrar", "No charge", "Sin cargo"),
    ];

    private const string At = "2026-11-30 00:00:00";

    public const string FeeTypesPermission = "billing-arrangements.fee-types";

    public static void Up(MigrationBuilder migrationBuilder, bool oracle)
    {
        var at = oracle ? $"TIMESTAMP '{At} +00:00'" : $"TIMESTAMPTZ '{At}+00'";
        var yes = oracle ? "1" : "TRUE";
        var from = oracle ? " FROM DUAL" : "";
        foreach (var t in Types)
        {
            var id = oracle ? $"HEXTORAW('{Convert.ToHexString(t.Id.ToByteArray())}')" : $"'{t.Id}'";
            migrationBuilder.Sql(
                "INSERT INTO fee_type (id, code, name, name_en, name_es, name_search, method, active, created_by, created_at, updated_by, updated_at, version) " +
                $"SELECT {id}, '{t.Code}', {Text(t.Name, oracle)}, {Text(t.NameEn, oracle)}, {Text(t.NameEs, oracle)}, {Text(SearchKey(t.Name), oracle)}, " +
                $"'{t.Method}', {yes}, 'system', {at}, 'system', {at}, 0{from} " +
                $"WHERE NOT EXISTS (SELECT 1 FROM fee_type WHERE UPPER(code) = '{t.Code}')");
        }

        Grant(migrationBuilder, FeeTypesPermission);
    }

    public static void Down(MigrationBuilder migrationBuilder) =>
        migrationBuilder.Sql($"DELETE FROM profile_permission WHERE permission = '{FeeTypesPermission}'");

    /// <summary>Grants a Permission to the built-in Administrador de faturamento, if the Tenant still has it (ADR-0036 §10).</summary>
    public static void Grant(MigrationBuilder migrationBuilder, string permission) =>
        migrationBuilder.Sql(
            $"INSERT INTO profile_permission (profile_id, permission) SELECT id, '{permission}' FROM profile WHERE built_in_key = 'billing-admin' " +
            $"AND NOT EXISTS (SELECT 1 FROM profile_permission pp WHERE pp.profile_id = profile.id AND pp.permission = '{permission}')");

    /// <summary>ListText.SearchKey of the seeded names, written out so this frozen migration never changes with it.</summary>
    private static string SearchKey(string name) => name switch
    {
        "Hora" => "HORA",
        "Hora – limite geral" => "HORA – LIMITE GERAL",
        "Hora – limite por fatura" => "HORA – LIMITE POR FATURA",
        "Fixo – parcelado" => "FIXO – PARCELADO",
        "Fixo e hora – misto" => "FIXO E HORA – MISTO",
        "Valor mínimo" => "VALOR MINIMO",
        "Não cobrar" => "NAO COBRAR",
        _ => throw new ArgumentOutOfRangeException(nameof(name)),
    };

    /// <summary>A constant text literal (no user input reaches this SQL); national characters on Oracle (NVARCHAR2).</summary>
    private static string Text(string value, bool oracle) => (oracle ? "N'" : "'") + value.Replace("'", "''", StringComparison.Ordinal) + "'";
}
