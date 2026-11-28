using LegalDesk.Platform.Configuration.Contracts.Expressions;
using LegalDesk.Platform.Configuration.Infrastructure.Expressions;

namespace LegalDesk.Configuration.Tests;

/// <summary>.NET-side behaviour that the conformance file cannot express: typed inputs and Condition results.</summary>
public sealed class ExpressionEvaluationTests
{
    private static readonly IExpressionEngine Engine = new CelExpressionEngine();

    [Fact]
    public void Domain_values_are_converted_like_the_browser_sees_them()
    {
        var matter = new Dictionary<string, object?>
        {
            ["claimValue"] = 750_000.00m,
            ["openingDate"] = new DateOnly(2026, 3, 15),
            ["parties"] = new[] { new Dictionary<string, object?> { ["role"] = "Autor" } },
            ["instalments"] = 3,
        };
        var variables = new Dictionary<string, object?> { ["matter"] = matter };

        Assert.True(Engine.EvaluateCondition(
            "matter.claimValue > 500000.0 && matter.openingDate >= '2026-01-01' && matter.parties.exists(p, p.role == 'Autor') && matter.instalments == 3",
            variables));
    }

    [Fact]
    public void A_Condition_must_return_a_boolean() =>
        Assert.Throws<ExpressionException>(() => Engine.EvaluateCondition("1 + 1", new Dictionary<string, object?>()));

    [Fact]
    public void Syntax_errors_are_expression_exceptions() =>
        Assert.Throws<ExpressionException>(() => Engine.Evaluate("1 +", new Dictionary<string, object?>()));

    [Fact]
    public void Unsupported_values_are_rejected() =>
        Assert.Throws<ExpressionException>(() => ExpressionValues.From(new object()));
}
