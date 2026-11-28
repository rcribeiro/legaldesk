using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using LegalDesk.Platform.Configuration.Application;
using LegalDesk.Platform.Configuration.Contracts;
using LegalDesk.Platform.Configuration.Contracts.Expressions;
using LegalDesk.Platform.Configuration.Infrastructure.Expressions;
using Microsoft.Extensions.Logging.Abstractions;

namespace LegalDesk.Configuration.Tests;

/// <summary>Runs tests/conformance/layouts.json, the cases the web Layout rules also run.</summary>
public sealed class LayoutConformanceTests
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private static readonly ILayoutRules Rules = new LayoutRules(new CelExpressionEngine(), NullLogger<LayoutRules>.Instance);
    private static readonly JsonNode File = JsonNode.Parse(System.IO.File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "conformance", "layouts.json")))!;
    private static readonly JsonArray Cases = File["cases"]!.AsArray();
    private static readonly IConfigurableEntity Entity = new JsonEntity(File["entity"]!);

    public static TheoryData<string> CaseIds() => [.. Cases.Select(c => c!["id"]!.GetValue<string>())];

    [Theory]
    [MemberData(nameof(CaseIds))]
    public void Case_gives_the_expected_field_states(string id)
    {
        var c = Cases.Single(x => x!["id"]!.GetValue<string>() == id)!;
        var context = new LayoutContext(
            new ConfigurationDocument(c["customFields"].Deserialize<List<CustomField>>(Json)!, []),
            c["layout"].Deserialize<Layout>(Json)!,
            Entity,
            (Dictionary<string, object?>)FromJson(c["record"])!,
            c["user"].Deserialize<LayoutUser>(Json)!,
            DateOnly.ParseExact(c["today"]!.GetValue<string>(), "yyyy-MM-dd", CultureInfo.InvariantCulture));

        var states = Rules.Evaluate(context).ToDictionary(s => s.Key, s => Describe(s.Value));
        var expected = c["expected"]!.AsObject().ToDictionary(p => p.Key, p => p.Value!.GetValue<string>());
        Assert.Equal(expected.OrderBy(x => x.Key), states.OrderBy(x => x.Key));
        Assert.Equal(c["missingRequired"]!.AsArray().Select(x => x!.GetValue<string>()), Rules.MissingRequired(context));
    }

    private static string Describe(FieldState s) =>
        string.Join(',', new[] { s.Visible ? "visible" : "hidden", s.Required ? "required" : null, s.ReadOnly ? "readOnly" : null }.OfType<string>());

    private static object? FromJson(JsonNode? node) => node switch
    {
        null => null,
        JsonObject o => o.ToDictionary(p => p.Key, p => FromJson(p.Value)),
        JsonArray a => a.Select(FromJson).ToList(),
        JsonValue v when v.TryGetValue<bool>(out var b) => b,
        JsonValue v when v.TryGetValue<string>(out var s) => s,
        JsonValue v => v.GetValue<double>(),
        _ => throw new InvalidOperationException(),
    };

    private sealed class JsonEntity(JsonNode node) : IConfigurableEntity
    {
        public string Name { get; } = node["name"]!.GetValue<string>();
        public LocalizedText Label { get; } = new("Caso", "Matter", "Asunto");
        public IReadOnlyList<ExpressionField> StandardFields { get; } = node["standardFields"]!.AsArray()
            .Select(f => new ExpressionField(f!["name"]!.GetValue<string>(), Enum.Parse<ExpressionType>(f["type"]!.GetValue<string>())))
            .ToList();
    }
}
