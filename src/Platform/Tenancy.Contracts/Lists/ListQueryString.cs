using System.Globalization;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Primitives;

namespace LegalDesk.Platform.Tenancy.Contracts.Lists;

/// <summary>
/// A list's query string as the screen sends it (filters, search, status tab, sort, <c>f</c> conditions), read the way the list's
/// own endpoint binds it, so an Export (ADR-0048 §2) parses exactly what the User had on screen. Values that don't parse are
/// reported as problems on their parameter, as the endpoint would refuse them.
/// </summary>
public sealed class ListQueryString
{
    private readonly Dictionary<string, StringValues> values;
    private readonly List<ListProblem> problems = [];

    public ListQueryString(string? query)
    {
        values = new Dictionary<string, StringValues>(QueryHelpers.ParseQuery(query ?? ""), StringComparer.OrdinalIgnoreCase);
    }

    public IReadOnlyList<ListProblem> Problems => problems;

    public string? Text(string name) => values.TryGetValue(name, out var v) && !StringValues.IsNullOrEmpty(v) ? v[^1] : null;

    public string[] All(string name) => values.TryGetValue(name, out var v) ? v.Where(s => s is not null).Select(s => s!).ToArray() : [];

    public TEnum? Enum<TEnum>(string name)
        where TEnum : struct, System.Enum => Parse<TEnum>(name, t => !t.Any(char.IsAsciiDigit) && System.Enum.TryParse<TEnum>(t, ignoreCase: true, out var e) && System.Enum.IsDefined(e) ? e : null);

    public bool? Boolean(string name) => Parse(name, t => bool.TryParse(t, out var b) ? b : (bool?)null);

    public Guid? Id(string name) => Parse(name, t => Guid.TryParse(t, out var g) ? g : (Guid?)null);

    public DateOnly? Date(string name) =>
        Parse(name, t => DateOnly.TryParseExact(t, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : (DateOnly?)null);

    private T? Parse<T>(string name, Func<string, T?> parse)
        where T : struct
    {
        if (Text(name) is not { } text)
        {
            return null;
        }

        var parsed = parse(text);
        if (parsed is null)
        {
            problems.Add(new ListProblem(name, "bad-value", $"'{text}' is not a valid value for '{name}'."));
        }

        return parsed;
    }
}
