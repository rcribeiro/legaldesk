using System.Collections;
using System.Globalization;
using LegalDesk.Platform.Configuration.Contracts;

namespace LegalDesk.Platform.Configuration.Application;

/// <summary>Server-side validation of a record's Custom Fields and Layout-required fields (see <see cref="IRecordValidator"/>).</summary>
internal sealed class RecordValidator(IConfigurationReader reader, IEnumerable<IConfigurableEntity> entities, ILayoutRules rules) : IRecordValidator
{
    private const int MaxText = 500;
    private const int MaxLongText = 10_000;

    public async Task<IReadOnlyList<ConfigurationProblem>> ValidateAsync(
        string entity, IReadOnlyDictionary<string, object?> record, LayoutUser user, DateOnly today, CancellationToken cancellationToken, string layout = "default")
    {
        var definition = entities.FirstOrDefault(e => e.Name == entity)
            ?? throw new InvalidOperationException($"'{entity}' is not a configurable entity.");
        var configuration = (await reader.GetPublishedAsync(cancellationToken)).Document;
        var fields = configuration.CustomFields.Where(f => f.Entity == entity).ToDictionary(f => f.Key, StringComparer.Ordinal);
        var values = record.GetValueOrDefault("custom") as IReadOnlyDictionary<string, object?> ?? new Dictionary<string, object?>();
        var problems = new List<ConfigurationProblem>();

        foreach (var (key, value) in values)
        {
            if (!fields.TryGetValue(key, out var field))
            {
                problems.Add(new($"custom.{key}", "unknown-field", $"'{key}' is not a Custom Field of '{entity}'."));
            }
            else if (value is not null && TypeProblem(field, value) is { } message)
            {
                problems.Add(new($"custom.{key}", "invalid-value", message));
            }
        }

        var chosen = configuration.Layouts.FirstOrDefault(l => l.Entity == entity && l.Key == layout);
        IEnumerable<string> missing = chosen is not null
            ? rules.MissingRequired(new LayoutContext(configuration, chosen, definition, record, user, today))
            : fields.Values.Where(f => f.Required && IsEmpty(values.GetValueOrDefault(f.Key))).Select(f => "custom." + f.Key);
        foreach (var path in missing.Where(p => problems.All(x => x.Path != p)))
        {
            problems.Add(new(path, "required", "This field is required."));
        }

        return problems;
    }

    private static string? TypeProblem(CustomField field, object value) => field.Type switch
    {
        CustomFieldType.Text => value is string s ? (s.Length <= MaxText ? null : $"At most {MaxText} characters.") : "Must be text.",
        CustomFieldType.LongText => value is string s ? (s.Length <= MaxLongText ? null : $"At most {MaxLongText} characters.") : "Must be text.",
        CustomFieldType.Number or CustomFieldType.Money => value is double or decimal or long or int ? null : "Must be a number.",
        CustomFieldType.Boolean => value is bool ? null : "Must be true or false.",
        CustomFieldType.Date => value is DateOnly || (value is string d && DateOnly.TryParseExact(d, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _))
            ? null : "Must be a date (yyyy-MM-dd).",
        CustomFieldType.Choice => value is string c && Options(field).Contains(c) ? null : "Must be one of the field's options.",
        CustomFieldType.MultiChoice => value is IEnumerable list and not string && list.Cast<object?>().ToList() is var items
            && items.All(i => i is string k && Options(field).Contains(k)) && items.Distinct().Count() == items.Count
            ? null : "Must be a list of the field's options, each once.",
        _ => null,
    };

    private static HashSet<string> Options(CustomField field) => (field.Options ?? []).Select(o => o.Key).ToHashSet(StringComparer.Ordinal);

    private static bool IsEmpty(object? value) => value switch
    {
        null => true,
        string s => string.IsNullOrWhiteSpace(s),
        ICollection c => c.Count == 0,
        _ => false,
    };
}
