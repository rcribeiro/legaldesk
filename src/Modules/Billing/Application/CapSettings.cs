using LegalDesk.Platform.Configuration.Contracts;

namespace LegalDesk.Modules.Billing.Application;

/// <summary>
/// The Tenant Setting of capped billing (ADR-0044; billing-methods-m3.md §3.4): whether an arrangement whose overall cap is used up still
/// gets a Pre-bill, its fees cut to 0,00 so its time is billed (on), or the Billing Issue <c>cap-exhausted</c> (off, the default). SISJURI
/// preference <c>EMIPREFATLIMTOTALEXCEDIDO</c> (OBJ:6959, 7437), which the Pre-load brings.
/// </summary>
internal sealed class CapSettings : ITenantSettingsProvider
{
    public const string BillWhenCapExhausted = "billing.billWhenCapExhausted";

    public IReadOnlyList<TenantSettingDefinition> Definitions { get; } =
    [
        new(BillWhenCapExhausted, TenantSettingType.Boolean, Default: false),
    ];

    public Task<IReadOnlyList<ConfigurationProblem>> ValidateAsync(TenantSettingValues values, IReadOnlyCollection<string> keys, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<ConfigurationProblem>>([]);
}
