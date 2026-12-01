using LegalDesk.Platform.Configuration.Contracts;

namespace LegalDesk.Platform.Calendar.Application;

/// <summary>
/// The Calendar's Tenant Setting (ADR-0044, ADR-0054 §11): whether the yearly reminder adds next year's national holidays by law
/// itself instead of only telling the administrators (off by default: holidays change the Cut-off, so a person reviews them).
/// </summary>
internal sealed class CalendarSettings : ITenantSettingsProvider
{
    public const string AutoAddNationalHolidays = "calendar.autoAddNationalHolidays";

    public IReadOnlyList<TenantSettingDefinition> Definitions { get; } =
        [new(AutoAddNationalHolidays, TenantSettingType.Boolean, Default: false)];

    public Task<IReadOnlyList<ConfigurationProblem>> ValidateAsync(TenantSettingValues values, IReadOnlyCollection<string> keys, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<ConfigurationProblem>>([]);
}
