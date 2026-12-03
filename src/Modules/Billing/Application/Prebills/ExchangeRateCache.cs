using LegalDesk.Modules.Billing.Domain;
using LegalDesk.Platform.Indicators.Contracts;

namespace LegalDesk.Modules.Billing.Application.Prebills;

/// <summary>
/// The Exchange Rates one unit uses (docs/specs/billing-methods-m3b.md §3.4, §3.6): each pair looked up once, for the day the unit runs,
/// and frozen; the factors of its lines and amounts come from here only. A unit meets at most a handful of pairs (Rate Table, fixed fee,
/// cap and Payor currencies), so memory is a few records and the statements are one per pair (none in one currency).
/// </summary>
internal sealed class ExchangeRateCache(Func<IExchangeRates> rates, DateOnly referenceDate, string prebillCurrency)
{
    private readonly Dictionary<(string From, string To), RateLookup> lookups = [];
    private readonly List<FrozenRate> frozen = [];

    /// <summary>Whether any amount is converted: some pair has a rate other than the same currency's.</summary>
    public bool Converts => frozen.Count > 0;

    /// <summary>The rates found, in the order first met: the rows the Pre-bill keeps (<c>prebill_exchange_rate</c>).</summary>
    public IReadOnlyList<FrozenRate> Frozen => frozen;

    /// <summary>The rate of each currency to the Pre-bill's (the time lines' factors).</summary>
    public IReadOnlyDictionary<string, decimal> Factors =>
        frozen.Where(r => r.To == prebillCurrency).ToDictionary(r => r.From, r => r.Rate, StringComparer.Ordinal);

    /// <summary>The rate for <paramref name="from"/> → <paramref name="to"/> (the same currency: 1, nothing frozen); <see cref="RateLookup.Found"/> null when missing.</summary>
    public async Task<RateLookup> LookupAsync(string from, string to, CancellationToken ct)
    {
        if (string.Equals(from, to, StringComparison.Ordinal))
        {
            return new RateLookup(from, to, referenceDate, new ExchangeRateFound(1m, referenceDate, ExchangeRateSource.Tenant, null, false, 0, null));
        }

        if (!lookups.TryGetValue((from, to), out var lookup))
        {
            lookups[(from, to)] = lookup = await rates().RateForAsync(from, to, referenceDate, ct);
            if (lookup.Found is not null)
            {
                frozen.Add(FrozenRate.Of(lookup));
            }
        }

        return lookup;
    }

    /// <summary>The factor from <paramref name="from"/> (null: the Pre-bill's currency) to the Pre-bill's currency.</summary>
    public decimal Factor(string? from) => Factor(from ?? prebillCurrency, prebillCurrency);

    /// <summary>The frozen rate of a pair looked up before; 1 for the same currency. A pair never looked up is a programming error.</summary>
    public decimal Factor(string from, string to) =>
        string.Equals(from, to, StringComparison.Ordinal) ? 1m
        : frozen.FirstOrDefault(r => r.From == from && r.To == to)?.Rate ?? throw new InvalidOperationException($"No rate was looked up for {from} → {to}.");
}
