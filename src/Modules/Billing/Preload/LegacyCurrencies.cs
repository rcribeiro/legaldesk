using LegalDesk.Platform.Indicators.Contracts;
using LegalDesk.Platform.Migration.Contracts;

namespace LegalDesk.Modules.Billing.Preload;

/// <summary>
/// Legacy currency codes as ISO 4217 codes, through the currencies the Indicators Pre-load brought (its step runs first, Order 96;
/// billing-methods-m3b.md §6.1): SISJURI's <c>RCR.MOEDA.CODIGO</c> (<c>R</c> → BRL) and LegalDesk 12's <c>CAD_MOEDA.ID_MOEDA</c>.
/// A legacy value that already is the ISO code of a Tenant currency is taken as it is. Anything else has no ISO code: the caller keeps
/// the row, raises a Data Issue with the legacy value and reports <see cref="NotIso"/>, a Problem that blocks the Cutover until the firm
/// gives that currency its ISO code in Indicators and runs the Pre-load again (never a guess, never the default currency silently).
/// </summary>
internal sealed class LegacyCurrencies
{
    /// <summary>The Problem (Migration Report) and Data Issue code: a billing row's legacy currency has no ISO 4217 code.</summary>
    public const string NotIso = Application.BillingDataIssues.CurrencyNotIso;

    private readonly IReadOnlyDictionary<string, string?> byKey;
    private readonly HashSet<string> isoCodes;

    private LegacyCurrencies(IReadOnlyDictionary<string, string?> byKey, HashSet<string> isoCodes) => (this.byKey, this.isoCodes) = (byKey, isoCodes);

    /// <summary>
    /// The map of one legacy source (<see cref="CurrencyLegacySources"/>): legacy key → ISO code, from the currencies Indicators saved (two
    /// small queries: a Tenant has tens). A Readiness Scan saves nothing, so it also predicts what Indicators' Pre-load would save, with the
    /// same rule (<see cref="LegacyCurrencyIso"/>) from the same legacy table it reads, so the scan shows the Problems the Pre-load will raise.
    /// </summary>
    public static async Task<LegacyCurrencies> LoadAsync(ICurrencies currencies, string legacySource, PreloadContext context, CancellationToken ct)
    {
        var byKey = (await currencies.ByLegacyKeyAsync(legacySource, ct)).ToDictionary(c => c.Key, c => c.Value.IsoCode, StringComparer.Ordinal);
        var iso = (await currencies.ListAsync(ct)).Where(c => c.IsoCode is not null).Select(c => c.IsoCode!).ToHashSet(StringComparer.Ordinal);
        if (context.DryRun)
        {
            foreach (var (key, predicted) in await PredictAsync(context, legacySource, ct))
            {
                if (byKey.TryAdd(key, predicted) && predicted is not null)
                {
                    iso.Add(predicted);
                }
            }
        }

        return new(byKey, iso);
    }

    /// <summary>
    /// What Indicators' Pre-load would map each legacy currency to: it reads <c>CAD_MOEDA</c> when LegalDesk 12 is the back-office
    /// (<c>LD_BACKOFFICE = L</c>), else <c>RCR.MOEDA</c>; a source it wouldn't read predicts nothing. Index rows (type I) are no currencies.
    /// </summary>
    private static async Task<List<(string Key, string? Iso)>> PredictAsync(PreloadContext context, string legacySource, CancellationToken ct)
    {
        var s = context.Source.Schema;
        var result = new List<(string, string?)>();
        try
        {
            string? backOffice = null;
            await foreach (var r in context.Source.QueryAsync($"SELECT p.valor FROM {s}.sis_preferencia p WHERE p.nome = 'LD_BACKOFFICE' ORDER BY p.id_licenca", ct))
            {
                backOffice = Text(r, "VALOR")?.ToUpperInvariant();
                break;
            }

            var ld12 = backOffice == "L";
            var sql = (legacySource, ld12) switch
            {
                (CurrencyLegacySources.LegalDesk12, true) => $"SELECT m.id_moeda AS chave, m.sigla, m.tipo, m.iso AS integracao FROM {s}.cad_moeda m",
                (CurrencyLegacySources.Sisjuri, false) => "SELECT m.codigo AS chave, m.sigla, m.tipo, m.moedaintegracao AS integracao FROM rcr.moeda m",
                _ => null,
            };
            if (sql is null)
            {
                return result;
            }

            await foreach (var r in context.Source.QueryAsync(sql, ct))
            {
                if (!string.Equals(Text(r, "TIPO"), "I", StringComparison.OrdinalIgnoreCase) && Text(r, "CHAVE") is { } key)
                {
                    result.Add((key, LegacyCurrencyIso.For(Text(r, "INTEGRACAO"), Text(r, "SIGLA"))));
                }
            }
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            // No such legacy table: Indicators' Pre-load reads none either.
        }

        return result;
    }

    private static string? Text(IReadOnlyDictionary<string, object?> row, string column) =>
        row.TryGetValue(column, out var v) && v is not null and not DBNull && Convert.ToString(v, System.Globalization.CultureInfo.InvariantCulture)?.Trim() is { Length: > 0 } t ? t : null;

    /// <summary>For tests: a map from legacy keys to ISO codes (null: no ISO code) and the Tenant's ISO codes.</summary>
    internal static LegacyCurrencies Of(IReadOnlyDictionary<string, string?> keys, params string[] isoCodes) =>
        new(keys.ToDictionary(k => k.Key, k => k.Value, StringComparer.Ordinal), isoCodes.ToHashSet(StringComparer.Ordinal));

    /// <summary>The ISO code of a legacy value; null when it is blank or has none (<see cref="Unmapped"/> tells the two apart).</summary>
    public string? IsoFor(string? legacy)
    {
        var key = legacy?.Trim();
        if (string.IsNullOrEmpty(key))
        {
            return null;
        }

        if (byKey.TryGetValue(key, out var mapped))
        {
            return mapped;
        }

        var upper = key.ToUpperInvariant();
        return upper.Length == 3 && isoCodes.Contains(upper) ? upper : null;
    }

    /// <summary>A legacy value that is there but has no ISO code: the row keeps its currency as it is, with a Data Issue and a Problem.</summary>
    public bool Unmapped(string? legacy) => !string.IsNullOrWhiteSpace(legacy) && IsoFor(legacy) is null;
}
