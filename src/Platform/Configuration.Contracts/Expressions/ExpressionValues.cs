using System.Collections;
using System.Globalization;

namespace LegalDesk.Platform.Configuration.Contracts.Expressions;

/// <summary>
/// Converts .NET values into the values Conditions and Formulas see, the same as the browser does:
/// whole numbers stay whole (CEL int), decimal and floating numbers become double, dates become ISO strings,
/// records become maps and sequences become lists.
/// </summary>
public static class ExpressionValues
{
    public static object? From(object? value) => value switch
    {
        null => null,
        string or bool or long or double => value,
        int i => (long)i,
        short s => (long)s,
        decimal m => (double)m,
        float f => (double)f,
        DateOnly d => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
        DateTime dt => dt.ToString("O", CultureInfo.InvariantCulture),
        DateTimeOffset dto => dto.ToString("O", CultureInfo.InvariantCulture),
        Guid g => g.ToString(),
        Enum e => e.ToString(),
        IDictionary map => map.Keys.Cast<object>().ToDictionary(k => Convert.ToString(k, CultureInfo.InvariantCulture)!, k => From(map[k])),
        IEnumerable list => list.Cast<object?>().Select(From).ToList(),
        _ => throw new ExpressionException($"Values of type {value.GetType().Name} cannot be used in a Condition or Formula."),
    };

    /// <summary>Converts a set of named variables.</summary>
    public static IReadOnlyDictionary<string, object?> Variables(IEnumerable<KeyValuePair<string, object?>> variables) =>
        variables.ToDictionary(v => v.Key, v => From(v.Value));
}
