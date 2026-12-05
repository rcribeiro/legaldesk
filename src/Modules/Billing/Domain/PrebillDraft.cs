using LegalDesk.Modules.TimeExpense.Contracts;

namespace LegalDesk.Modules.Billing.Domain;

/// <summary>
/// What a unit's generator decided for one arrangement (docs/specs/prebill-emission.md §3.4): a Pre-bill to write, Billing Issues to
/// raise, or nothing to bill. A Billing Issue is an outcome, never an exception that escapes the unit (ADR-0047 §3).
/// </summary>
public abstract record PrebillUnitResult;

/// <summary>A Pre-bill to write, with the items to link at the versions the generator read.</summary>
public sealed record PrebillGenerated(PrebillDraft Draft) : PrebillUnitResult;

/// <summary>Causes that keep the arrangement's Pre-bill from being correct: one Billing Issue each (billing-arrangements §13).</summary>
public sealed record PrebillIssuesFound(IReadOnlyList<EmissionIssue> Issues) : PrebillUnitResult;

/// <summary>
/// Billing Issues another service already raised and keeps (the valuation drain's <c>valuation-pending</c>): the unit ends with them,
/// raising nothing itself.
/// </summary>

/// <summary>No line results; <paramref name="Note"/> says which open Pre-bills hold the rest (spec §3.4 step 8).</summary>
public sealed record PrebillNothingToBill(string? Note = null) : PrebillUnitResult;

/// <summary>
/// A Pre-bill as computed: the snapshot (JSON, spec §3.3), sections, lines, discounts and Payor amounts in the Pre-bill's currency,
/// rounded by the money function (spec §3.6); the writer stores them as they are and sums the totals.
/// </summary>
public sealed record PrebillDraft(
    string Currency,
    string Snapshot,
    string EngineVersion,
    IReadOnlyList<PrebillDraftSection> Sections,
    IReadOnlyList<PrebillDraftLine> Lines,
    IReadOnlyList<PrebillDraftDiscount> Discounts,
    IReadOnlyList<PrebillDraftPayorAmount> PayorAmounts,
    IReadOnlyList<PrebillItemVersion> TimeEntries,
    Guid? BillingAttorneyId = null,
    Guid? BillingOfficeId = null,
    IReadOnlyList<PrebillItemVersion>? Instalments = null,
    IReadOnlyList<PrebillDraftPeriod>? Periods = null,
    IReadOnlyList<PrebillDraftCapMove>? CapMoves = null,
    PrebillMathTerms? Terms = null,
    IReadOnlyList<StoredGroup>? Groups = null,
    PrebillDraftStaged? Staged = null,
    IReadOnlyDictionary<Guid, (decimal Gross, decimal Discounts)>? PayorSumsByMatter = null)
{
    /// <summary>The Exchange Rates it used, frozen on it (billing-methods-m3b.md §3.4): one per pair; empty in one currency.</summary>
    public IReadOnlyList<FrozenRate> ExchangeRates { get; init; } = [];

    /// <summary>The Payors whose invoices are in another currency: that currency and the frozen rate from the Pre-bill's (§3.4).</summary>
    public IReadOnlyDictionary<Guid, (string Currency, decimal Rate)>? PayorCurrencies { get; init; }

    /// <summary>The instalments' corrected amounts (billing-methods-m3b.md §3.3), written to each as what the Pre-bill billed.</summary>
    public IReadOnlyDictionary<Guid, decimal>? CorrectedInstalments { get; init; }
}

/// <summary>
/// The time lines left in the Item Stage (prebill-review §4 "Set-based emission"): the writer inserts them with one <c>INSERT … SELECT</c>
/// and links the staged entries, so no line enters memory (the reconciliation's sums below).
/// Per Matter: its lines, minutes and exact value in the Pre-bill's currency (Σ value × factor).
/// </summary>
public sealed record PrebillDraftStaged(PrebillLineKind Kind, int Count, IReadOnlyDictionary<Guid, (int Lines, int Minutes, decimal Value)> PerMatter)
{
    /// <summary>Time valued in another currency: each Rate Table currency's frozen rate, the lines' factor (billing-methods-m3b.md §3.4); null in one currency.</summary>
    public IReadOnlyDictionary<string, decimal>? Factors { get; init; }
}

/// <summary>
/// What the Pre-bill moves of its arrangement's caps (billing-methods-m3.md §3.4-3.6): the unit writes each as a Cap Ledger row and adds it
/// to the arrangement's running amounts, in its transaction. Signed as the ledger: Reserve and Carry positive, Draw negative.
/// </summary>
public sealed record PrebillDraftCapMove(CapLedgerKind Kind, decimal Amount, string Currency);

/// <summary>
/// A Minimum Period the Pre-bill bills (billing-methods-m3.md §3.6): <paramref name="Exists"/> when its row is there (open: a cancelled
/// Pre-bill reopened it); <paramref name="Billed"/> is what the period bills.
/// </summary>
public sealed record PrebillDraftPeriod(Guid Id, bool Exists, BillingPeriodKind Kind, DateOnly From, DateOnly To, decimal Billed);

/// <summary>A Matter section in Matter code order (<paramref name="Position"/> from 1).</summary>
public sealed record PrebillDraftSection(Guid MatterId, int Position, decimal FeesGross, decimal Discounts, decimal Expenses = 0m);

public sealed record PrebillDraftLine(
    PrebillLineKind Kind,
    Guid SourceId,
    Guid MatterId,
    DateOnly Day,
    decimal Value,
    decimal Factor = 1m,
    int? Minutes = null,
    decimal? Rate = null,
    string? RateCurrency = null,
    Guid? BilledAsId = null,
    Guid? CategoryId = null,
    Guid? InvoiceCategoryId = null,
    Guid? ValuationId = null,
    string? Fingerprint = null,
    string? ReviewState = null,
    string? Instalment = null,
    int? WorkedMinutes = null,
    Guid? WorkedById = null,
    Guid? ActivityTypeId = null,
    int? ProductiveMinutes = null);

public sealed record PrebillDraftDiscount(
    Guid MatterId, Guid? PayorId, string Source, Guid? SourceId, string Label, decimal? Percent, decimal Base, decimal Amount, bool Itemised, int Position,
    DateOnly? Month = null);

/// <summary>A Payor's amounts: per Matter, or (emission, <paramref name="MatterId"/> empty) its sums over the Pre-bill.</summary>
public sealed record PrebillDraftPayorAmount(Guid PayorId, int PayorPosition, Guid MatterId, string ItemKind, decimal Gross, decimal Discounts);

/// <summary>
/// One cause found by a unit: a Billing Issue code (billing-arrangements §13), the Matter and month it is about, how many items it
/// keeps from billing, and its parameters for the message (JSON; codes and names only, never personal data).
/// </summary>
public sealed record EmissionIssue(string Code, Guid MatterId, DateOnly Month, int Items, string? Detail = null);
