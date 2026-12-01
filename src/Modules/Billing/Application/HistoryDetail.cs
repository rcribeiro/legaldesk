using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using LegalDesk.Modules.Billing.Contracts;
using LegalDesk.Modules.Billing.Domain;
using LegalDesk.Modules.Legal.Contracts;

namespace LegalDesk.Modules.Billing.Application;

/// <summary>
/// A Billing Arrangement history row's changes as data the screen words in the User's language (docs/specs/billing-arrangements.md
/// §7, "History"): <c>{"v":1,"items":[...],"more":n}</c>, each item a field with its value before and after, the Payors before and
/// after, or one coverage row (Matter Code, item kind, months) before and after. Values are stored as they are (ISO months,
/// decimal shares with a point); rows written before this format hold plain text, which the screen shows as it is.
/// </summary>
internal static class HistoryDetail
{
    public const int Version = 1;

    /// <summary>A text value is cut to this many characters in the history (a long narrative stays readable).</summary>
    private const int ValueMaxLength = 300;

    public static JsonObject Field(string field, string before, string after) => new()
    {
        ["field"] = field,
        ["before"] = Cut(before),
        ["after"] = Cut(after),
    };

    public static JsonObject Payors(IReadOnlyList<PayorLine> before, IReadOnlyList<PayorLine> after) => new()
    {
        ["field"] = "payors",
        ["before"] = PayorArray(before),
        ["after"] = PayorArray(after),
    };

    public static JsonObject Coverage(string matter, ItemKind kind, CoverageSpan? before, CoverageSpan? after) => new()
    {
        ["field"] = "coverage",
        ["matter"] = matter,
        ["kind"] = kind.ToString(),
        ["before"] = Span(before),
        ["after"] = Span(after),
    };

    /// <summary>The coverage rows that differ between two sets: added, removed, or with another last month.</summary>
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
            if (was?.To != @is?.To || was is null || @is is null)
            {
                yield return Coverage(row.Matter, row.Kind, was?.Span, @is?.Span);
            }
        }
    }

    /// <summary>The detail column's text: the items that fit in <paramref name="maxLength"/>, and how many more there were.</summary>
    public static string? Serialize(IReadOnlyList<JsonObject> items, int maxLength)
    {
        if (items.Count == 0)
        {
            return null;
        }

        for (var keep = items.Count; keep >= 0; keep--)
        {
            var root = new JsonObject
            {
                ["v"] = Version,
                ["items"] = new JsonArray([.. items.Take(keep).Select(i => i.DeepClone())]),
            };
            if (keep < items.Count)
            {
                root["more"] = items.Count - keep;
            }

            var text = root.ToJsonString(Options);
            if (text.Length <= maxLength)
            {
                return text;
            }
        }

        return null;
    }

    private static readonly JsonSerializerOptions Options = new() { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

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

    private static JsonArray PayorArray(IReadOnlyList<PayorLine> payors) =>
        new([.. payors.Select(p => (JsonNode)new JsonObject
        {
            ["name"] = Cut(p.Name),
            ["share"] = p.Share.ToString("0.00", CultureInfo.InvariantCulture),
            ["po"] = p.PoNumber,
        })]);

    private static JsonObject? Span(CoverageSpan? span) => span is null
        ? null
        : new JsonObject { ["from"] = Months.Text(span.From), ["to"] = span.To is { } to ? Months.Text(to) : null };
}

/// <summary>A Payor as the history shows it: the Person's name, the share (a decimal percentage) and the PO number.</summary>
internal sealed record PayorLine(string Name, decimal Share, string? PoNumber);

/// <summary>The months a coverage row covers; <paramref name="To"/> null while it has no end.</summary>
internal sealed record CoverageSpan(DateOnly From, DateOnly? To);

/// <summary>A coverage row as the history shows it: the Matter Code, the kind of item and its months.</summary>
internal sealed record CoverageLine(string Matter, ItemKind Kind, DateOnly From, DateOnly? To)
{
    public CoverageSpan Span => new(From, To);

    public static IReadOnlyList<CoverageLine> Of(IEnumerable<BillingCoverage> rows, IReadOnlyDictionary<Guid, MatterSummary> found) =>
        [.. rows.Select(r => new CoverageLine(BillingArrangementService.MatterLabel(found.GetValueOrDefault(r.MatterId), r.MatterId), r.ItemKind, r.FromMonth, r.ToMonth))];
}
