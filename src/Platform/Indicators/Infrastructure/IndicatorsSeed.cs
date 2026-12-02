using LegalDesk.Platform.Indicators.Contracts;
using LegalDesk.Platform.Indicators.Domain;
using Microsoft.EntityFrameworkCore.Migrations;

namespace LegalDesk.Platform.Indicators.Infrastructure;

/// <summary>
/// What every Tenant starts with (docs/specs/billing-methods-m3b.md §3.5), written by the <c>Indicators</c> migration on both
/// databases. <b>Frozen:</b> never edit once released; a change is a new migration.
/// <list type="bullet">
/// <item>Currencies by their ISO code: BRL, USD and EUR active (the PTAX import reads the active ones), the others inactive.</item>
/// <item>The SGS indices IPCA (433), INPC (188), IGP-M (189) and IGP-DI (190), monthly % change.</item>
/// <item>The stamp row, and <c>indicators.manage</c> for the built-in Faturista, Administrador de faturamento and Administrador
/// financeiro (a Profiles history row by "system" first, as every grant).</item>
/// </list>
/// </summary>
internal static class IndicatorsSeed
{
    private const string Manage = "indicators.manage";
    private const string Tag = "(indicators-2026-12-02)";
    private static readonly DateTimeOffset At = new(2026, 12, 2, 0, 0, 0, TimeSpan.Zero);

    private static readonly (string Code, string Name, string Symbol, int Decimals, bool Active)[] Currencies =
    [
        ("BRL", "Real", "R$", 2, true), ("USD", "Dólar americano", "US$", 2, true), ("EUR", "Euro", "€", 2, true),
        ("GBP", "Libra esterlina", "£", 2, false), ("CHF", "Franco suíço", "CHF", 2, false), ("JPY", "Iene", "¥", 0, false),
        ("CAD", "Dólar canadense", "C$", 2, false), ("ARS", "Peso argentino", "AR$", 2, false), ("CLP", "Peso chileno", "CLP$", 0, false),
        ("MXN", "Peso mexicano", "MX$", 2, false),
    ];

    private static readonly (Guid Id, string Code, string Name, int Series)[] Indexes =
    [
        (new("0193a1c0-0000-7000-8000-000000000433"), "IPCA", "IPCA (IBGE)", 433),
        (new("0193a1c0-0000-7000-8000-000000000188"), "INPC", "INPC (IBGE)", 188),
        (new("0193a1c0-0000-7000-8000-000000000189"), "IGPM", "IGP-M (FGV)", 189),
        (new("0193a1c0-0000-7000-8000-000000000190"), "IGPDI", "IGP-DI (FGV)", 190),
    ];

    public static void Up(MigrationBuilder migrationBuilder, bool oracle)
    {
        string N(string name) => oracle ? name.ToUpperInvariant() : name; // PortableTable's convention
        string[] Ns(params string[] names) => names.Select(N).ToArray();
        foreach (var c in Currencies)
        {
            migrationBuilder.InsertData(N("currency"),
                Ns("code", "iso_code", "name", "symbol", "decimals", "active", "updated_by", "updated_at", "version"),
                [c.Code, c.Code, c.Name, c.Symbol, c.Decimals, c.Active, "system", At, 0]);
        }

        foreach (var i in Indexes)
        {
            migrationBuilder.InsertData(N("correction_index"),
                Ns("id", "code", "name", "kind", "source", "series_code", "active", "updated_by", "updated_at", "version"),
                [i.Id, i.Code, i.Name, nameof(CorrectionIndexKind.MonthlyPercent), nameof(IndexSource.BcbSgs), i.Series, true, "system", At, 0]);
        }

        migrationBuilder.InsertData(N("indicator_stamp"), Ns("id", "stamp_value"), [IndicatorStamp.SingleId, 0L]);

        var newId = oracle ? "SYS_GUID()" : "gen_random_uuid()";
        var no = oracle ? "0" : "FALSE";
        const string Profiles = "('billing-clerk', 'billing-admin', 'finance-admin')";
        var has = $"EXISTS (SELECT 1 FROM profile_permission h WHERE h.profile_id = p.id AND h.permission = '{Manage}')";
        migrationBuilder.Sql(
            "INSERT INTO access_change (id, occurred_at, changed_by, kind, profile_id, profile_name, login, detail) " +
            $"SELECT {newId}, CURRENT_TIMESTAMP, 'system', 'ProfileChanged', p.id, p.name, NULL, '+{Manage} {Tag}' " +
            $"FROM profile p WHERE p.built_in_key IN {Profiles} AND p.all_permissions = {no} AND NOT {has}");
        migrationBuilder.Sql(
            $"INSERT INTO profile_permission (profile_id, permission) SELECT p.id, '{Manage}' FROM profile p " +
            $"WHERE p.built_in_key IN {Profiles} AND p.all_permissions = {no} AND NOT {has}");
    }

    public static void Down(MigrationBuilder migrationBuilder) =>
        migrationBuilder.Sql($"DELETE FROM profile_permission WHERE permission = '{Manage}'");
}
