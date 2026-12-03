namespace LegalDesk.Platform.Indicators.Contracts;

/// <summary>
/// The rule that gives a legacy currency its ISO 4217 code (billing-methods-m3b.md §6.1), pure, so the Indicators Pre-load and the
/// Readiness Scans of other modules' Pre-loads (which predict it before any currency is saved) agree. An unknown one is null, never a guess.
/// </summary>
public static class LegacyCurrencyIso
{
    /// <summary>Symbols SISJURI keeps in <c>RCR.MOEDA.SIGLA</c> for currencies with an ISO code (normalised: upper case, no spaces).</summary>
    private static readonly Dictionary<string, string> Symbols = new(StringComparer.Ordinal)
    {
        ["R$"] = "BRL",
        ["US$"] = "USD",
        ["U$"] = "USD",
        ["U$S"] = "USD",
        ["$US"] = "USD",
        ["€"] = "EUR",
        ["£"] = "GBP",
        ["¥"] = "JPY",
        ["C$"] = "CAD",
        ["CAD$"] = "CAD",
        ["AR$"] = "ARS",
        ["$AR"] = "ARS",
        ["CLP$"] = "CLP",
        ["MX$"] = "MXN",
        ["A$"] = "AUD",
    };

    /// <summary>ISO 4217 codes a three-letter <c>SIGLA</c> is taken as (a fixed list: an unknown one is a Data Issue, never a guess).</summary>
    private static readonly HashSet<string> IsoCodes = new(StringComparer.Ordinal)
    {
        "BRL", "USD", "EUR", "GBP", "JPY", "CHF", "CAD", "ARS", "CLP", "MXN", "AUD", "CNY", "COP", "PEN", "PYG", "UYU", "BOB", "DKK", "NOK", "SEK",
        "NZD", "ZAR", "HKD", "SGD", "INR", "KRW", "ILS", "TRY", "AED", "SAR", "VES",
    };

    /// <summary>
    /// The ISO code of a legacy currency: <c>MOEDAINTEGRACAO</c> (LegalDesk 12: <c>ISO</c>) when it is three letters, else the
    /// symbol's (<c>R$</c>→BRL, <c>US$</c>→USD, …, or a known three-letter code), else null.
    /// </summary>
    public static string? For(string? integrationCode, string? symbol)
    {
        var integration = integrationCode?.Trim().ToUpperInvariant();
        if (integration is { Length: 3 } && integration.All(char.IsAsciiLetterUpper))
        {
            return integration;
        }

        var s = symbol is null ? "" : string.Concat(symbol.Where(c => !char.IsWhiteSpace(c))).ToUpperInvariant();
        if (Symbols.TryGetValue(s, out var iso))
        {
            return iso;
        }

        return s.Length == 3 && IsoCodes.Contains(s) ? s : null;
    }

}
