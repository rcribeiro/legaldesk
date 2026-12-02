using System.Globalization;
using System.Text;

namespace LegalDesk.Platform.Indicators.Preload;

/// <summary>
/// The pure rules of the Indicators Pre-load (docs/specs/billing-methods-m3b.md §6.1): which ISO 4217 code a legacy currency has,
/// how a legacy index code matches a seeded one, which kind a legacy index has, and how a legacy number becomes a rate or a value.
/// No I/O, so the unit tests read them directly.
/// </summary>
internal static class IndicatorsMapping
{
    /// <summary>The most a rate or index value column holds (<c>numeric(28,10)</c>).</summary>
    public const decimal MaxValue = Domain.ExchangeRate.MaxValue;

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
    public static string? IsoFor(string? integrationCode, string? symbol)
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

    /// <summary>An index code compared without case, spaces or punctuation (<c>IGP-M</c> = <c>IGPM</c>).</summary>
    public static string NormaliseCode(string code)
    {
        var builder = new StringBuilder(code.Length);
        foreach (var c in code)
        {
            if (char.IsLetterOrDigit(c))
            {
                builder.Append(char.ToUpperInvariant(c));
            }
        }

        return builder.ToString();
    }

    /// <summary>SISJURI's hard-coded series (<c>SSJR.FAT_CORRECAOINDICE</c>): <c>SELIC</c> accumulated decreasing, <c>TJ</c> accumulated increasing.</summary>
    public static Contracts.CorrectionIndexKind KindFor(string code) => NormaliseCode(code) switch
    {
        "SELIC" => Contracts.CorrectionIndexKind.AccumulatedDecreasing,
        "TJ" => Contracts.CorrectionIndexKind.AccumulatedIncreasing,
        _ => Contracts.CorrectionIndexKind.MonthlyPercent,
    };

    /// <summary>
    /// A legacy number (read as exact text) as a <c>numeric(28,10)</c> value: <see cref="NumberOutcome.OutOfRange"/> when it doesn't fit,
    /// rounded half away from zero to 10 places with <see cref="NumberOutcome.Rounded"/> when it has more.
    /// </summary>
    public static (decimal? Value, NumberOutcome Outcome) Number(object? raw)
    {
        decimal value;
        switch (raw)
        {
            case null or DBNull:
                return (null, NumberOutcome.Missing);
            case decimal d:
                value = d;
                break;
            default:
                var text = Convert.ToString(raw, CultureInfo.InvariantCulture)!.Trim();
                if (text.Length == 0)
                {
                    return (null, NumberOutcome.Missing);
                }

                if (!decimal.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value))
                {
                    return (null, NumberOutcome.OutOfRange);
                }

                break;
        }

        if (Math.Abs(value) > MaxValue)
        {
            return (null, NumberOutcome.OutOfRange);
        }

        var rounded = Math.Round(value, 10, MidpointRounding.AwayFromZero);
        return (rounded, rounded == value ? NumberOutcome.Exact : NumberOutcome.Rounded);
    }

    /// <summary>A legacy source and note joined, cut to <paramref name="max"/> characters (free text of the firm's, never reported).</summary>
    public static string? Note(int max, params string?[] parts)
    {
        var text = string.Join(" · ", parts.Where(p => !string.IsNullOrWhiteSpace(p)).Select(p => p!.Trim()));
        return text.Length == 0 ? null : text.Length > max ? text[..max] : text;
    }

    /// <summary>
    /// Monthly percentages applied one after another, as SISJURI's <c>RCR.FN_IGPM</c> does with every row of a month
    /// (<c>vTaxa *= 1 + valor / 100</c>): ((1 + a/100)(1 + b/100)… − 1) × 100, in decimal, rounded half away from zero to the 10
    /// places a value keeps.
    /// </summary>
    public static decimal Compound(IReadOnlyList<decimal> percents) => CompoundRounded(percents)?.Value ?? throw new OverflowException("The compounded value is beyond decimal.");

    /// <summary>
    /// <see cref="Compound"/> from the inputs at full precision (never pre-rounded), rounded once at the end; <c>Rounded</c> says
    /// whether an input or the result had more than 10 places, so the caller raises <c>index-value-rounded</c>. Null when the product
    /// overflows <c>decimal</c> (garbage rows such as two 1e16 % values): the caller treats the month as out of range, never fails.
    /// </summary>
    public static (decimal Value, bool Rounded)? CompoundRounded(IReadOnlyList<decimal> percents)
    {
        var factor = 1m;
        var rounded = false;
        decimal exact;
        try
        {
            foreach (var p in percents)
            {
                rounded |= Math.Round(p, 10, MidpointRounding.AwayFromZero) != p;
                factor *= 1m + (p / 100m);
            }

            exact = (factor - 1m) * 100m;
        }
        catch (OverflowException)
        {
            return null;
        }

        var value = Math.Round(exact, 10, MidpointRounding.AwayFromZero);
        return (value, rounded || value != exact);
    }

    /// <summary>A legacy number (exact text) at full decimal precision, unrounded; <c>OutOfRange</c> when it doesn't parse as a decimal.</summary>
    public static (decimal? Value, bool OutOfRange) Exact(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return (null, false);
        }

        return decimal.TryParse(raw.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var value) ? (value, false) : (null, true);
    }

    /// <summary>A value as plain text without trailing zeros (a database may return <c>0.3000000000</c> for 0.3).</summary>
    public static string Plain(decimal value) => (value / 1.0000000000000000000000000000m).ToString(CultureInfo.InvariantCulture);

    /// <summary>A list for a Data Issue's legacy value: the first 20 items, then how many more.</summary>
    public static string List(IReadOnlyList<string> items) =>
        items.Count <= 20 ? string.Join("; ", items) : string.Join("; ", items.Take(20)) + string.Create(CultureInfo.InvariantCulture, $"; … (+{items.Count - 20})");
}

internal enum NumberOutcome
{
    Missing,
    Exact,
    Rounded,
    OutOfRange,
}
