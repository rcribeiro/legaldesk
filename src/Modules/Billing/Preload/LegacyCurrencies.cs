using LegalDesk.Platform.Indicators.Contracts;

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
    public const string NotIso = "currency-not-iso";

    private readonly IReadOnlyDictionary<string, CurrencyInfo> byKey;
    private readonly HashSet<string> isoCodes;
    private readonly bool checkable;

    private LegacyCurrencies(IReadOnlyDictionary<string, CurrencyInfo> byKey, HashSet<string> isoCodes, bool checkable) =>
        (this.byKey, this.isoCodes, this.checkable) = (byKey, isoCodes, checkable);

    /// <summary>
    /// The map of one legacy source (<see cref="CurrencyLegacySources"/>): two small queries (a Tenant has tens of currencies). In a
    /// Readiness Scan before any Pre-load, Indicators saved no currency yet, so nothing is reported unmapped (it would be every code).
    /// </summary>
    public static async Task<LegacyCurrencies> LoadAsync(ICurrencies currencies, string legacySource, bool dryRun, CancellationToken ct)
    {
        var byKey = await currencies.ByLegacyKeyAsync(legacySource, ct);
        var iso = (await currencies.ListAsync(ct)).Where(c => c.IsoCode is not null).Select(c => c.IsoCode!).ToHashSet(StringComparer.Ordinal);
        return new(byKey, iso, !dryRun || byKey.Count > 0);
    }

    /// <summary>For tests: a map from legacy keys to ISO codes (null: no ISO code) and the Tenant's ISO codes.</summary>
    internal static LegacyCurrencies Of(IReadOnlyDictionary<string, string?> keys, params string[] isoCodes) =>
        new(keys.ToDictionary(k => k.Key, k => new CurrencyInfo(k.Value ?? k.Key, k.Value, k.Key, null, 2, true), StringComparer.Ordinal),
            isoCodes.ToHashSet(StringComparer.Ordinal), true);

    /// <summary>The ISO code of a legacy value; null when it is blank or has none (<see cref="Unmapped"/> tells the two apart).</summary>
    public string? IsoFor(string? legacy)
    {
        var key = legacy?.Trim();
        if (string.IsNullOrEmpty(key))
        {
            return null;
        }

        if (byKey.TryGetValue(key, out var currency))
        {
            return currency.IsoCode;
        }

        var upper = key.ToUpperInvariant();
        return upper.Length == 3 && isoCodes.Contains(upper) ? upper : null;
    }

    /// <summary>A legacy value that is there but has no ISO code: the row keeps its currency as it is, with a Data Issue and a Problem.</summary>
    public bool Unmapped(string? legacy) => checkable && !string.IsNullOrWhiteSpace(legacy) && IsoFor(legacy) is null;
}
