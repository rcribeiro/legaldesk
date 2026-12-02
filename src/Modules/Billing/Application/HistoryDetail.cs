using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using LegalDesk.Modules.Billing.Contracts;
using LegalDesk.Modules.Billing.Domain;
using LegalDesk.Modules.Legal.Contracts;

namespace LegalDesk.Modules.Billing.Application;

/// <summary>
/// A Billing Arrangement history row's changes as data the screen words in the User's language (docs/specs/billing-arrangements.md
/// §7, "History"): <c>{"v":1,"items":[...],"more":n}</c>, each item a field with its value before and after, or one coverage row
/// (Matter Code, item kind, months, Matter discount) before and after. Values are stored as they are (ISO months, decimal
/// percentages with a point); rows written before this format hold plain text, which the screen shows as it is.
/// </summary>
internal static class HistoryDetail
{
    public const int Version = 1;

    /// <summary>A text value is cut to this many characters in the history (a long narrative stays readable).</summary>
    private const int ValueMaxLength = 300;

    private static readonly JsonSerializerOptions Options = new() { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    public static JsonObject Field(string field, string before, string after) => new()
    {
        ["field"] = field,
        ["before"] = Cut(before),
        ["after"] = Cut(after),
    };

    public static JsonObject Coverage(string matter, ItemKind kind, CoverageSpan? before, CoverageSpan? after) => new()
    {
        ["field"] = "coverage",
        ["matter"] = matter,
        ["kind"] = kind.ToString(),
        ["before"] = Span(before),
        ["after"] = Span(after),
    };

    /// <summary>The coverage rows that differ between two sets: added, removed, or with another last month or Matter discount.</summary>
    public static IEnumerable<JsonObject> CoverageDiff(IReadOnlyList<CoverageLine> before, IReadOnlyList<CoverageLine> after)
    {
        var old = before.ToDictionary(r => (r.Matter, r.Kind, r.From));
        var now = after.ToDictionary(r => (r.Matter, r.Kind, r.From));
        foreach (var row in before.Concat(after).DistinctBy(r => (r.Matter, r.Kind, r.From))
                     .OrderBy(r => r.Matter, StringComparer.Ordinal).ThenBy(r => r.Kind).ThenBy(r => r.From))
        {
            var key = (row.Matter, row.Kind, row.From);
            var was = old.GetValueOrDefault(key);
            var @is = now.GetValueOrDefault(key);
            if (was is null || @is is null || was.Span != @is.Span)
            {
                yield return Coverage(row.Matter, row.Kind, was?.Span, @is?.Span);
            }
        }
    }

    /// <summary>
    /// The detail column's text: the items that fit in <paramref name="maxLength"/> (whole, never cut mid-JSON), and how many more
    /// there were. Each item is serialized once and the longest prefix that fits is kept: linear in the items (a rule-16 move can
    /// note thousands of child Matters).
    /// </summary>
    public static string? Serialize(IReadOnlyList<JsonObject> items, int maxLength)
    {
        if (items.Count == 0)
        {
            return null;
        }

        var head = $"{{\"v\":{Version},\"items\":[";
        var texts = new List<string>(); // serialized only until the column is full
        static int Tail(int more) => more == 0 ? 2 : 10 + more.ToString(CultureInfo.InvariantCulture).Length; // ]} or ],"more":n}

        // The longest prefix whose items fit with the marker of what is left out.
        var length = head.Length;
        var best = length + Tail(items.Count) <= maxLength ? 0 : -1;
        for (var keep = 1; keep <= items.Count; keep++)
        {
            texts.Add(items[keep - 1].ToJsonString(Options));
            length += (keep > 1 ? 1 : 0) + texts[keep - 1].Length;
            if (length > maxLength)
            {
                break;
            }

            if (length + Tail(items.Count - keep) <= maxLength)
            {
                best = keep;
            }
        }

        if (best < 0)
        {
            return null;
        }

        var builder = new System.Text.StringBuilder(maxLength);
        builder.Append(head).AppendJoin(',', texts.Take(best)).Append(']');
        if (best < items.Count)
        {
            builder.Append(",\"more\":").Append((items.Count - best).ToString(CultureInfo.InvariantCulture));
        }

        return builder.Append('}').ToString();
    }

    /// <summary>A value cut to <see cref="ValueMaxLength"/>, never between the two halves of a surrogate pair (an emoji).</summary>
    internal static string Cut(string value)
    {
        if (value.Length <= ValueMaxLength)
        {
            return value;
        }

        var end = ValueMaxLength - 1;
        if (char.IsHighSurrogate(value[end - 1]))
        {
            end--;
        }

        return value[..end] + "…";
    }

    private static JsonObject? Span(CoverageSpan? span)
    {
        if (span is null)
        {
            return null;
        }

        var o = new JsonObject { ["from"] = Months.Text(span.From), ["to"] = span.To is { } to ? Months.Text(to) : null };
        if (span.DiscountPercent is { } d)
        {
            o["discount"] = d.ToString("0.00", CultureInfo.InvariantCulture);
        }

        return o;
    }
}

/// <summary>The months a coverage row covers (<paramref name="To"/> null while it has no end) and its Matter discount.</summary>
internal sealed record CoverageSpan(DateOnly From, DateOnly? To, decimal? DiscountPercent = null);

/// <summary>A coverage row as the history shows it: the Matter Code, the kind of item, its months and its Matter discount.</summary>
internal sealed record CoverageLine(string Matter, ItemKind Kind, DateOnly From, DateOnly? To, decimal? DiscountPercent)
{
    public CoverageSpan Span => new(From, To, DiscountPercent);

    public static IReadOnlyList<CoverageLine> Of(IEnumerable<BillingCoverage> rows, IReadOnlyDictionary<Guid, MatterSummary> found) =>
        [.. rows.Select(r => new CoverageLine(MatterLabel(found.GetValueOrDefault(r.MatterId), r.MatterId), r.ItemKind, r.FromMonth, r.ToMonth, r.MatterDiscountPercent))];

    /// <summary>How every screen writes a Matter: its Matter Code (ADR-0049), or client code/number for a summary without one.</summary>
    internal static string MatterLabel(MatterSummary? matter, Guid id) =>
        matter is null ? id.ToString() : matter.Code.Length > 0 ? matter.Code : $"{matter.ClientCode}/{matter.Number}";
}
