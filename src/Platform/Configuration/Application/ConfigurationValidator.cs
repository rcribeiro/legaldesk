using System.Text.Json;
using System.Text.RegularExpressions;
using LegalDesk.Platform.Configuration.Contracts;
using LegalDesk.Platform.Configuration.Contracts.Expressions;

namespace LegalDesk.Platform.Configuration.Application;

/// <summary>
/// Checks a configuration document before it is published: known entities and fields, keys, the three languages
/// (ADR-0008), choice options, every Condition (ADR-0023) and every Tenant Setting (ADR-0044). A draft may be saved with
/// problems; publishing may not.
/// </summary>
internal sealed partial class ConfigurationValidator(
    IEnumerable<IConfigurableEntity> entities, IExpressionEngine expressions, IEnumerable<ITenantSettingsProvider> settingsProviders)
{
    private readonly Dictionary<string, IConfigurableEntity> _entities = Unique(entities);
    private readonly List<ITenantSettingsProvider> _providers = settingsProviders.ToList();
    private Dictionary<string, TenantSettingDefinition>? _settings;

    /// <summary>Every Tenant Setting any module defines, by key.</summary>
    public IReadOnlyDictionary<string, TenantSettingDefinition> Settings => _settings ??= UniqueSettings(_providers);

    private static Dictionary<string, TenantSettingDefinition> UniqueSettings(IEnumerable<ITenantSettingsProvider> providers)
    {
        var byKey = new Dictionary<string, TenantSettingDefinition>(StringComparer.Ordinal);
        foreach (var definition in providers.SelectMany(p => p.Definitions))
        {
            if (!byKey.TryAdd(definition.Key, definition))
            {
                throw new InvalidOperationException($"Two modules define the Tenant Setting '{definition.Key}'; keys must be unique.");
            }
        }
        return byKey;
    }

    /// <summary>The effective value of every setting in <paramref name="document"/>: its own value, or the default.</summary>
    public TenantSettingValues SettingsOf(int version, ConfigurationDocument document) => new(version, Settings.ToDictionary(
        d => d.Key,
        d => document.Settings is { } set && set.TryGetValue(d.Key, out var value) && value.ValueKind is not (JsonValueKind.Null or JsonValueKind.Undefined)
            ? value
            : TenantSettingValues.ToJson(d.Value.Default),
        StringComparer.Ordinal));

    /// <summary>
    /// <see cref="Validate"/>, plus the modules' own checks of the settings (records that must exist, settings that depend on
    /// each other), which need the database. Run before anything is published.
    /// </summary>
    public async Task<IReadOnlyList<ConfigurationProblem>> ValidateForPublishAsync(
        ConfigurationDocument document, IReadOnlyCollection<string> changedSettings, CancellationToken ct)
    {
        var problems = Validate(document).ToList();
        if (changedSettings.Count == 0 || problems.Any(p => p.Path.StartsWith("settings", StringComparison.Ordinal)))
        {
            return problems; // nothing to check, or the modules' checks would get values of the wrong type
        }

        problems.AddRange(await ModuleProblemsAsync(SettingsOf(0, document), changedSettings, ct));
        return problems;
    }

    /// <summary>The modules' checks of <paramref name="keys"/> (records that must exist, settings that depend on each other).</summary>
    public async Task<IReadOnlyList<ConfigurationProblem>> ModuleProblemsAsync(TenantSettingValues values, IReadOnlyCollection<string> keys, CancellationToken ct)
    {
        var problems = new List<ConfigurationProblem>();
        foreach (var provider in _providers)
        {
            problems.AddRange(await provider.ValidateAsync(values, keys, ct));
        }
        return problems;
    }

    /// <summary>The keys whose stored values differ between two documents (a missing key and null both mean the default).</summary>
    public static IReadOnlyList<(string Key, string? Before, string? After)> SettingsDiff(ConfigurationDocument before, ConfigurationDocument after)
    {
        static string? Raw(ConfigurationDocument d, string key) =>
            d.Settings is { } s && s.TryGetValue(key, out var v) && v.ValueKind is not (JsonValueKind.Null or JsonValueKind.Undefined) ? v.GetRawText() : null;

        return (before.Settings?.Keys ?? []).Union(after.Settings?.Keys ?? [], StringComparer.Ordinal).Order(StringComparer.Ordinal)
            .Select(k => (k, Raw(before, k), Raw(after, k)))
            .Where(d => d.Item2 != d.Item3)
            .ToList();
    }

    private static Dictionary<string, IConfigurableEntity> Unique(IEnumerable<IConfigurableEntity> entities)
    {
        var byName = new Dictionary<string, IConfigurableEntity>(StringComparer.Ordinal);
        foreach (var entity in entities)
        {
            if (!byName.TryAdd(entity.Name, entity))
            {
                throw new InvalidOperationException($"Two modules register the configurable entity '{entity.Name}'; names must be unique.");
            }
        }
        return byName;
    }

    public IReadOnlyList<ConfigurationProblem> Validate(ConfigurationDocument document)
    {
        var problems = new List<ConfigurationProblem>();
        ValidateCustomFields(document.CustomFields, problems);
        ValidateLayouts(document, problems);
        ValidateSettings(document.Settings, problems);
        return problems;
    }

    /// <summary>The variables a Condition on this entity can read: the record (with <c>custom</c>), the User and today.</summary>
    public ExpressionSchema SchemaFor(IConfigurableEntity entity, IEnumerable<CustomField> customFields) => new(
        ExpressionField.Record(
            entity.Name,
            [
                .. entity.StandardFields,
                ExpressionField.Record("custom", [.. customFields.Where(f => f.Entity == entity.Name).Select(f => new ExpressionField(f.Key, TypeOf(f.Type)))]),
            ]),
        ExpressionField.Record("user", new("id", ExpressionType.Text), new("login", ExpressionType.Text), new("roles", ExpressionType.List)),
        new ExpressionField("today", ExpressionType.Date));

    private void ValidateCustomFields(IReadOnlyList<CustomField> fields, List<ConfigurationProblem> problems)
    {
        var seen = new HashSet<(string, string)>();
        for (var i = 0; i < fields.Count; i++)
        {
            var field = fields[i];
            var path = $"customFields[{i}]";
            if (!_entities.TryGetValue(field.Entity, out var entity))
            {
                problems.Add(new($"{path}.entity", "unknown-entity", $"Unknown entity '{field.Entity}'."));
                continue;
            }
            if (!FieldKey().IsMatch(field.Key))
            {
                problems.Add(new($"{path}.key", "invalid-key", $"'{field.Key}' must be camelCase letters and digits, 2 to 40 characters, starting with a lowercase letter."));
            }
            else if (!seen.Add((field.Entity, field.Key)))
            {
                problems.Add(new($"{path}.key", "duplicate-key", $"'{field.Key}' is already a Custom Field of '{field.Entity}'."));
            }
            else if (entity.StandardFields.Any(s => s.Name == field.Key))
            {
                problems.Add(new($"{path}.key", "duplicate-key", $"'{field.Key}' is already a standard field of '{field.Entity}'."));
            }

            CheckText(field.Label, $"{path}.label", problems);
            if (field.Help is not null)
            {
                CheckText(field.Help, $"{path}.help", problems);
            }

            var isChoice = field.Type is CustomFieldType.Choice or CustomFieldType.MultiChoice;
            var options = field.Options ?? [];
            if (isChoice && options.Count == 0)
            {
                problems.Add(new($"{path}.options", "missing-options", "A choice field needs at least one option."));
            }

            if (!isChoice && options.Count > 0)
            {
                problems.Add(new($"{path}.options", "unexpected-options", "Only Choice and MultiChoice fields have options."));
            }

            var optionKeys = new HashSet<string>(StringComparer.Ordinal);
            for (var j = 0; j < options.Count; j++)
            {
                if (!OptionKey().IsMatch(options[j].Key))
                {
                    problems.Add(new($"{path}.options[{j}].key", "invalid-key", $"'{options[j].Key}' must be 1 to 40 letters, digits, '-' or '_'."));
                }
                else if (!optionKeys.Add(options[j].Key))
                {
                    problems.Add(new($"{path}.options[{j}].key", "duplicate-key", $"Option '{options[j].Key}' appears twice."));
                }

                CheckText(options[j].Label, $"{path}.options[{j}].label", problems);
            }
        }
    }

    private void ValidateSettings(IReadOnlyDictionary<string, JsonElement>? settings, List<ConfigurationProblem> problems)
    {
        foreach (var (key, value) in settings ?? new Dictionary<string, JsonElement>())
        {
            var path = $"settings.{key}";
            if (!Settings.TryGetValue(key, out var definition))
            {
                problems.Add(new(path, "unknown-setting", $"There is no Tenant Setting '{key}'."));
                continue;
            }

            var valid = (definition.Type, value.ValueKind) switch
            {
                // A stored null would read as no value: a document stores only set values (the settings endpoint removes nulls).
                (TenantSettingType.Integer, JsonValueKind.Number) => value.TryGetInt64(out _),
                (TenantSettingType.Boolean, JsonValueKind.True or JsonValueKind.False) => true,
                (TenantSettingType.Text, JsonValueKind.String) => true,
                (TenantSettingType.Id, JsonValueKind.String) => Guid.TryParse(value.GetString(), out _),
                _ => false,
            };
            if (!valid)
            {
                problems.Add(new(path, "invalid-setting", $"'{key}' needs a value of type {definition.Type}."));
            }
            else if (definition.Type == TenantSettingType.Integer && value.ValueKind == JsonValueKind.Number
                && (value.GetInt64() < (definition.Min ?? long.MinValue) || value.GetInt64() > (definition.Max ?? long.MaxValue)))
            {
                problems.Add(new(path, "out-of-range", $"'{key}' must be from {definition.Min} to {definition.Max}."));
            }
        }
    }

    private void ValidateLayouts(ConfigurationDocument document, List<ConfigurationProblem> problems)
    {
        var seen = new HashSet<(string, string)>();
        for (var i = 0; i < document.Layouts.Count; i++)
        {
            var layout = document.Layouts[i];
            var path = $"layouts[{i}]";
            if (!_entities.TryGetValue(layout.Entity, out var entity))
            {
                problems.Add(new($"{path}.entity", "unknown-entity", $"Unknown entity '{layout.Entity}'."));
                continue;
            }
            if (!LayoutKey().IsMatch(layout.Key))
            {
                problems.Add(new($"{path}.key", "invalid-key", $"'{layout.Key}' must be lowercase letters, digits and '-', 2 to 40 characters."));
            }
            else if (!seen.Add((layout.Entity, layout.Key)))
            {
                problems.Add(new($"{path}.key", "duplicate-key", $"Layout '{layout.Key}' already exists for '{layout.Entity}'."));
            }

            CheckText(layout.Name, $"{path}.name", problems);
            if (layout.Sections.Count == 0)
            {
                problems.Add(new($"{path}.sections", "empty-layout", "A Layout needs at least one section."));
            }

            var customFields = document.CustomFields.Where(f => f.Entity == entity.Name).ToList();
            var known = entity.StandardFields.Select(f => f.Name).Concat(customFields.Select(f => "custom." + f.Key)).ToHashSet(StringComparer.Ordinal);
            var schema = SchemaFor(entity, customFields);
            var placed = new HashSet<string>(StringComparer.Ordinal);
            var sectionKeys = new HashSet<string>(StringComparer.Ordinal);

            for (var s = 0; s < layout.Sections.Count; s++)
            {
                var section = layout.Sections[s];
                var sectionPath = $"{path}.sections[{s}]";
                if (!LayoutKey().IsMatch(section.Key))
                {
                    problems.Add(new($"{sectionPath}.key", "invalid-key", $"'{section.Key}' must be lowercase letters, digits and '-', 2 to 40 characters."));
                }
                else if (!sectionKeys.Add(section.Key))
                {
                    problems.Add(new($"{sectionPath}.key", "duplicate-key", $"Section '{section.Key}' appears twice."));
                }

                CheckText(section.Label, $"{sectionPath}.label", problems);
                CheckCondition(section.VisibleWhen, $"{sectionPath}.visibleWhen", schema, problems);

                for (var f = 0; f < section.Fields.Count; f++)
                {
                    var field = section.Fields[f];
                    var fieldPath = $"{sectionPath}.fields[{f}]";
                    if (!known.Contains(field.Field))
                    {
                        problems.Add(new($"{fieldPath}.field", "unknown-field", $"'{field.Field}' is not a field of '{entity.Name}'."));
                    }
                    else if (!placed.Add(field.Field))
                    {
                        problems.Add(new($"{fieldPath}.field", "duplicate-field", $"'{field.Field}' is already placed in this Layout."));
                    }

                    CheckCondition(field.VisibleWhen, $"{fieldPath}.visibleWhen", schema, problems);
                    CheckCondition(field.RequiredWhen, $"{fieldPath}.requiredWhen", schema, problems);
                    CheckCondition(field.ReadOnlyWhen, $"{fieldPath}.readOnlyWhen", schema, problems);
                }
            }
        }
    }

    private void CheckCondition(string? condition, string path, ExpressionSchema schema, List<ConfigurationProblem> problems)
    {
        if (string.IsNullOrWhiteSpace(condition))
        {
            return;
        }

        foreach (var problem in expressions.Check(condition, schema))
        {
            problems.Add(new(path, problem.Code, problem.Message));
        }
    }

    private static void CheckText(LocalizedText? text, string path, List<ConfigurationProblem> problems)
    {
        if (text is null)
        {
            problems.Add(new(path, "missing-translation", "Text is required in pt-BR, en and es."));
            return;
        }
        foreach (var (language, value) in new[] { ("pt-BR", text.PtBr), ("en", text.En), ("es", text.Es) })
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                problems.Add(new($"{path}.{language}", "missing-translation", $"Text in {language} is required."));
            }
        }
    }

    private static ExpressionType TypeOf(CustomFieldType type) => type switch
    {
        CustomFieldType.Number => ExpressionType.Number,
        CustomFieldType.Money => ExpressionType.Money,
        CustomFieldType.Date => ExpressionType.Date,
        CustomFieldType.Boolean => ExpressionType.Boolean,
        CustomFieldType.MultiChoice => ExpressionType.List,
        _ => ExpressionType.Text,
    };

    [GeneratedRegex("^[a-z][a-zA-Z0-9]{1,39}$")]
    private static partial Regex FieldKey();

    [GeneratedRegex("^[a-z][a-z0-9-]{1,39}$")]
    private static partial Regex LayoutKey();

    [GeneratedRegex("^[A-Za-z0-9_-]{1,40}$")]
    private static partial Regex OptionKey();
}
