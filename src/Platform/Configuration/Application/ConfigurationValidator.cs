using System.Text.RegularExpressions;
using LegalDesk.Platform.Configuration.Contracts;
using LegalDesk.Platform.Configuration.Contracts.Expressions;

namespace LegalDesk.Platform.Configuration.Application;

/// <summary>
/// Checks a configuration document before it is published: known entities and fields, keys, the three languages
/// (ADR-0008), choice options, and every Condition (ADR-0023). A draft may be saved with problems; publishing may not.
/// </summary>
internal sealed partial class ConfigurationValidator(IEnumerable<IConfigurableEntity> entities, IExpressionEngine expressions)
{
    private readonly Dictionary<string, IConfigurableEntity> _entities = Unique(entities);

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
