using LegalDesk.Platform.Configuration.Contracts;

namespace LegalDesk.Platform.Exports.Application;

/// <summary>The Exports Tenant Setting (ADR-0044): how many days an Export's file is kept after it is Ready (1 to 30, default 7).</summary>
internal sealed class ExportSettings : ITenantSettingsProvider
{
    public const string FileRetentionDays = "exports.fileRetentionDays";

    public IReadOnlyList<TenantSettingDefinition> Definitions { get; } =
        [new(FileRetentionDays, TenantSettingType.Integer, Default: 7L, Min: 1, Max: 30)];

    public Task<IReadOnlyList<ConfigurationProblem>> ValidateAsync(TenantSettingValues values, IReadOnlyCollection<string> keys, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<ConfigurationProblem>>([]);
}
