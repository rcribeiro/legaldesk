using LegalDesk.Platform.Configuration.Application;
using LegalDesk.Platform.Configuration.Contracts;
using LegalDesk.Platform.Configuration.Contracts.Expressions;
using LegalDesk.Platform.Configuration.Infrastructure.Expressions;

namespace LegalDesk.Configuration.Tests;

/// <summary>The rules a configuration must pass before it is published (ADR-0008, ADR-0019, ADR-0023).</summary>
public sealed class ConfigurationValidatorTests
{
    private static readonly ConfigurationValidator Validator = new([new Matter()], new CelExpressionEngine());
    private static readonly LocalizedText Text = new("Texto", "Text", "Texto");

    private static CustomField Field(string key = "courtRegion", CustomFieldType type = CustomFieldType.Text, LocalizedText? label = null, IReadOnlyList<ChoiceOption>? options = null) =>
        new("matter", key, label ?? Text, type, Options: options);

    private static Layout LayoutWith(params LayoutField[] fields) =>
        new("matter", "default", Text, [new LayoutSection("main", Text, fields)]);

    private static IReadOnlyList<string> Codes(ConfigurationDocument document) =>
        Validator.Validate(document).Select(p => $"{p.Path}:{p.Code}").ToList();

    [Fact]
    public void A_complete_configuration_has_no_problems() =>
        Assert.Empty(Codes(new(
            [Field(), Field("urgency", CustomFieldType.Choice, options: [new("high", Text), new("low", Text)])],
            [LayoutWith(new LayoutField("title"), new LayoutField("custom.courtRegion", VisibleWhen: "matter.custom.urgency == 'high' && 'user' in user.roles"))])));

    [Fact]
    public void Every_text_needs_all_three_languages() =>
        Assert.Equal(["customFields[0].label.en:missing-translation", "customFields[0].label.es:missing-translation"],
            Codes(new([Field(label: new("Região", "", " "))], [])));

    [Theory]
    [InlineData("CourtRegion", "invalid-key")]
    [InlineData("court_region", "invalid-key")]
    [InlineData("x", "invalid-key")]
    [InlineData("status", "duplicate-key")]
    public void Custom_Field_keys_are_camelCase_and_do_not_clash_with_standard_fields(string key, string code) =>
        Assert.Equal([$"customFields[0].key:{code}"], Codes(new([Field(key)], [])));

    [Fact]
    public void Custom_Field_keys_are_unique_per_entity() =>
        Assert.Equal(["customFields[1].key:duplicate-key"], Codes(new([Field(), Field()], [])));

    [Fact]
    public void Choices_need_options_and_other_types_must_not_have_them() =>
        Assert.Equal(["customFields[0].options:missing-options", "customFields[1].options:unexpected-options"],
            Codes(new([Field("a1", CustomFieldType.Choice), Field("b1", CustomFieldType.Number, options: [new("x", Text)])], [])));

    [Fact]
    public void Unknown_entities_are_reported() =>
        Assert.Equal(["customFields[0].entity:unknown-entity", "layouts[0].entity:unknown-entity"],
            Codes(new([Field() with { Entity = "invoice" }], [LayoutWith() with { Entity = "invoice" }])));

    [Fact]
    public void Layouts_place_only_known_fields_and_each_field_once() =>
        Assert.Equal(["layouts[0].sections[0].fields[1].field:unknown-field", "layouts[0].sections[0].fields[2].field:duplicate-field"],
            Codes(new([Field()], [LayoutWith(new LayoutField("title"), new LayoutField("custom.missing"), new LayoutField("title"))])));

    [Fact]
    public void Conditions_are_checked_against_the_entity_and_its_Custom_Fields() =>
        Assert.Equal(["layouts[0].sections[0].fields[0].requiredWhen:unknown-field", "layouts[0].sections[0].fields[0].readOnlyWhen:syntax"],
            Codes(new([Field()], [LayoutWith(new LayoutField("title", RequiredWhen: "matter.custom.courtRegon == 'SP'", ReadOnlyWhen: "matter.status =="))])));

    [Fact]
    public void An_empty_Layout_is_reported() =>
        Assert.Equal(["layouts[0].sections:empty-layout"], Codes(new([], [new Layout("matter", "default", Text, [])])));

    private sealed class Matter : IConfigurableEntity
    {
        public string Name => "matter";
        public LocalizedText Label => new("Caso", "Matter", "Asunto");
        public IReadOnlyList<ExpressionField> StandardFields { get; } = [new("title", ExpressionType.Text), new("status", ExpressionType.Text)];
    }
}
