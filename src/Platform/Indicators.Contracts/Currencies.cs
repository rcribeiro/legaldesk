namespace LegalDesk.Platform.Indicators.Contracts;

/// <summary>The Tenant's currencies (docs/specs/billing-methods-m3b.md §3.5). Every currency column of other modules holds a <see cref="CurrencyInfo.Code"/>.</summary>
public interface ICurrencies
{
    /// <summary>Every currency, active or not, ordered by code (a Tenant has tens at most).</summary>
    Task<IReadOnlyList<CurrencyInfo>> ListAsync(CancellationToken cancellationToken);
}

/// <summary>
/// A currency as the Tenant codes it: <paramref name="Code"/> is the Tenant's own (SISJURI keeps codes such as <c>R</c> or
/// <c>US</c>; new Tenants use ISO 4217); <paramref name="IsoCode"/> is the ISO code PTAX needs, null when unknown.
/// </summary>
public sealed record CurrencyInfo(string Code, string? IsoCode, string Name, string? Symbol, int Decimals, bool Active);
