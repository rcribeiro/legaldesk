using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace LegalDesk.Platform.Configuration.Contracts;

/// <summary>The kind of value a Tenant Setting holds (glossary: Tenant Setting).</summary>
[JsonConverter(typeof(JsonStringEnumConverter<TenantSettingType>))]
public enum TenantSettingType
{
    /// <summary>A whole number, optionally between <see cref="TenantSettingDefinition.Min"/> and <see cref="TenantSettingDefinition.Max"/>.</summary>
    Integer,
    Boolean,
    Text,

    /// <summary>The id of a record another module owns (e.g. a Client). Its module checks that it exists (<see cref="ITenantSettingsProvider.ValidateAsync"/>).</summary>
    Id,
}

/// <summary>
/// A typed option that changes how the platform behaves for one Tenant (ADR-0019, ADR-0044). Its value lives in the Tenant's
/// versioned configuration (<see cref="ConfigurationDocument.Settings"/>); while none is set, <paramref name="Default"/> applies.
/// </summary>
/// <param name="Key">Unique name, <c>module.camelCase</c>, e.g. <c>timeExpense.billingIncrementMinutes</c>.</param>
/// <param name="Default">A <c>long</c>, <c>bool</c>, <c>string</c>, <c>Guid</c> or null, matching <paramref name="Type"/>.</param>
/// <param name="TemplateEligible">
/// A Workflow Template may set it (ADR-0059 §4): a billing-flow switch, never firm policy such as the Billing Increment, the Cut-off,
/// numbering or rounding. Every template file must then say its value (or leave it untouched), checked in CI.
/// </param>
public sealed record TenantSettingDefinition(
    string Key, TenantSettingType Type, object? Default = null, long? Min = null, long? Max = null, bool TemplateEligible = false);

/// <summary>
/// A module's Tenant Settings: their definitions, and the checks the Configuration module can't make itself (records that
/// must exist, settings that depend on each other). Register one per module with <c>services.AddScoped&lt;ITenantSettingsProvider, …&gt;()</c>.
/// </summary>
public interface ITenantSettingsProvider
{
    IReadOnlyList<TenantSettingDefinition> Definitions { get; }

    /// <summary>
    /// Problems with the settings in <paramref name="keys"/> (those being changed; every key for the settings screen's warnings).
    /// <paramref name="values"/> are all the values that would be in effect, of the right types and ranges. Only changed settings
    /// are checked before publishing, so a reference that went stale since doesn't block unrelated changes; the settings screen
    /// shows it as a warning. Paths are <c>settings.&lt;key&gt;</c>.
    /// </summary>
    Task<IReadOnlyList<ConfigurationProblem>> ValidateAsync(TenantSettingValues values, IReadOnlyCollection<string> keys, CancellationToken cancellationToken);
}

/// <summary>Reads and changes the current Tenant's settings. Every change publishes a new configuration version (ADR-0044).</summary>
public interface ITenantSettings
{
    /// <summary>
    /// Every defined setting's value in the published configuration, or its default. Cached like the configuration: a change
    /// clears this instance's cache at once; other API instances see it within 30 seconds.
    /// </summary>
    Task<TenantSettingValues> GetAsync(CancellationToken cancellationToken);

    /// <summary>Settings whose stored value no longer passes its module's checks (e.g. a Client that is gone), as warnings.</summary>
    Task<IReadOnlyList<ConfigurationProblem>> WarningsAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Publishes a new configuration version that differs from the published one only in <paramref name="values"/> (a JSON null
    /// sets a setting back to its default). Refused when <paramref name="basedOn"/> is given and another version was published
    /// since. Nothing is published when no value changes. A pending draft is left alone; publishing it later is refused as stale.
    /// Each changed setting is audited with its value before and after.
    /// </summary>
    Task<TenantSettingsChange> ChangeAsync(
        int? basedOn, IReadOnlyDictionary<string, JsonElement> values, string user, string? comment, CancellationToken cancellationToken);

    /// <summary>
    /// The Pre-load's change: as <see cref="ChangeAsync"/> without a version check, and each template-eligible setting in
    /// <paramref name="values"/> is recorded as a value the firm chose in the legacy system, whatever it is (even the default), so a
    /// Workflow Template never overrides it by default (ADR-0059 §3, §8).
    /// </summary>
    Task<TenantSettingsChange> PreloadAsync(IReadOnlyDictionary<string, JsonElement> values, string user, string? comment, CancellationToken cancellationToken);
}

/// <summary>The outcome of <see cref="ITenantSettings.ChangeAsync"/>: the published version, or why nothing was published.</summary>
public sealed record TenantSettingsChange(int? Version, bool Changed, string? ConflictMessage, IReadOnlyList<ConfigurationProblem> Problems)
{
    public static TenantSettingsChange Published(int version, bool changed) => new(version, changed, null, []);
    public static TenantSettingsChange Conflict(string message) => new(null, false, message, []);
    public static TenantSettingsChange Invalid(IReadOnlyList<ConfigurationProblem> problems) => new(null, false, null, problems);
}

/// <summary>The value of every defined Tenant Setting, defaults applied, in configuration version <see cref="Version"/>.</summary>
public sealed class TenantSettingValues(int version, IReadOnlyDictionary<string, JsonElement> values)
{
    public int Version { get; } = version;

    /// <summary>Every setting by key, as JSON (null when unset and without a default).</summary>
    public IReadOnlyDictionary<string, JsonElement> All { get; } = values;

    public long Integer(string key) => Value(key) is { ValueKind: JsonValueKind.Number } v ? v.GetInt64() : 0;

    public bool Boolean(string key) => Value(key) is { ValueKind: JsonValueKind.True };

    public string? Text(string key) => Value(key) is { ValueKind: JsonValueKind.String } v ? v.GetString() : null;

    public Guid? Id(string key) => Value(key) is { ValueKind: JsonValueKind.String } v && Guid.TryParse(v.GetString(), out var id) ? id : null;

    private JsonElement? Value(string key) =>
        All.TryGetValue(key, out var value) ? value : throw new KeyNotFoundException($"No Tenant Setting '{key}' is defined.");

    /// <summary>A setting value as JSON: what the configuration document stores.</summary>
    public static JsonElement ToJson(object? value) => value switch
    {
        null => JsonSerializer.SerializeToElement<object?>(null),
        Guid id => JsonSerializer.SerializeToElement(id.ToString("D", CultureInfo.InvariantCulture)),
        _ => JsonSerializer.SerializeToElement(value, value.GetType()),
    };
}
