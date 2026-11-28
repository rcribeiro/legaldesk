using System.Globalization;
using System.Text.Json.Nodes;
using LegalDesk.Platform.Configuration.Contracts.Expressions;
using LegalDesk.Platform.Configuration.Infrastructure.Expressions;

namespace LegalDesk.Configuration.Tests;

/// <summary>Runs tests/conformance/expressions.json, the cases the web engine also runs (ADR-0023).</summary>
public sealed class ExpressionConformanceTests
{
    private static readonly IExpressionEngine Engine = new CelExpressionEngine();

    private static readonly JsonArray Cases = JsonNode.Parse(
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "conformance", "expressions.json")))!["cases"]!.AsArray();

    public static TheoryData<string> CaseIds() => [.. Cases.Select(c => c!["id"]!.GetValue<string>())];

    [Theory]
    [MemberData(nameof(CaseIds))]
    public void Case_gives_the_expected_result(string id)
    {
        var c = Cases.Single(x => x!["id"]!.GetValue<string>() == id)!;
        var expression = c["expression"]!.GetValue<string>();
        var variables = c["context"]!.AsObject().ToDictionary(p => p.Key, p => FromJson(p.Value));
        var expected = c["expected"];

        if (expected is JsonObject o && o.ContainsKey("error"))
        {
            Assert.Throws<ExpressionException>(() => Engine.Evaluate(expression, variables));
            return;
        }

        var actual = Engine.Evaluate(expression, variables);
        Assert.Equal(Canonical(expected), Canonical(actual));
    }

    /// <summary>JSON input as the browser sees it: every number is a double (a JS number).</summary>
    private static object? FromJson(JsonNode? node) => node switch
    {
        null => null,
        JsonObject o => o.ToDictionary(p => p.Key, p => FromJson(p.Value)),
        JsonArray a => a.Select(FromJson).ToList(),
        JsonValue v when v.TryGetValue<bool>(out var b) => b,
        JsonValue v when v.TryGetValue<string>(out var s) => s,
        JsonValue v => v.GetValue<double>(),
        _ => throw new InvalidOperationException($"Unexpected JSON node {node.GetType().Name}"),
    };

    /// <summary>Numbers compare as exact decimals of their shortest form (65 == 65.0); everything else as text.</summary>
    private static string Canonical(object? value) => value switch
    {
        null => "null",
        bool b => b ? "true" : "false",
        double d => decimal.Parse(d.ToString("R", CultureInfo.InvariantCulture), NumberStyles.Float, CultureInfo.InvariantCulture).ToString(CultureInfo.InvariantCulture).TrimEnd('0').TrimEnd('.'),
        long or int => Convert.ToString(value, CultureInfo.InvariantCulture)!,
        JsonValue v when v.TryGetValue<bool>(out var b) => b ? "true" : "false",
        JsonValue v when v.TryGetValue<string>(out var s) => s,
        JsonValue v => Canonical(v.GetValue<double>()),
        _ => value.ToString() ?? "",
    };
}
