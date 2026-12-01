using System.Text.Json;
using System.Text.Json.Serialization;

namespace LegalDesk.Modules.TimeExpense.Contracts;

/// <summary>
/// Which entries a change touches (the outbox message's scope, ADR-0041 §3), published by Time &amp; Expense (entries, Professional Periods) and Billing (rates): entries themselves, Matters (with their children that
/// inherit), Clients, Rate Tables (the Matters whose terms use them), billed-as Professionals, or every entry (an engine change).
/// </summary>
public sealed record ValuationScope(
    IReadOnlyList<Guid>? Entries = null, IReadOnlyList<Guid>? Matters = null, IReadOnlyList<Guid>? Clients = null, IReadOnlyList<Guid>? Tables = null,
    IReadOnlyList<Guid>? Professionals = null, bool All = false)
{
    /// <summary>The outbox kind of valuation changes.</summary>
    public const string Kind = "valuation";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull };

    public string ToJson() => JsonSerializer.Serialize(this, Json);

    public static ValuationScope FromJson(string json) => JsonSerializer.Deserialize<ValuationScope>(json, Json) ?? new();

    /// <summary>Scopes small enough for one message (≤ 4,000 characters): 90 ids each.</summary>
    public static IEnumerable<ValuationScope> Chunked(IEnumerable<Guid> ids, Func<Guid[], ValuationScope> make) => ids.Distinct().Chunk(90).Select(make);
}
