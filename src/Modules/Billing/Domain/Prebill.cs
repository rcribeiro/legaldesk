using LegalDesk.Platform.Tenancy.Contracts;

namespace LegalDesk.Modules.Billing.Domain;

/// <summary>Where a Pre-bill stands (docs/specs/prebill-emission.md §3.2). Milestone 2 has two; review and invoicing add the rest.</summary>
[System.Text.Json.Serialization.JsonConverter(typeof(System.Text.Json.Serialization.JsonStringEnumConverter<PrebillState>))]
public enum PrebillState
{
    /// <summary><i>Em revisão</i>: every generated Pre-bill starts here.</summary>
    InReview,

    /// <summary><i>Cancelada</i>: its items were released; it never comes back.</summary>
    Canceled,
}

/// <summary>
/// A Pre-bill (glossary; ADR-0045 §9, ADR-0055): one Billing Arrangement's billable items of a fees period, made by one Pre-bill Batch
/// unit. Header, Matter sections, lines linked to the items they bill, discount lines and Payor amounts, plus an immutable snapshot
/// of the arrangement's terms as the unit read them, so it can be shown, explained and audited without reading the arrangement again.
/// Its history is an event log (<see cref="PrebillEvent"/>, ADR-0055 §5).
/// </summary>
public sealed class Prebill : IVersioned
{
    public const int ReasonMaxLength = 2000;

    private Prebill()
    {
        Currency = Snapshot = ItemKinds = EngineVersion = GeneratedBy = "";
    }

    public Guid Id { get; private set; }

    /// <summary>Sequential per Tenant, reserved by the unit; a rolled-back unit loses its number (gaps allowed, as SISJURI's sequence).</summary>
    public long Number { get; private set; }

    public Guid ArrangementId { get; private set; }
    public Guid ClientId { get; private set; }
    public PrebillState State { get; private set; }

    /// <summary>First day billed; null: everything pending up to <see cref="FeesTo"/>.</summary>
    public DateOnly? FeesFrom { get; private set; }

    public DateOnly FeesTo { get; private set; }

    /// <summary>The Item Kinds billed, comma-separated (M2: <c>Fees</c>).</summary>
    public string ItemKinds { get; private set; }

    public string Currency { get; private set; }
    public Guid? BillingAttorneyId { get; private set; }
    public Guid? BillingOfficeId { get; private set; }

    /// <summary>The arrangement's terms as the unit read them (JSON, spec §3.3). Never changed after generation.</summary>
    public string Snapshot { get; private set; }

    public decimal FeesGross { get; private set; }
    public decimal Discounts { get; private set; }
    public decimal FeesNet { get; private set; }
    public decimal Expenses { get; private set; }
    public decimal Total { get; private set; }

    /// <summary>Lines and minutes, for the list without reading the lines.</summary>
    public int LineCount { get; private set; }

    public int Minutes { get; private set; }
    public int MatterCount { get; private set; }

    /// <summary>The version of the money function that computed it (spec §3.6).</summary>
    public string EngineVersion { get; private set; }

    /// <summary>
    /// The money function's input but the time, as emission built it (<see cref="PrebillMathTerms"/>, JSON; prebill-review §3.8). Never
    /// changed. Null on Pre-bills generated before it was kept: those are not recomputed (cancel and generate again).
    /// </summary>
    public string? MathTerms { get; private set; }

    /// <summary>A line's Time Entry was revalued while the Pre-bill is in review (ADR-0041 §5); the line keeps its value.</summary>
    public bool ValuesChanged { get; private set; }

    /// <summary>The difference the revaluations would make, in the Pre-bill's currency.</summary>
    public decimal? ValuesChangedBy { get; private set; }

    public Guid? BatchId { get; private set; }
    public Guid? BatchUnitId { get; private set; }
    public string GeneratedBy { get; private set; }
    public DateTimeOffset GeneratedAt { get; private set; }
    public string? CanceledBy { get; private set; }
    public DateTimeOffset? CanceledAt { get; private set; }
    public string? CancelReason { get; private set; }
    public int Version { get; private set; }

