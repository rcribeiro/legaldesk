using System.Text.Json.Serialization;

namespace LegalDesk.Platform.Dashboard.Contracts;

/// <summary>What a number is, so the browser formats it: minutes as h:mm, counts with grouping, money with the currency.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<ValueUnit>))]
public enum ValueUnit
{
    [JsonStringEnumMemberName("minutes")]
    Minutes,

    [JsonStringEnumMemberName("count")]
    Count,

    [JsonStringEnumMemberName("money")]
    Money,
}

/// <summary>
/// The standard shape of a <c>bar</c> Widget (and of the bar under a <c>kpi</c>): the total, how many things it covers, and at
/// most <see cref="CategoryFold.MaxCategories"/> categories, largest first, plus "others" (docs/specs/home-dashboard.md §2).
/// </summary>
public sealed record BarData(ValueUnit Unit, decimal Total, int? Count, IReadOnlyList<BarCategory> Categories);

/// <summary>One bar: its key (stable, so its colour never changes with filters), its label and its value; <see cref="Link"/> filters the list by it.</summary>
public sealed record BarCategory(string Key, string? Label, decimal Value, string? Link = null);

public static class CategoryFold
{
    /// <summary>More categories than this fold into "others" (ADR-0040 §6).</summary>
    public const int MaxCategories = 7;

    /// <summary>
    /// The <paramref name="top"/> largest categories (ties by label, then key, so the order is stable) and one
    /// <see cref="DimensionValue.OthersKey"/> category with the rest when there are more. The values always add up to the total.
    /// </summary>
    public static IReadOnlyList<BarCategory> Fold(IEnumerable<BarCategory> categories, int top = MaxCategories)
    {
        var ordered = categories
            .Where(c => c.Value != 0)
            .OrderByDescending(c => c.Value)
            .ThenBy(c => c.Label, StringComparer.CurrentCulture)
            .ThenBy(c => c.Key, StringComparer.Ordinal)
            .ToList();
        if (ordered.Count <= top)
        {
            return ordered;
        }

        var rest = ordered.Skip(top).Sum(c => c.Value);
        return [.. ordered.Take(top), new BarCategory(DimensionValue.OthersKey, null, rest)];
    }
}
