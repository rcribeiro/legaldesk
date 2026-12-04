namespace LegalDesk.Platform.Indicators.Contracts;

/// <summary>
/// Exchange Rates (glossary; docs/specs/billing-methods-m3b.md §3.4): the one rule every module converts with. A rate means
/// "1 <c>from</c> = rate <c>to</c>"; only one direction is stored per row, the inverse is <c>1 / rate</c> at full precision.
/// </summary>
public interface IExchangeRates
{
    /// <summary>
    /// The rate to convert on <paramref name="referenceDate"/>: the rate of the <b>day before</b> (both legacy systems), else of the
    /// latest of the Tenant setting's look-back Business Days before it; per day the direct pair first, then the inverse pair;
    /// per pair the sources in the Tenant setting's order. The same currency is 1. <see cref="RateLookup.Found"/> is null when
    /// there is none: callers raise <c>missing-exchange-rate</c>, never use 0, 1 or a silent last known rate (owner decision 37).
    /// </summary>
    Task<RateLookup> RateForAsync(string from, string to, DateOnly referenceDate, CancellationToken cancellationToken);

    /// <summary>
    /// The same rule with only <paramref name="sources"/>, in that order, instead of the Tenant setting's: for a comparison with what one
    /// source holds (the Pre-bill Parity Run compares SISJURI's frozen rates with the migrated <see cref="ExchangeRateSource.Legacy"/> ones).
    /// </summary>
    Task<RateLookup> RateForAsync(string from, string to, DateOnly referenceDate, IReadOnlyList<ExchangeRateSource> sources, CancellationToken cancellationToken);

    /// <summary>
    /// A number that changes whenever any rate or index value of the Tenant changes (in that change's transaction): put it in the
    /// key of anything cached from these contracts, so a change takes effect at once on every instance.
    /// </summary>
    Task<long> VersionAsync(CancellationToken cancellationToken);
}

/// <summary>What <see cref="IExchangeRates.RateForAsync"/> answered for one pair and reference date.</summary>
public sealed record RateLookup(string From, string To, DateOnly ReferenceDate, ExchangeRateFound? Found)
{
    public bool Missing => Found is null;

    /// <summary>The day the rule looks for first: the day before the reference date.</summary>
    public DateOnly WantedDate => ReferenceDate.AddDays(-1);
}

/// <summary>
/// The rate used: <paramref name="Rate"/> converts <c>from</c> into <c>to</c> (already inverted when <paramref name="Inverted"/>);
/// <paramref name="RateDate"/> is the day of the stored rate; <paramref name="LookbackBusinessDays"/> how many Business Days before
/// the wanted day it is (0: the wanted day itself), for the line's trace.
/// </summary>
public sealed record ExchangeRateFound(
    decimal Rate, DateOnly RateDate, ExchangeRateSource Source, string? Bulletin, bool Inverted, int LookbackBusinessDays, Guid? RateId);

/// <summary>Where a stored rate came from.</summary>
[System.Text.Json.Serialization.JsonConverter(typeof(System.Text.Json.Serialization.JsonStringEnumConverter<ExchangeRateSource>))]
public enum ExchangeRateSource
{
    /// <summary>Banco Central "Fechamento PTAX", imported.</summary>
    Ptax,

    /// <summary>Typed by the Tenant.</summary>
    Tenant,

    /// <summary>Brought by the Pre-load (SISJURI <c>RCR.TABVAL_D</c>, LegalDesk 12 <c>CAD_VALORCOTACAO</c>).</summary>
    Legacy,
}