    void IVersioned.IncrementVersion() => Version++;

    internal static Prebill Generate(
        long number, Guid arrangementId, Guid clientId, DateOnly? feesFrom, DateOnly feesTo, string itemKinds, string currency, Guid? billingAttorneyId,
        Guid? billingOfficeId, string snapshot, string engineVersion, Guid? batchId, Guid? batchUnitId, string user, DateTimeOffset now, string? mathTerms = null) => new()
        {
            MathTerms = mathTerms,
            Id = Guid.CreateVersion7(now),
            Number = number,
            ArrangementId = arrangementId,
            ClientId = clientId,
            State = PrebillState.InReview,
            FeesFrom = feesFrom,
            FeesTo = feesTo,
            ItemKinds = itemKinds,
            Currency = currency,
            BillingAttorneyId = billingAttorneyId,
            BillingOfficeId = billingOfficeId,
            Snapshot = snapshot,
            EngineVersion = engineVersion,
            BatchId = batchId,
            BatchUnitId = batchUnitId,
            GeneratedBy = user,
            GeneratedAt = now,
            Version = 1,
        };

    /// <summary>Totals are sums of the stored, rounded amounts of the sections; never rounded again (spec §3.6 step 7).</summary>
    internal void Totals(IReadOnlyCollection<PrebillMatter> sections, int lines, int minutes)
    {
        FeesGross = sections.Sum(s => s.FeesGross);
        Discounts = sections.Sum(s => s.Discounts);
        FeesNet = sections.Sum(s => s.FeesNet);
        Expenses = sections.Sum(s => s.Expenses);
        Total = FeesNet + Expenses;
        LineCount = lines;
        Minutes = minutes;
        MatterCount = sections.Count;
    }

    /// <summary>
    /// The current valuations of its lines differ by <paramref name="by"/> (null: they match again); the lines never change (ADR-0041 §5).
    /// True when that changed what the header says.
    /// </summary>
    internal bool MarkValuesChanged(decimal? by)
    {
        if (ValuesChanged == (by is not null) && ValuesChangedBy == by)
        {
            return false;
        }

        ValuesChanged = by is not null;
        ValuesChangedBy = by;
        return true;
    }

    /// <summary><i>Em revisão</i> → <i>Cancelada</i> with a reason (spec §3.2). The caller releases the items in the same transaction.</summary>
    internal void Cancel(string reason, string user, DateTimeOffset now)
    {
        State = PrebillState.Canceled;
        CancelReason = reason;
        CanceledBy = user;
        CanceledAt = now;
    }
}

/// <summary>A Pre-bill's section for one Matter (<i>Seção do caso</i>): one per Matter with at least one line.</summary>
public sealed class PrebillMatter
{
    private PrebillMatter()
    {
    }

    public Guid Id { get; private set; }
    public Guid PrebillId { get; private set; }
    public Guid MatterId { get; private set; }

    /// <summary>Its place on the Pre-bill (Matter code order).</summary>
    public int Position { get; private set; }

    /// <summary>Σ of its rounding groups plus its instalment lines (spec §3.6 step 1).</summary>
    public decimal FeesGross { get; private set; }

    public decimal Discounts { get; private set; }
    public decimal FeesNet { get; private set; }
    public decimal Expenses { get; private set; }
    public int Lines { get; private set; }
    public int Minutes { get; private set; }

    /// <summary>
    /// What reviewers edit (its lines, its reviewer discounts, instructions, state): edits send it and are refused <c>stale</c> when it
    /// moved (prebill-review §3.8.2). Only acts that change those bump it.
    /// </summary>
    public int ContentVersion { get; private set; } = 1;

    /// <summary>Its derived amounts: bumped by every recompute that changes them, never checked by edits (§3.8.2).</summary>
    public int AmountsVersion { get; private set; } = 1;

