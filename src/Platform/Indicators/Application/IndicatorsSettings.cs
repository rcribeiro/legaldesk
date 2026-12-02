using LegalDesk.Platform.Configuration.Contracts;

namespace LegalDesk.Platform.Indicators.Application;

/// <summary>
/// The Indicators' Tenant Settings (ADR-0044; docs/specs/billing-methods-m3b.md §3.4-3.5, recommendations of §7 questions 7 and 12):
/// which source wins when a pair has two rates on one day, and how many Business Days before the wanted day a rate may come from.
/// </summary>
internal sealed class IndicatorsSettings : ITenantSettingsProvider
{
    public const string ExchangeRateSource = "indicators.exchangeRateSource";
    public const string LookbackBusinessDays = "indicators.exchangeRateLookbackDays";
    public const string ImportPtax = "indicators.importPtax";

    /// <summary>A rate typed by the Tenant wins over PTAX, then the legacy history (§7 question 12, recommended).</summary>
    public const string TenantFirst = "tenantFirst";

    /// <summary>PTAX wins over a typed rate, then the legacy history.</summary>
    public const string PtaxFirst = "ptaxFirst";

    public IReadOnlyList<TenantSettingDefinition> Definitions { get; } =
    [
        new(ExchangeRateSource, TenantSettingType.Text, Default: TenantFirst),
        new(LookbackBusinessDays, TenantSettingType.Integer, Default: 5L, Min: 0, Max: 10),
        new(ImportPtax, TenantSettingType.Boolean, Default: true),
    ];

    public Task<IReadOnlyList<ConfigurationProblem>> ValidateAsync(TenantSettingValues values, IReadOnlyCollection<string> keys, CancellationToken cancellationToken)
    {
        IReadOnlyList<ConfigurationProblem> problems = keys.Contains(ExchangeRateSource) && values.Text(ExchangeRateSource) is not (TenantFirst or PtaxFirst)
            ? [new ConfigurationProblem(ExchangeRateSource, "invalid-value", $"Use '{TenantFirst}' or '{PtaxFirst}'.")]
            : [];
        return Task.FromResult(problems);
    }
}
