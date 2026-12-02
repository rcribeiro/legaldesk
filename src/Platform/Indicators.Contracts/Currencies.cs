namespace LegalDesk.Platform.Indicators.Contracts;

/// <summary>The Tenant's currencies (docs/specs/billing-methods-m3b.md §3.5). Every currency column of other modules holds a <see cref="CurrencyInfo.Code"/>.</summary>
public interface ICurrencies
{
    /// <summary>Every currency, active or not, ordered by code (a Tenant has tens at most).</summary>
    Task<IReadOnlyList<CurrencyInfo>> ListAsync(CancellationToken cancellationToken);

    /// <summary>
    /// The codes Billing may choose (billing-methods-m3b.md §3.5): the active currencies whose code is their ISO 4217 code
    /// (<see cref="CurrencyInfo.IsIso"/>). One small query (tens of rows), read once per save.
    /// </summary>
    Task<IReadOnlySet<string>> ActiveIsoCodesAsync(CancellationToken cancellationToken);

    /// <summary>
    /// The Tenant's currency of each legacy currency key of one legacy source (<see cref="CurrencyLegacySources"/>), as the
    /// Indicators Pre-load matched them: for other modules' Pre-loads, which map legacy currency codes to ISO codes through it.
    /// </summary>
    Task<IReadOnlyDictionary<string, CurrencyInfo>> ByLegacyKeyAsync(string legacySource, CancellationToken cancellationToken);

    /// <summary>The Tenant's currencies as <see cref="LegacyCurrencyMatching"/> sees them, for a Readiness Scan's <see cref="LegacyCurrencyMatching.Predict"/>.</summary>
    Task<List<LegacyCurrencyMatching.Candidate>> MatchingCandidatesAsync(CancellationToken cancellationToken);
}

/// <summary>
/// A currency as the Tenant codes it: <paramref name="Code"/> is the Tenant's own (SISJURI keeps codes such as <c>R</c> or
/// <c>US</c>; new Tenants use ISO 4217); <paramref name="IsoCode"/> is the ISO code PTAX needs, null when unknown.
/// </summary>
public sealed record CurrencyInfo(string Code, string? IsoCode, string Name, string? Symbol, int Decimals, bool Active)
{
    /// <summary>The Tenant's code is its ISO 4217 code: the only currencies Billing offers (a legacy code without one isn't).</summary>
    public bool IsIso => IsoCode is not null && string.Equals(Code, IsoCode, StringComparison.Ordinal);
}

/// <summary>The legacy sources of currencies the Indicators Pre-load keeps on each Tenant currency (its legacy key).</summary>
public static class CurrencyLegacySources
{
    /// <summary>SISJURI's <c>RCR.MOEDA</c>: the key is <c>CODIGO</c> (<c>R</c>, <c>US</c>), what <c>RCR.PASTA.MOEDA</c> and <c>RCR.TABHONOR.MOEDA</c> hold.</summary>
    public const string Sisjuri = "rcr.moeda";

    /// <summary>LegalDesk 12's <c>CAD_MOEDA</c>: the key is <c>ID_MOEDA</c>, what <c>CAD_REGRA_FATURAMENTO.ID_MOEDA</c> holds.</summary>
    public const string LegalDesk12 = "ldesk.cad_moeda";
}
