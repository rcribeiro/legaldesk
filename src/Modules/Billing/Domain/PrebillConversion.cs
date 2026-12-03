using LegalDesk.Platform.Indicators.Contracts;

namespace LegalDesk.Modules.Billing.Domain;

/// <summary>
/// One Exchange Rate a Pre-bill used, frozen on it (docs/specs/billing-methods-m3b.md §3.4, §3.7 <c>prebill_exchange_rate</c>): one row per
/// pair. "1 <see cref="FromCurrency"/> = <see cref="Rate"/> <see cref="ToCurrency"/>", already inverted when the stored rate was the
/// reverse pair's. Every converted line's <c>factor</c> is this rate; the line's currency and the Pre-bill's name the row. Provisional:
/// the issue may update it (prebill-review §3.10, milestone 5).
/// </summary>
public sealed class PrebillExchangeRate
{
    private PrebillExchangeRate()
    {
        FromCurrency = ToCurrency = Source = "";
    }

    public Guid Id { get; private set; }
    public Guid PrebillId { get; private set; }
    public string FromCurrency { get; private set; }
    public string ToCurrency { get; private set; }

    /// <summary>"1 from = rate to", <c>numeric(18,10)</c> like the lines' factor.</summary>
    public decimal Rate { get; private set; }

    /// <summary>The day the Pre-bill asked for a rate of (the day its unit ran): the rate is the day before's, or the look-back's.</summary>
    public DateOnly ReferenceDate { get; private set; }

    /// <summary>The day of the stored rate used.</summary>
    public DateOnly RateDate { get; private set; }

    /// <summary><see cref="ExchangeRateSource"/> as text (Ptax, Tenant, Legacy).</summary>
    public string Source { get; private set; }

    /// <summary>The PTAX bulletin ("Fechamento"), when it is one.</summary>
    public string? Bulletin { get; private set; }

    /// <summary>The stored rate was the reverse pair's: <see cref="Rate"/> is 1 / it.</summary>
    public bool Inverted { get; private set; }

    /// <summary>How many Business Days before the wanted day (the day before <see cref="ReferenceDate"/>) the rate is: 0 when it is that day's.</summary>
    public int LookbackDays { get; private set; }

    /// <summary>The Indicators row used (no foreign key: Indicators keeps its history, the Pre-bill keeps the copy).</summary>
    public Guid? ExchangeRateId { get; private set; }

    internal static PrebillExchangeRate Create(Guid prebillId, FrozenRate rate, DateTimeOffset now) => new()
    {
        Id = Guid.CreateVersion7(now),
        PrebillId = prebillId,
        FromCurrency = rate.From,
        ToCurrency = rate.To,
        Rate = rate.Rate,
        ReferenceDate = rate.ReferenceDate,
        RateDate = rate.RateDate,
        Source = rate.Source,
        Bulletin = rate.Bulletin,
        Inverted = rate.Inverted,
        LookbackDays = rate.LookbackDays,
        ExchangeRateId = rate.ExchangeRateId,
    };
}

/// <summary>A rate as emission froze it, before the Pre-bill exists (<see cref="PrebillExchangeRate"/>).</summary>
public sealed record FrozenRate(
    string From, string To, decimal Rate, DateOnly ReferenceDate, DateOnly RateDate, string Source, string? Bulletin, bool Inverted, int LookbackDays, Guid? ExchangeRateId)
{
    /// <summary>The rate found for <paramref name="lookup"/>, rounded to the 10 decimals the Pre-bill stores (so what is computed is what is kept).</summary>
    public static FrozenRate Of(RateLookup lookup)
    {
        var found = lookup.Found ?? throw new ArgumentException("No rate was found.", nameof(lookup));
        return new FrozenRate(lookup.From, lookup.To, PrebillConversion.Factor(found.Rate), lookup.ReferenceDate, found.RateDate, found.Source.ToString(), found.Bulletin,
            found.Inverted, found.LookbackBusinessDays, found.RateId);
    }
}

