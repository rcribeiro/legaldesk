using LegalDesk.Platform.Configuration.Contracts;

namespace LegalDesk.Modules.Billing.Application;

/// <summary>
/// The Tenant Settings of fixed-fee billing (ADR-0044, ADR-0055; prebill-emission.md §3.4 step 5): how many days before its due
/// date an instalment is billed (SISJURI <c>SUGVENCNAC</c> / <c>SUGVENCINTER</c>, OBJ:463-470), national and in a foreign
/// currency, and whether a fixed-fee arrangement's billable time in an instalment's reference period goes on the Pre-bill
/// with the instalment at 0,00 (SISJURI <c>VINCTSFATFIXO</c>, OBJ:7019-7058, 7628). Defaults pending the Domain Expert
/// (prebill-emission.md §8 questions 1 and 2).
/// </summary>
internal sealed class FixedFeeSettings : ITenantSettingsProvider
{
    public const string InstalmentLeadDays = "billing.instalmentLeadDays";
    public const string InstalmentLeadDaysForeign = "billing.instalmentLeadDaysForeign";
    public const string FixedFeeConsumesTime = "billing.fixedFeeConsumesTime";

    public IReadOnlyList<TenantSettingDefinition> Definitions { get; } =
    [
        new(InstalmentLeadDays, TenantSettingType.Integer, Default: 0L, Min: 0, Max: 365),
        new(InstalmentLeadDaysForeign, TenantSettingType.Integer, Default: 0L, Min: 0, Max: 365),
        new(FixedFeeConsumesTime, TenantSettingType.Boolean, Default: true),
    ];

    public Task<IReadOnlyList<ConfigurationProblem>> ValidateAsync(TenantSettingValues values, IReadOnlyCollection<string> keys, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<ConfigurationProblem>>([]);
}
