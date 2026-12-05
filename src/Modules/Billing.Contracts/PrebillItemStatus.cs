using System.Text.Json;

namespace LegalDesk.Modules.Billing.Contracts;

/// <summary>
/// The status a Pre-bill's Time Entries must reach after an act's commit (docs/specs/invoices.md §3.4.1): <c>billed</c> (Invoices
/// issued), <c>on-prebill</c> (an Invoice cancelled to correct: back on the Pre-bill, Unbilled) or <c>released</c> (an Invoice cancelled
/// and the Pre-bill released: Unbilled, off it).
/// </summary>
public static class PrebillItemTargets
{
    public const string Billed = "billed";
    public const string OnPrebill = "on-prebill";
    public const string Released = "released";

    public static readonly IReadOnlyList<string> All = [Billed, OnPrebill, Released];
}

/// <summary>
/// The outbox message Billing writes in the commit of an act that changes the status of a Pre-bill's Time Entries (§3.4.1): its
/// generation (one at a time per Pre-bill), the target, and for <c>billed</c> the Invoice the entries point to (the first by number of
/// the Issuance). Time &amp; Expense applies it in batches and answers with <see cref="PrebillItemStatusDone"/>.
/// </summary>
public sealed record PrebillItemStatus(Guid PrebillId, int Generation, string Target, Guid? InvoiceRef)
{
    public const string Kind = "prebill-item-status";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public string ToJson() => JsonSerializer.Serialize(this, Json);

    public static PrebillItemStatus FromJson(string json) =>
        JsonSerializer.Deserialize<PrebillItemStatus>(json, Json) ?? throw new FormatException("An empty prebill-item-status message.");
}

/// <summary>
/// Time &amp; Expense finished applying <see cref="Generation"/> (of <see cref="Target"/>) to every Time Entry of the Pre-bill (§3.4.1):
/// Billing then freezes (billed) or thaws the entries' valuations (ADR-0041 §5) and records the generation done when it is still the
/// Pre-bill's current one.
/// </summary>
public sealed record PrebillItemStatusDone(Guid PrebillId, int Generation, string Target)
{
    public const string Kind = "prebill-item-status-done";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public string ToJson() => JsonSerializer.Serialize(this, Json);

    public static PrebillItemStatusDone FromJson(string json) =>
        JsonSerializer.Deserialize<PrebillItemStatusDone>(json, Json) ?? throw new FormatException("An empty prebill-item-status-done message.");
}

/// <summary>
/// The Time Entries a Pre-bill holds, for Time &amp; Expense's item-status consumer (§3.4.1): its time lines' entry ids by keyset on the
/// unique <c>prebill_line (prebill_id, source_id)</c>, never OFFSET.
/// </summary>
public interface IPrebillLineSources
{
    /// <summary>
    /// At most <paramref name="take"/> (1 to 5,000) entry ids of the Pre-bill's time lines after <paramref name="after"/>, in ascending
    /// order (the database's order of the ids; the caller passes back the last one it got).
    /// </summary>
    Task<IReadOnlyList<Guid>> TimeEntriesAsync(Guid prebillId, Guid? after, int take, CancellationToken cancellationToken);

    /// <summary>How many time lines the Pre-bill holds (its stored line count of that kind), for the progress the screens show.</summary>
    Task<int> TimeEntryCountAsync(Guid prebillId, CancellationToken cancellationToken);
}
