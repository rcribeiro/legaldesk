using System.Globalization;
using System.Text.Json;
using LegalDesk.Modules.Legal.Application;
using LegalDesk.Modules.Legal.Domain;
using LegalDesk.Platform.Configuration.Contracts;
using LegalDesk.Platform.Migration.Contracts;

namespace LegalDesk.Modules.Legal.Preload;

/// <summary>
/// Pre-load of Legal's numbering settings (ADR-0049 §6, docs/specs/matter-numbering.md, "Pre-load mapping";
/// docs/legacy/billing-open-points-research.md §g). The scope comes from SISJURI's <c>NUMCASOCLI</c> when LegalDesk 12 runs
/// with SISJURI as back-office (<c>LD_BACKOFFICE = S</c>), otherwise from LegalDesk 12's <c>CODIGO_CASO_CLIENTE</c>; missing
/// means per Client. Typed codes are allowed (both systems let Users type them) and the format is <c>{client}/{number}</c>.
/// Runs before the Clients and Matters step, which writes each Matter Code with it and raises the counters. Until the Cutover
/// the legacy system is authoritative (ADR-0017): every run sets the three settings again. Reports carry preference names only.
/// </summary>
internal sealed class NumberingSettingsPreload(ITenantSettings settings, Microsoft.Extensions.Configuration.IConfiguration configuration) : IPreloadStep
{
    private const string BackOffice = "LD_BACKOFFICE";
    private const string PerClientLd = "CODIGO_CASO_CLIENTE";
    private const string PerClientSisjuri = "NUMCASOCLI";
    private const string MatterCeiling = "LACNUMCASO";
    private const string ClientCeiling = "LACNUMCLIENTE";
    private const string CustomFilter = "NUMCUSTOMCASO";
    private const string ClientBlocks = "UTILNUMESTRUTCLIENTE";

    /// <summary>
    /// SISJURI's schema, where its preferences live (<c>CAD_PREFERENCIA(NOME, VALOR)</c>, UsuarioFA.pas:169): the setting
    /// <c>Migration:SisjuriSchema</c>, <c>SSJR</c> when unset (SISJURI's own name).
    /// </summary>
    private string SisjuriSchema => configuration["Migration:SisjuriSchema"] is { Length: > 0 } schema && schema.All(c => char.IsAsciiLetterOrDigit(c) || c == '_') ? schema : "SSJR";

    internal static readonly IReadOnlyList<string> ProblemCodes = ["settings-changed-during-run", "settings-invalid", "sisjuri-preferences-unreadable"];

    public string Name => "legal.numbering-settings";

    /// <summary>Before the Clients and Matters step (100), which reads the format.</summary>
    public int Order => 90;

    public IReadOnlyCollection<string> MappedColumns { get; } = ["SIS_PREFERENCIA.NOME", "SIS_PREFERENCIA.VALOR"];

    public IReadOnlyCollection<IntentionalDivergence> Divergences { get; } =
    [
        new("matter-code-collision", "adr-0049"), // numbering for the whole firm, but Clients' Matters share numbers: per Client until the Tenant Admin decides
        new("client-number-blocks", "adr-0049"), // Client codes in blocks per company group: kept, new Clients numbered in sequence
        new("numbering-ceiling", "adr-0049"), // SISJURI numbered below a ceiling: the platform has none, numbers continue after the highest
        new("numbering-custom-filter", "adr-0049"), // SISJURI filtered the next number with a custom condition the platform doesn't run
    ];

    /// <summary>The scope, per Client unless the legacy numbered the whole firm (pure, so the mapping is tested without a database).</summary>
    internal static string ScopeOf(string? backOffice, string? ldPerClient, string? sisjuriPerClient) =>
        backOffice == "S"
            ? (sisjuriPerClient is null or "S" ? LegalSettings.ScopeClient : LegalSettings.ScopeTenant)
            : (ldPerClient == "N" ? LegalSettings.ScopeTenant : LegalSettings.ScopeClient);