    /// <summary>
    /// An edit changed its amounts and the Pre-bill's terms span its Matters: its spread amounts wait for the re-spread job (§3.8.4) and
    /// show "recalculando". Its lines, minutes and groups are current.
    /// </summary>
    public bool SpreadPending { get; private set; }

    /// <summary>The re-spread's result for this section (prebill-review §3.8.4): its amounts, lines added or taken, and a new amounts version.</summary>
    internal void Respread(decimal gross, decimal discounts, int linesAdded)
    {
        FeesGross = gross;
        Discounts = discounts;
        FeesNet = gross - discounts;
        Lines += linesAdded;
        SpreadPending = false;
        AmountsVersion++;
    }

    internal static PrebillMatter Create(Guid prebillId, Guid matterId, int position, decimal feesGross, decimal discounts, decimal expenses, int lines, int minutes, DateTimeOffset now) => new()
    {
        Id = Guid.CreateVersion7(now),
        PrebillId = prebillId,
        MatterId = matterId,
        Position = position,
        FeesGross = feesGross,
        Discounts = discounts,
        FeesNet = feesGross - discounts,
        Expenses = expenses,
        Lines = lines,
        Minutes = minutes,
    };
}

/// <summary>What a Pre-bill line bills (spec §3.1). Milestone 3 adds the other kinds with each method's Spec.</summary>
[System.Text.Json.Serialization.JsonConverter(typeof(System.Text.Json.Serialization.JsonStringEnumConverter<PrebillLineKind>))]
public enum PrebillLineKind
{
    /// <summary>A Time Entry at its valuation.</summary>
    Time,

    /// <summary>A Fixed-fee Instalment.</summary>
    Instalment,

    /// <summary>A Time Entry consumed by a fixed-fee instalment, at 0 (<i>Incluído no honorário fixo</i>).</summary>
    TimeInFixedFee,

    /// <summary>
    /// What takes a Minimum Period's hours to what it bills (billing-methods-m3.md §3.3): positive, the complement to the minimum;
    /// negative, the discount on the minimum or the hours its allowance covers. Its source is the <see cref="BillingPeriod"/>.
    /// </summary>
    MinimumAdjustment,

    /// <summary>
    /// What a Misto Excess Period's Allowance covers (billing-methods-m3.md §3.2): negative, so the period's hours bill only their excess
    /// ("Franquia do contrato"). Its source is the <see cref="BillingPeriod"/>, as for <see cref="MinimumAdjustment"/>.
    /// </summary>
    ExcessAllowance,

    /// <summary>
    /// "Excedente do limite por fatura" (billing-methods-m3.md §3.5): the fees above the per-invoice cap, negative, carried to later Pre-bills
    /// (Cap Ledger <c>Carry</c>). Its source is a per-Pre-bill id, not an item.
    /// </summary>
    InvoiceCapExcess,

    /// <summary>"Saldo de faturas anteriores" (§3.5): drawn from the Carried Balance up to the per-invoice cap, positive (Cap Ledger <c>Draw</c>).</summary>
    CarriedBalanceDraw,

    /// <summary>"Excedente do limite do contrato" (§3.4): the fees above what is left of the overall cap, negative.</summary>
    OverallCapExcess,
}

/// <summary>
/// One billed item (spec §3.1): it links to its source and copies only what decides its amount (ADR-0055 §2). Text that cannot change
/// while the item is on the Pre-bill (Narrative, Activity Type, codes) is read from the item, which is locked.
/// </summary>
public sealed class PrebillLine
{
    private PrebillLine()
    {
    }

    public Guid Id { get; private set; }
    public Guid PrebillId { get; private set; }
    public PrebillLineKind Kind { get; private set; }

    /// <summary>The Time Entry or Fixed-fee Instalment billed; unique among the Pre-bill's lines.</summary>
    public Guid SourceId { get; private set; }

