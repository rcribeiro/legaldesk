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
    /// small queries: a Tenant has tens). A Readiness Scan saves nothing, so it predicts what Indicators' Pre-load will save instead, with
    /// the same code (<see cref="LegacyCurrencyMatching.Predict"/>) over the same legacy table, so the scan shows the Pre-load's Problems.
    /// </summary>
    public static async Task<LegacyCurrencies> LoadAsync(ICurrencies currencies, string legacySource, PreloadContext context, CancellationToken ct)
    {
        var byKey = (await currencies.ByLegacyKeyAsync(legacySource, ct)).ToDictionary(c => c.Key, c => c.Value.IsoCode, StringComparer.Ordinal);
        var iso = (await currencies.ListAsync(ct)).Where(c => c.IsoCode is not null).Select(c => c.IsoCode!).ToHashSet(StringComparer.Ordinal);
        if (context.DryRun)
        {
            var candidates = await currencies.MatchingCandidatesAsync(ct);
            foreach (var (key, predicted) in await PredictAsync(context, legacySource, candidates, ct))
            {
                byKey[key] = predicted;
            }

            iso.UnionWith(candidates.Where(c => c.IsoCode is not null).Select(c => c.IsoCode!));
        }

        return new(byKey, iso);
    }

    /// <summary>
    /// What Indicators' Pre-load will map each legacy currency of this source to: it reads <c>CAD_MOEDA</c> when LegalDesk 12 is the
    /// back-office, else <c>RCR.MOEDA</c> (<see cref="LegacyCurrencyMatching.SourceFor"/>); a source it won't read predicts nothing.
    /// </summary>
    private static async Task<Dictionary<string, string?>> PredictAsync(
        PreloadContext context, string legacySource, List<LegacyCurrencyMatching.Candidate> candidates, CancellationToken ct)
    {
        var s = context.Source.Schema.ToUpperInvariant();
        string? backOffice = null;
        try
        {
            await foreach (var r in context.Source.QueryAsync($"SELECT p.valor FROM {s}.sis_preferencia p WHERE p.nome = 'LD_BACKOFFICE' ORDER BY p.id_licenca", ct))
            {
                backOffice = LegacyCurrencyMatching.BackOffice(Text(r, "VALOR"));
                break;
            }
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            // No SIS_PREFERENCIA: not LegalDesk 12's back-office, as Indicators reads it.
        }

        if (LegacyCurrencyMatching.SourceFor(backOffice) != legacySource)
        {
            return [];
        }

        var rows = new List<(string, string?, string?, string?, string?)>();
        try
        {
            var sql = legacySource == CurrencyLegacySources.LegalDesk12 ? LegacyCurrencyMatching.Ld12Sql(s) : LegacyCurrencyMatching.SisjuriSql;
            await foreach (var r in context.Source.QueryAsync(sql, ct))
            {
                rows.Add((Text(r, "CHAVE")!, Text(r, "CODIGO"), Text(r, "SIGLA"), Text(r, "TIPO"), Text(r, "INTEGRACAO")));
            }
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            return []; // no such legacy table: Indicators' Pre-load reads none either
        }

        return LegacyCurrencyMatching.Predict(legacySource, rows, candidates);
    }

    private static string? Text(IReadOnlyDictionary<string, object?> row, string column) => row.GetValueOrDefault(column) switch
    {
        null or DBNull => null,
        string text => string.IsNullOrWhiteSpace(text) ? null : text.Trim(),
        var other => Convert.ToString(other, System.Globalization.CultureInfo.InvariantCulture),
    };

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
