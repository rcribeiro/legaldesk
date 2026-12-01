using System.Text.Json;
using System.Text.Json.Serialization;

namespace LegalDesk.Platform.Messaging.Contracts;

/// <summary>
/// Which entries a change touches (the outbox message's scope, ADR-0041 §3), published by Time &amp; Expense (entries, Professional Periods) and Billing (rates): entries themselves, Matters (with their children that
/// inherit), Clients, Rate Tables (the Matters whose terms use them), billed-as Professionals, or every entry (an engine change).
/// A message naming entries also names their Matters before and after the change (<see cref="EntryMatters"/>), so a Pre-bill can
/// tell whether it touches its Matters without reading the entries.
/// </summary>
public sealed record ValuationScope(
    IReadOnlyList<Guid>? Entries = null, IReadOnlyList<Guid>? Matters = null, IReadOnlyList<Guid>? Clients = null, IReadOnlyList<Guid>? Tables = null,
    IReadOnlyList<Guid>? Professionals = null, bool All = false, IReadOnlyList<Guid>? EntryMatters = null)
{
    /// <summary>The outbox kind of valuation changes.</summary>
    public const string Kind = "valuation";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull };

    public string ToJson() => JsonSerializer.Serialize(this, Json);

    public static ValuationScope FromJson(string json) => JsonSerializer.Deserialize<ValuationScope>(json, Json) ?? new();

    /// <summary>
    /// Scopes small enough for one message (≤ 4,000 characters): 90 ids each, in id order, so the same change always gives the same
    /// messages (identical pending ones coalesce).
    /// </summary>
    public static IEnumerable<ValuationScope> Chunked(IEnumerable<Guid> ids, Func<Guid[], ValuationScope> make) => ids.Distinct().Order().Chunk(90).Select(make);

    /// <summary>Entries with the Matters each was on before and after the change: 30 entries a message, so ids stay under 90.</summary>
    public static IEnumerable<ValuationScope> ForEntries(IEnumerable<(Guid Entry, Guid Before, Guid After)> changes) =>
        changes.DistinctBy(c => c.Entry).OrderBy(c => c.Entry).Chunk(30).Select(chunk => new ValuationScope(
            Entries: [.. chunk.Select(c => c.Entry)],
            EntryMatters: [.. chunk.SelectMany(c => new[] { c.Before, c.After }).Distinct().Order()]));
}