    public Guid MatterId { get; private set; }

    /// <summary>The section's position, so a section's lines are read in order by one index.</summary>
    public int MatterPosition { get; private set; }

    /// <summary>The Time Entry's day, or the instalment's due date.</summary>
    public DateOnly Day { get; private set; }

    /// <summary>
    /// The line's place in its section's default order (prebill-review §3.15, §4), from 1: dense at generation, by day and then item;
    /// a line added later takes the next after the section's highest, and a removed one leaves a gap. The lines page reads by keyset on
    /// it, and a scrollbar jump seeks to it (<c>line_ordinal &gt;= N</c>), one index seek instead of OFFSET.
    /// </summary>
    public int LineOrdinal { get; private set; }

    public Guid? BilledAsId { get; private set; }
    public Guid? CategoryId { get; private set; }
    public Guid? InvoiceCategoryId { get; private set; }

    /// <summary>The entry's Billable Time at generation (ADR-0053 §8).</summary>
    public int? Minutes { get; private set; }

    public decimal? Rate { get; private set; }
    public string? RateCurrency { get; private set; }

    /// <summary>The value in the rate's currency (raw or in cents per the Tenant's rounding mode).</summary>
    public decimal Value { get; private set; }

    /// <summary>To the Pre-bill's currency; 1 in milestone 2.</summary>
    public decimal Factor { get; private set; }

    public Guid? ValuationId { get; private set; }
    public string? Fingerprint { get; private set; }

    /// <summary>The entry's approval and Billing Review states at generation, for display (time-review-by-matter §3.3).</summary>
    public string? ReviewState { get; private set; }

    /// <summary>Reserved for the Pre-bill review Spec (ADR-0053 §4): null in milestone 2.</summary>
    public int? OverrideMinutes { get; private set; }

    public bool? OverrideBillable { get; private set; }
    public Guid? OverrideBilledAsId { get; private set; }
    public string? OverrideNarrative { get; private set; }

    /// <summary>For an instalment: "3/12", its reference period, base value and description (billing-arrangements §4.1).</summary>
    public string? Instalment { get; private set; }

    internal static PrebillLine Create(Guid prebillId, int matterPosition, int lineOrdinal, PrebillDraftLine line, DateTimeOffset now) => new()
    {
        LineOrdinal = lineOrdinal,
        Id = Guid.CreateVersion7(now),
        PrebillId = prebillId,
        Kind = line.Kind,
        SourceId = line.SourceId,
        MatterId = line.MatterId,
        MatterPosition = matterPosition,
        Day = line.Day,
        BilledAsId = line.BilledAsId,
        CategoryId = line.CategoryId,
        InvoiceCategoryId = line.InvoiceCategoryId,
        Minutes = line.Minutes,
        Rate = line.Rate,
        RateCurrency = line.RateCurrency,
        Value = line.Value,
        Factor = line.Factor,
        ValuationId = line.ValuationId,
        Fingerprint = line.Fingerprint,
        ReviewState = line.ReviewState,
        Instalment = line.Instalment,
    };
}

/// <summary>A discount on a Matter section, itemised (ADR-0045 §5; billing-arrangements §3 print order).</summary>
public sealed class PrebillDiscount
{
    private PrebillDiscount()
    {
        Source = Label = "";
    }

    public Guid Id { get; private set; }
    public Guid PrebillId { get; private set; }
    public Guid MatterId { get; private set; }

    /// <summary>The Payor it applies to; null: all.</summary>
    public Guid? PayorId { get; private set; }

    /// <summary>Where it comes from: <c>arrangement</c>, <c>matter</c>, <c>payor</c>; later <c>invoice</c>, <c>cap-excess</c>.</summary>
    public string Source { get; private set; }

    public Guid? SourceId { get; private set; }

    /// <summary>The text printed, in the invoice language.</summary>
    public string Label { get; private set; }