    public async Task RunAsync(PreloadContext context, CancellationToken ct)
    {
        var report = context.Report.For("numbering-setting"); // apart from Time & Expense's settings, whose counts are reconciled on their own
        var s = context.Source.Schema;
        var ld = await PreferencesAsync(context, $"{s}.sis_preferencia", [BackOffice, PerClientLd], report, ct);
        var sisjuri = new Dictionary<string, string?>(StringComparer.Ordinal);
        if (ld.GetValueOrDefault(BackOffice) == "S")
        {
            try
            {
                sisjuri = await PreferencesAsync(context, $"{SisjuriSchema}.cad_preferencia",
                    [PerClientSisjuri, MatterCeiling, ClientCeiling, CustomFilter, ClientBlocks], report, ct);
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                report.Problem("sisjuri-preferences-unreadable", $"{SisjuriSchema}.CAD_PREFERENCIA"); // the Pre-load login can't read SISJURI's preferences
                return;
            }
        }

        var scope = ScopeOf(ld.GetValueOrDefault(BackOffice), ld.GetValueOrDefault(PerClientLd), sisjuri.GetValueOrDefault(PerClientSisjuri));
        if (scope == LegalSettings.ScopeTenant && await NumbersRepeatAsync(context, ct))
        {
            report.Warning("matter-code-collision", PerClientLd);
            scope = LegalSettings.ScopeClient;
        }

        if (sisjuri.GetValueOrDefault(MatterCeiling) == "S" || sisjuri.GetValueOrDefault(ClientCeiling) == "S")
        {
            report.Warning("numbering-ceiling", sisjuri.GetValueOrDefault(MatterCeiling) == "S" ? MatterCeiling : ClientCeiling);
        }

        if (!string.IsNullOrWhiteSpace(sisjuri.GetValueOrDefault(CustomFilter)))
        {
            report.Warning("numbering-custom-filter", CustomFilter); // it is SQL: reported, never run (ADR-0009)
        }

        if (sisjuri.GetValueOrDefault(ClientBlocks) == "S")
        {
            report.Warning("client-number-blocks", ClientBlocks);
        }

        if (context.DryRun)
        {
            report.AddUpdated(report.Read); // each preference read set its setting (the rest keep their defaults)
            return;
        }

        var values = new Dictionary<string, JsonElement>(StringComparer.Ordinal)
        {
            [LegalSettings.MatterNumberScope] = TenantSettingValues.ToJson(scope),
            [LegalSettings.MatterCodeFormatKey] = TenantSettingValues.ToJson(MatterCodeFormat.Default),
            [LegalSettings.ManualNumbers] = TenantSettingValues.ToJson(LegalSettings.ManualAllowed),
        };
        var result = await settings.ChangeAsync(null, values, "migration", "Pre-load: Matter and Client numbering", ct);
        if (result.ConflictMessage is not null)
        {
            report.Problem("settings-changed-during-run", "settings");
        }
        else if (result.Version is null && result.Problems.Count > 0)
        {
            foreach (var problem in result.Problems)
            {
                report.Problem(ProblemCodes.Contains(problem.Code) ? problem.Code : "settings-invalid", problem.Path);
            }
        }
        else
        {
            report.AddUpdated(report.Read); // each preference read set its setting (the rest keep their defaults)
        }
    }

    private static async Task<Dictionary<string, string?>> PreferencesAsync(
        PreloadContext context, string table, IReadOnlyList<string> names, EntityReport report, CancellationToken ct)
    {
        var found = new Dictionary<string, string?>(StringComparer.Ordinal);
        var list = string.Join(", ", names.Select(n => $"'{n}'"));
        // The lowest licence wins if a copy has more than one, as the other settings steps read them.
        var order = table.EndsWith("sis_preferencia", StringComparison.Ordinal) ? "p.id_licenca, p.nome" : "p.nome";
        await foreach (var row in context.Source.QueryAsync($"SELECT p.nome, p.valor FROM {table} p WHERE p.nome IN ({list}) ORDER BY {order}", ct))
        {
            var name = Convert.ToString(row["NOME"], CultureInfo.InvariantCulture)!;
            if (!found.ContainsKey(name))
            {
                report.CountRead();
                found[name] = row["VALOR"] is { } v and not DBNull ? Convert.ToString(v, CultureInfo.InvariantCulture)?.Trim().ToUpperInvariant() : null;
            }
        }

        return found;
    }

    /// <summary>Whether two legacy Matters (of any Clients) share a number; temporary negative codes don't count.</summary>
    private static async Task<bool> NumbersRepeatAsync(PreloadContext context, CancellationToken ct)
    {
        await foreach (var _ in context.Source.QueryAsync(
            $"SELECT m.codigo FROM {context.Source.Schema}.cad_caso m WHERE m.codigo NOT LIKE '-%' GROUP BY m.codigo HAVING COUNT(*) > 1 FETCH FIRST 1 ROWS ONLY", ct))
        {
            return true;
        }

        return false;
    }
}
