using System.Text.Json;
using System.Text.Json.Serialization;

namespace LegalDesk.Platform.Configuration.Contracts;

/// <summary>
/// A Tenant's whole runtime configuration (ADR-0019), versioned as one JSON document: exportable, testable in a
/// sandbox and promoted to production as-is. Dossier Types and Custom Records join it with the golden module.
/// <paramref name="Settings"/> holds the Tenant Settings that differ from their defaults, by key (ADR-0035; see
/// <see cref="ITenantSettings"/>); null or missing in documents published before settings existed.
/// </summary>
public sealed record ConfigurationDocument(
    IReadOnlyList<CustomField> CustomFields, IReadOnlyList<Layout> Layouts, IReadOnlyDictionary<string, JsonElement>? Settings = null)
{
    public static readonly ConfigurationDocument Empty = new([], []);
}

/// <summary>Text in the three product languages (ADR-0008). All three are required.</summary>
public sealed record LocalizedText(
    [property: JsonPropertyName("pt-BR")] string PtBr,
    [property: JsonPropertyName("en")] string En,
    [property: JsonPropertyName("es")] string Es);

/// <summary>An extra field a Tenant adds to a standard entity such as a Client or Matter (glossary: Custom Field).</summary>
/// <param name="Entity">The entity it extends, e.g. <c>matter</c> (see <see cref="IConfigurableEntity"/>).</param>
/// <param name="Key">camelCase key, unique per entity; Conditions read it as <c>matter.custom.key</c>.</param>
/// <param name="Help">Field help shown next to the field (ADR-0013).</param>
public sealed record CustomField(
    string Entity,
    string Key,
    LocalizedText Label,
    CustomFieldType Type,
    bool Required = false,
    IReadOnlyList<ChoiceOption>? Options = null,
    LocalizedText? Help = null);

[JsonConverter(typeof(JsonStringEnumConverter<CustomFieldType>))]
public enum CustomFieldType
{
    Text,
    LongText,
    Number,
    Money,
    Date,
    Boolean,
    Choice,
    MultiChoice,
}

/// <summary>One option of a Choice or MultiChoice Custom Field.</summary>
public sealed record ChoiceOption(string Key, LocalizedText Label);

/// <summary>The configured arrangement of a screen for an entity (glossary: Layout).</summary>
public sealed record Layout(string Entity, string Key, LocalizedText Name, IReadOnlyList<LayoutSection> Sections);

/// <summary>A group of fields in a Layout, optionally shown only when a Condition holds.</summary>
public sealed record LayoutSection(string Key, LocalizedText Label, IReadOnlyList<LayoutField> Fields, string? VisibleWhen = null);

/// <summary>
/// A field placed in a Layout: a standard field name (<c>status</c>) or a Custom Field (<c>custom.courtRegion</c>).
/// Each rule is a Condition (CEL, ADR-0023); empty means always visible, never conditionally required or read-only.
/// </summary>
public sealed record LayoutField(string Field, string? VisibleWhen = null, string? RequiredWhen = null, string? ReadOnlyWhen = null);

/// <summary>A problem that prevents publishing a configuration, located by a JSON-like path.</summary>
/// <param name="Path">Where it is, e.g. <c>layouts[0].sections[1].fields[2].visibleWhen</c>.</param>
/// <param name="Code">Stable code the editor translates, e.g. <c>unknown-field</c>, <c>missing-translation</c>.</param>
public sealed record ConfigurationProblem(string Path, string Code, string Message);