    public bool Percentage { get; private set; }
    public decimal? Percent { get; private set; }
    public decimal Base { get; private set; }
    public decimal Amount { get; private set; }
    public bool Itemised { get; private set; }
    public int Position { get; private set; }

    /// <summary>The month whose fees it discounts (first day), when the Pre-bill is split by month (spec §3.6 step 3); null otherwise.</summary>
    public DateOnly? Month { get; private set; }

    internal static PrebillDiscount Create(Guid prebillId, PrebillDraftDiscount d, DateTimeOffset now) => new()
    {
        Id = Guid.CreateVersion7(now),
        PrebillId = prebillId,
        MatterId = d.MatterId,
        PayorId = d.PayorId,
        Source = d.Source,
        SourceId = d.SourceId,
        Label = d.Label,
        Percentage = d.Percent is not null,
        Percent = d.Percent,
        Base = d.Base,
        Amount = d.Amount,
        Itemised = d.Itemised,
        Position = d.Position,
        Month = d.Month,
    };
}

/// <summary>A Payor's part of a Matter's amounts of one Item Kind; Σ over Payors = the Matter's amounts exactly (spec §3.6 step 6).</summary>
public sealed class PrebillPayorAmount
{
    private PrebillPayorAmount()
    {
        ItemKind = "";
    }

    public Guid Id { get; private set; }
    public Guid PrebillId { get; private set; }

    /// <summary>The Payor's id in the snapshot, and its position there.</summary>
    public Guid PayorId { get; private set; }

    public int PayorPosition { get; private set; }
    public Guid MatterId { get; private set; }
    public string ItemKind { get; private set; }
    public decimal Gross { get; private set; }
    public decimal Discounts { get; private set; }
    public decimal Net { get; private set; }

    internal static PrebillPayorAmount Create(Guid prebillId, PrebillDraftPayorAmount p, DateTimeOffset now) => new()
    {
        Id = Guid.CreateVersion7(now),
        PrebillId = prebillId,
        PayorId = p.PayorId,
        PayorPosition = p.PayorPosition,
        MatterId = p.MatterId,
        ItemKind = p.ItemKind,
        Gross = p.Gross,
        Discounts = p.Discounts,
        Net = p.Gross - p.Discounts,
    };
}

/// <summary>
/// One Payor's totals on a Pre-bill (docs/specs/prebill-review.md §3.1, §3.8.1): the sums of its <see cref="PrebillPayorAmount"/> rows,
/// never rounded again, so the Pre-bill page reads one row per Payor instead of Payors × Matters. Written at generation; the review's
/// recompute adds each difference to it. The Person, share and own discount are copied from the snapshot, so a page names the Payors
/// and splits a Matter's amounts over them (<see cref="PrebillMath.SplitSection"/>, on read) without reading the snapshot.
/// </summary>
public sealed class PrebillPayorTotal
{
    private PrebillPayorTotal()
    {
    }

    public Guid Id { get; private set; }
    public Guid PrebillId { get; private set; }

    /// <summary>The Payor's id in the snapshot, and its position there (from 1).</summary>
    public Guid PayorId { get; private set; }

    public int PayorPosition { get; private set; }

    /// <summary>The Payor's Person, from the snapshot; null when unknown (rows backfilled for a Payor no longer on its arrangement).</summary>
    public Guid? PersonId { get; private set; }

    /// <summary>The Payor's share in percent, from the snapshot.</summary>
    public decimal? Share { get; private set; }

    /// <summary>The Payor's own discount (%), replacing the arrangement's percentage discounts on its part; null when it has none.</summary>
    public decimal? OwnDiscountPercent { get; private set; }

    public decimal Gross { get; private set; }
    public decimal Discounts { get; private set; }
    public decimal Net { get; private set; }

    /// <summary>
    /// The Pre-bill's Payor × Matter rows are still stored (<c>prebill_payor_amount</c>, written before 2026-12-02) and pages read them
    /// instead of splitting on read: until the migration's check retires them, and always for Pre-bills that left review. Never true
    /// for a Pre-bill generated since (prebill-review §3.8.9).
    /// </summary>
    public bool SplitStored { get; private set; }

