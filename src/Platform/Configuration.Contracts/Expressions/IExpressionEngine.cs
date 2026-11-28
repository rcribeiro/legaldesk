namespace LegalDesk.Platform.Configuration.Contracts.Expressions;

/// <summary>
/// Checks and evaluates Conditions and Formulas written in CEL (ADR-0023). The browser runs the same rules
/// (web/src/configuration/expressions.ts); tests/conformance/expressions.json keeps both sides identical.
/// A Condition or Formula only reads the variables it is given; it never queries or changes data.
/// </summary>
public interface IExpressionEngine
{
    /// <summary>
    /// Checks a Condition or Formula before it is saved: syntax, field paths against the schema, and known functions.
    /// Returns no problems when it is valid.
    /// </summary>
    IReadOnlyList<ExpressionProblem> Check(string expression, ExpressionSchema schema);

    /// <summary>
    /// Evaluates a Condition or Formula. Variables are converted with <see cref="ExpressionValues.From"/>
    /// (decimal to double, dates to ISO strings). Compiled expressions are cached.
    /// </summary>
    /// <exception cref="ExpressionException">The expression is invalid, or fails at runtime (unknown field, wrong type, division by zero).</exception>
    object? Evaluate(string expression, IReadOnlyDictionary<string, object?> variables);

    /// <summary>Evaluates a Condition, which must return true or false.</summary>
    /// <exception cref="ExpressionException">The expression fails or does not return a boolean.</exception>
    bool EvaluateCondition(string expression, IReadOnlyDictionary<string, object?> variables) =>
        Evaluate(expression, variables) is bool result
            ? result
            : throw new ExpressionException($"A Condition must return true or false: {expression}");
}

/// <summary>A problem found when checking a Condition or Formula, in terms a Tenant Admin can act on.</summary>
/// <param name="Message">What is wrong (English; the editor translates by <paramref name="Code"/>).</param>
/// <param name="Code">Stable code: <c>syntax</c>, <c>unknown-field</c>, <c>unknown-function</c>.</param>
/// <param name="Path">The field path or function name involved, if any.</param>
public sealed record ExpressionProblem(string Code, string Message, string? Path = null);

/// <summary>A Condition or Formula that cannot be compiled or evaluated.</summary>
public sealed class ExpressionException(string message, Exception? inner = null) : Exception(message, inner);