/// <summary>
/// Currency conversion on a Pre-bill (docs/specs/billing-methods-m3b.md §3.4): one rate per pair, frozen; each amount converted once and
/// rounded with <see cref="Money.Round"/>. Pure, decimal only. The money function never reads a rate: it takes converted inputs
/// (ADR-0055); time lines carry the rate as their factor and are rounded per group, <c>Round(Σ values × factor)</c>, as SISJURI.
/// </summary>
public static class PrebillConversion
{
    /// <summary>The scale a rate is kept with (<c>numeric(18,10)</c>, the lines' factor).</summary>
    public const int RateScale = 10;

    /// <summary>A rate as the Pre-bill keeps it: 10 decimals, half away from zero (an inverted rate has more).</summary>
    public static decimal Factor(decimal rate) => Math.Round(rate, RateScale, MidpointRounding.AwayFromZero);

    /// <summary>An amount (cents) in another currency, converted at <paramref name="rate"/> and rounded once (SISJURI <c>ROUND(indice × valor, 2)</c>).</summary>
    public static decimal Convert(decimal amount, decimal rate) => Money.Round(amount * rate);

    /// <summary>
    /// The caps in the Pre-bill's currency (§3.4 "Caps"): the per-invoice cap, the Carried Balance and the remaining of the overall cap,
    /// each converted and rounded. <paramref name="rate"/> converts the cap's currency to the Pre-bill's.
    /// </summary>
    public static MathCap Cap(MathCap inCapCurrency, decimal rate) => rate == 1m ? inCapCurrency : inCapCurrency with
    {
        InvoiceCap = inCapCurrency.InvoiceCap is { } i ? Convert(i, rate) : null,
        Carried = Convert(inCapCurrency.Carried, rate),
        Remaining = inCapCurrency.Remaining is { } r ? Convert(r, rate) : null,
    };

    /// <summary>
    /// What a Pre-bill reserves of the overall cap, adds to the Carried Balance and draws from it, in the cap's currency (the Cap Ledger's):
    /// each converted back with the inverse rate and rounded; when the fees were cut to the whole remaining, the reservation is the
    /// remaining exactly, and a draw of the whole Carried Balance draws it exactly (no round-trip cent, §3.4). Never more than there was.
    /// </summary>
    /// <param name="outcome">What the caps did, in the Pre-bill's currency.</param>
    /// <param name="inCapCurrency">The caps as the unit found them, in the cap's currency.</param>
    /// <param name="rate">Cap currency → Pre-bill currency (1: the same currency, nothing converted).</param>
    public static (decimal Reserve, decimal Carry, decimal Draw) CapMoves(CapOutcome outcome, MathCap inCapCurrency, decimal rate)
    {
        if (rate == 1m)
        {
            return (outcome.Reserve, outcome.Carry, outcome.Draw);
        }

        var converted = Cap(inCapCurrency, rate);
        var reserve = 0m;
        if (inCapCurrency.Remaining is { } remaining && outcome.Reserve != 0m)
        {
            var whole = Math.Max(remaining, 0m);
            reserve = outcome.Reserve == Math.Max(converted.Remaining ?? 0m, 0m) ? whole : Math.Min(Money.Round(outcome.Reserve / rate), whole);
        }

        var draw = outcome.Draw == 0m ? 0m
            : outcome.Draw == Money.Round(converted.Carried) ? inCapCurrency.Carried
            : Math.Min(Money.Round(outcome.Draw / rate), inCapCurrency.Carried);
        var carry = outcome.Carry == 0m ? 0m : Money.Round(outcome.Carry / rate);
        return (reserve, carry, draw);
    }

    /// <summary>A Payor's net in the currency its invoices are issued in (§3.4 "Payor currency override"): <c>Round(net × rate)</c>.</summary>
    public static decimal PayorNet(decimal net, decimal rate) => Convert(net, rate);
}