    /// <summary>The stored Payor × Matter rows were checked against the split on read and deleted.</summary>
    internal void SplitRetired() => SplitStored = false;

    /// <summary>The Person, share and own discount as the snapshot keeps them (the migration's backfill leaves them empty).</summary>
    internal void TakeFromSnapshot(SnapshotPayor? payor)
    {
        PersonId = payor?.PersonId;
        Share = payor?.Share;
        OwnDiscountPercent = payor?.OwnDiscountPercent;
    }

    /// <summary>The Payor's sums as the re-spread computed them (prebill-review §3.8.4).</summary>
    internal void Set(decimal gross, decimal discounts)
    {
        Gross = gross;
        Discounts = discounts;
        Net = gross - discounts;
    }

    /// <summary>The Payor as <see cref="PrebillMath.SplitSection"/> takes it.</summary>
    public MathPayor AsMathPayor() => new(PayorId, Share ?? 0m, OwnDiscountPercent);

    /// <summary>One row per Payor of <paramref name="amounts"/>, in position order: the sums of its rows (spec §3.8.1).</summary>
    internal static IEnumerable<PrebillPayorTotal> Of(Guid prebillId, IEnumerable<PrebillDraftPayorAmount> amounts, IReadOnlyDictionary<Guid, SnapshotPayor> payors, DateTimeOffset now) =>
        amounts.GroupBy(a => (a.PayorId, a.PayorPosition)).OrderBy(g => g.Key.PayorPosition).Select(g =>
        {
            var gross = g.Sum(a => a.Gross);
            var discounts = g.Sum(a => a.Discounts);
            var payor = payors.GetValueOrDefault(g.Key.PayorId);
            return new PrebillPayorTotal
            {
                Id = Guid.CreateVersion7(now),
                PrebillId = prebillId,
                PayorId = g.Key.PayorId,
                PayorPosition = g.Key.PayorPosition,
                PersonId = payor?.PersonId,
                Share = payor?.Share,
                OwnDiscountPercent = payor?.OwnDiscountPercent,
                Gross = gross,
                Discounts = discounts,
                Net = gross - discounts,
            };
        });
}

/// <summary>What happened to a Pre-bill (spec §3.1 History); review adds its own kinds later.</summary>
[System.Text.Json.Serialization.JsonConverter(typeof(System.Text.Json.Serialization.JsonStringEnumConverter<PrebillEventKind>))]
public enum PrebillEventKind
{
    Generated,
    ValuesChanged,
    Canceled,

    /// <summary>An instruction or invoice text added, edited or deleted (prebill-review.md §3.7); its detail names the level and kind.</summary>
    Instruction,
}

/// <summary>
/// One change of a Pre-bill, append-only: who, when, the version it produced, and the values before and after as JSON (ADR-0055 §5:
/// an event log instead of a copy of the Pre-bill per revision).
/// </summary>
public sealed class PrebillEvent
{
    private PrebillEvent()
    {
        By = "";
    }

    public Guid Id { get; private set; }
    public Guid PrebillId { get; private set; }
    public PrebillEventKind Kind { get; private set; }
    public DateTimeOffset At { get; private set; }
    public string By { get; private set; }
    public int Version { get; private set; }
    public string? Reason { get; private set; }

    /// <summary>JSON: counts at generation; before and after for changes.</summary>
    public string? Detail { get; private set; }

    internal static PrebillEvent Record(Guid prebillId, PrebillEventKind kind, string by, DateTimeOffset now, int version, string? reason = null, string? detail = null) => new()
    {
        Id = Guid.CreateVersion7(now),
        PrebillId = prebillId,
        Kind = kind,
        At = now,
        By = by,
        Version = version,
        Reason = reason,
        Detail = detail,
    };
}
