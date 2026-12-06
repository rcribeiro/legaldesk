using LegalDesk.Platform.Tenancy.Contracts;
using LegalDesk.Platform.Tenancy.Contracts.Lists;

namespace LegalDesk.Modules.Billing.Domain;

/// <summary>Where a Pre-bill stands (docs/specs/prebill-emission.md §3.2, prebill-review.md §3.3). Forwarding and invoicing add the rest.</summary>
[System.Text.Json.Serialization.JsonConverter(typeof(System.Text.Json.Serialization.JsonStringEnumConverter<PrebillState>))]
public enum PrebillState
{
    /// <summary><i>Em revisão</i>: every generated Pre-bill starts here.</summary>
    InReview,

    /// <summary><i>Cancelada</i>: its items were released; it never comes back.</summary>
    Canceled,

    /// <summary><i>Revisada</i>: every section concluded, none with restrictions (rolled up in the last conclusion's transaction).</summary>
    Reviewed,

    /// <summary><i>Revisada com restrições</i>: every section concluded, at least one with restrictions.</summary>
    ReviewedWithRestrictions,

    /// <summary><i>Encaminhada para minuta</i>: review ended; waits for its Draft Invoices to be issued (prebill-review §3.3, invoices.md §3.4.2).</summary>
    ForwardedDraft,

    /// <summary><i>Emitindo</i> (transient): an issue job holds it; nothing edits it (invoices.md §3.1).</summary>
    Issuing,

    /// <summary><i>Minuta emitida</i>: its Draft Invoices were issued, one per Payor.</summary>
    DraftIssued,

    /// <summary>
    /// <i>Em ajuste</i>: recalled or its Draft Invoices cancelled (O2), with the instruction shown as a banner; every line and entry stays
    /// linked. <i>Retornar à revisão</i> takes it back to review (invoices.md §3.4.2).
    /// </summary>
    Adjusting,

    /// <summary><i>Encaminhada para faturar</i>: review ended; waits for its Invoices to be issued (invoices.md §3.1, §3.4.4).</summary>
    ForwardedInvoice,

    /// <summary><i>Faturada</i>: its Invoices were issued, one per Payor (invoices.md §3.1).</summary>
    Invoiced,
}

/// <summary>Groups of <see cref="PrebillState"/> the write paths and jobs ask about.</summary>
public static class PrebillStates
{
    /// <summary>
    /// Still under review: generated and not forwarded, canceled or issued. A rolled-up Pre-bill (<i>Revisada</i>) is still one: a
    /// section reopened or returned takes it back to <i>Em revisão</i>, and its amounts may still be recomputed (prebill-review §3.3).
    /// </summary>
    public static readonly PrebillState[] Open = [PrebillState.InReview, PrebillState.Reviewed, PrebillState.ReviewedWithRestrictions];

    public static bool IsOpen(PrebillState state) => state is PrebillState.InReview or PrebillState.Reviewed or PrebillState.ReviewedWithRestrictions;

    /// <summary>
    /// The roll-up of an open Pre-bill from its sections (prebill-review §3.3): <i>Revisada</i> when no section is open, with
    /// restrictions when at least one was concluded with them; otherwise <i>Em revisão</i>.
    /// </summary>
    /// <summary>
    /// The states <i>Cancelar</i> accepts (prebill-review §3.3: "any state up to Encaminhada"): under review, forwarded for a Draft
    /// Invoice, or back for adjustment. Never while issuing or once a document was issued.
    /// </summary>
    public static bool IsCancellable(PrebillState state) =>
        IsOpen(state) || state is PrebillState.ForwardedDraft or PrebillState.ForwardedInvoice or PrebillState.Adjusting;

    /// <summary>Forwarded and waiting for its documents: <i>Encaminhada para minuta</i> or <i>para faturar</i>.</summary>
    public static bool IsForwarded(PrebillState state) => state is PrebillState.ForwardedDraft or PrebillState.ForwardedInvoice;

    /// <summary>The forwarded state that issues <paramref name="document"/>.</summary>
    public static PrebillState ForwardedFor(SeriesDocument document) =>
        document == SeriesDocument.Invoice ? PrebillState.ForwardedInvoice : PrebillState.ForwardedDraft;

    public static PrebillState RollUp(int openSections, int restrictedSections) =>
        openSections > 0 ? PrebillState.InReview : restrictedSections > 0 ? PrebillState.ReviewedWithRestrictions : PrebillState.Reviewed;
}

/// <summary>
/// Where a section's reviewer flow came from at generation (glossary: Reviewer Origin; ADR-0060 §2; prebill-review.md §3.2.1): the
/// first source that gave someone who may review.
/// </summary>
[System.Text.Json.Serialization.JsonConverter(typeof(System.Text.Json.Serialization.JsonStringEnumConverter<ReviewerOrigin>))]
public enum ReviewerOrigin
{
    /// <summary>The Matter's route: Matter Reviewer, Responsible Partner, Other Reviewers.</summary>
    Matter,

    /// <summary>A child Matter's parent Matter's route.</summary>
    ParentMatter,

    /// <summary>The Pre-bill Reviewers of the Billing Arrangement whose Pre-bill it is.</summary>
    Arrangement,

    /// <summary>The Client's Responsible Partner.</summary>
    Client,

    /// <summary>The Default Pre-bill Reviewer (Tenant Setting <c>billing.defaultPrebillReviewerId</c>).</summary>
    FirmDefault,

    /// <summary>Nobody: <i>Sem revisor</i>.</summary>
    None,
}

/// <summary>Where one Matter section of a Pre-bill stands in its review (docs/specs/prebill-review.md §3.2; LegalDesk 12 <c>FAT_PREFATURA_CASO</c>).</summary>
[System.Text.Json.Serialization.JsonConverter(typeof(System.Text.Json.Serialization.JsonStringEnumConverter<PrebillSectionState>))]
public enum PrebillSectionState
{
    /// <summary><i>Pendente</i>: nobody has edited it yet.</summary>
    Pending,

    /// <summary><i>Em revisão</i>: edited since generation or reopened.</summary>
    InReview,

    /// <summary><i>Devolvida</i>: returned to its reviewer with an instruction after it was concluded.</summary>
    Returned,

    /// <summary><i>Concluída</i>.</summary>
    Concluded,

    /// <summary><i>Concluída com restrições</i>: concluded with a text the billing team reads.</summary>
    ConcludedWithRestrictions,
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

    /// <summary>
    /// Its time lines carry the Time Entry's facts the entries' filter reads (<see cref="PrebillLine.WorkedById"/>; ux-v2 §11, step
    /// 8b2a): true for every Pre-bill generated since. False on older ones (the column's default), whose filter doesn't offer those
    /// fields; "Cancelar e gerar de novo" brings them. Not backfilled: no Tenant was live and Pre-bills are generated monthly.
    /// </summary>
    public bool LineFacts { get; private set; }

    /// <summary>
    /// Its sections carry the names the navigator sorts and filters by on the server (<see cref="PrebillMatter.ClientName"/>; ux-v2
    /// §11, step 8b2c): true for every Pre-bill generated since. False on older ones (the column's default): their navigator keeps
    /// reading the Matter directory for Cliente, Sócio responsável and the search, and refuses the name sorts.
    /// </summary>
    public bool SectionNames { get; private set; }

    /// <summary>The difference the revaluations would make, in the Pre-bill's currency.</summary>
    public decimal? ValuesChangedBy { get; private set; }

    public Guid? BatchId { get; private set; }
    public Guid? BatchUnitId { get; private set; }
    public string GeneratedBy { get; private set; }
    public DateTimeOffset GeneratedAt { get; private set; }
    public string? CanceledBy { get; private set; }
    public DateTimeOffset? CanceledAt { get; private set; }
    public string? CancelReason { get; private set; }

    /// <summary>Who forwarded it, and when (prebill-review §3.3 <i>Encaminhar</i>).</summary>
    public string? ForwardedBy { get; private set; }

    public DateTimeOffset? ForwardedAt { get; private set; }

    /// <summary>The instruction of <i>Recolher</i> or <i>Cancelar minuta e ajustar</i> (≤ 2,000), shown as the <i>Em ajuste</i> banner.</summary>
    public string? AdjustInstruction { get; private set; }

    public string? AdjustedBy { get; private set; }
    public DateTimeOffset? AdjustedAt { get; private set; }

    /// <summary>
    /// The item-status generation <i>g</i> (invoices.md §3.4.1): raised by each act that changes the status of the Pre-bill's Time Entries
    /// after its commit (issue of Invoices, and later both Invoice cancels), with one <c>prebill-item-status</c> message.
    /// </summary>
    public int ItemStatusGeneration { get; private set; }

    /// <summary>The last generation Time &amp; Expense finished applying (<i>d</i>); <see cref="ItemsMarking"/> while below <i>g</i>.</summary>
    public int ItemStatusDone { get; private set; }

    /// <summary>A generation is still being applied: every act that would start another is refused <c>items-still-marking</c>.</summary>
    public bool ItemsMarking => ItemStatusDone < ItemStatusGeneration;

    public int Version { get; private set; }

    void IVersioned.IncrementVersion() => Version++;

    /// <summary>
    /// Starts the next item-status generation (§3.4.1), in the act's own commit under the header lock: only when the last one is done
    /// (the caller refuses <c>items-still-marking</c> first; this is the second guard). Returns the new generation.
    /// </summary>
    internal int StartItemStatus()
    {
        if (ItemsMarking)
        {
            throw new InvalidOperationException($"Pre-bill {Number}: item-status generation {ItemStatusGeneration} is still being applied.");
        }

        return ++ItemStatusGeneration;
    }

    /// <summary>
    /// <b>Encaminhar para minuta</b> or <b>para faturar</b>: <i>Revisada</i> (±) → <i>Encaminhada para minuta</i> or <i>para faturar</i>
    /// (invoices.md §3.4.2, §3.4.4).
    /// </summary>
    internal void Forward(SeriesDocument document, string user, DateTimeOffset now)
    {
        State = PrebillStates.ForwardedFor(document);
        ForwardedBy = user;
        ForwardedAt = now;
        AdjustInstruction = null;
    }

    /// <summary>
    /// <b>Recolher</b> (from <i>Encaminhada para minuta</i>), <b>Cancelar minuta e ajustar</b> (from <i>Minuta emitida</i>) or <b>Cancelar e
    /// corrigir</b> (from <i>Faturada</i>, invoices.md §3.7.2): → <i>Em ajuste</i> with the instruction; every line and entry stays linked.
    /// </summary>
    internal void Adjust(string instruction, string user, DateTimeOffset now)
    {
        Require(PrebillState.ForwardedDraft, PrebillState.ForwardedInvoice, PrebillState.DraftIssued, PrebillState.Invoiced);
        State = PrebillState.Adjusting;
        AdjustInstruction = instruction;
        AdjustedBy = user;
        AdjustedAt = now;
    }

    /// <summary><b>Retornar à revisão</b>: <i>Em ajuste</i> → the roll-up of its sections (<i>Em revisão</i>, or <i>Revisada</i> (±) when all are concluded).</summary>
    internal void ReturnToReview(PrebillState rolledUp)
    {
        State = rolledUp;
        AdjustInstruction = null;
    }

    /// <summary>
    /// Issue step 1: <i>Encaminhada para minuta</i> or <i>para faturar</i> → <i>Emitindo</i>; Invoices from approved Draft Invoices
    /// (invoices.md §3.4, plan step 4d) from <i>Minuta emitida</i>.
    /// </summary>
    internal void StartIssue(SeriesDocument document, bool fromDrafts = false)
    {
        Require(fromDrafts ? PrebillState.DraftIssued : PrebillStates.ForwardedFor(document));
        State = PrebillState.Issuing;
    }

    /// <summary>
    /// A refused or failed issue unit: <i>Emitindo</i> → back to the state it issued from (<i>Minuta emitida</i> for Invoices from Draft
    /// Invoices), nothing issued.
    /// </summary>
    internal void IssueFailed(SeriesDocument document, bool fromDrafts = false) =>
        State = fromDrafts ? PrebillState.DraftIssued : PrebillStates.ForwardedFor(document);

    /// <summary>Issue step 6 committed: <i>Emitindo</i> → <i>Minuta emitida</i>.</summary>
    internal void DraftsIssued()
    {
        Require(PrebillState.Issuing);
        State = PrebillState.DraftIssued;
    }

    /// <summary>Issue step 6 committed: <i>Emitindo</i> → <i>Faturada</i>.</summary>
    internal void InvoicesIssued()
    {
        Require(PrebillState.Issuing);
        State = PrebillState.Invoiced;
    }

    /// <summary>A second guard behind the services' checks under the header lock: a transition from any other state is a bug.</summary>
    private void Require(params PrebillState[] from)
    {
        if (!from.Contains(State))
        {
            throw new InvalidOperationException($"Pre-bill {Id} is {State}; this transition needs {string.Join(" or ", from)}.");
        }
    }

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
            LineFacts = true,
            SectionNames = true,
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

    /// <summary>
    /// The roll-up of its sections (prebill-review §3.3): <i>Em revisão</i> ⇄ <i>Revisada</i> (±), in the transaction of the section act
    /// that changed it, which holds the header's lock. True when the state changed.
    /// </summary>
    internal bool RollUp(PrebillState state)
    {
        if (!PrebillStates.IsOpen(State) || !PrebillStates.IsOpen(state) || State == state)
        {
            return false;
        }

        State = state;
        return true;
    }

    /// <summary>A Pre-bill <see cref="PrebillStates.IsCancellable"/> → <i>Cancelada</i> with a reason (spec §3.2). The caller releases the items in the same transaction.</summary>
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
    /// How many of its lines are edited now (docs/specs/prebill-review-ux-v2.md §8): the navigator's "47 ed.". Kept by every review edit
    /// in its own transaction, in the statement that already updates the section row (no trigger, ADR-0003).
    /// </summary>
    public int EditedLines { get; private set; }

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

    /// <summary>Its Section Reviewer: the Professional at <see cref="ReviewerStep"/> of its flow, or one it was delegated to; null when nobody.</summary>
    public Guid? ReviewerProfessionalId { get; private set; }

    /// <summary>
    /// The ordered reviewer flow (prebill-review §3.2; LegalDesk 12 <c>FAT_PREFATURA_REVISORES.ORDEM</c>): Professionals' ids ("N"
    /// format), comma-separated, copied at generation from the first source of ADR-0060 that gives someone who may review (the Matter's
    /// route: Matter Reviewer, Responsible Partner, Other Reviewers in their order), only those with a User who may review. Delegating replaces the current step's reviewer, as LegalDesk 12 does.
    /// </summary>
    public string? ReviewerFlow { get; private set; }

    /// <summary>The flow's current step (from 0); meaningless when the flow is empty.</summary>
    public int ReviewerStep { get; private set; }

    /// <summary>Where the flow came from at generation (ADR-0060); delegations and second reviews don't change it.</summary>
    public ReviewerOrigin ReviewerOrigin { get; private set; } = ReviewerOrigin.None;

    /// <summary>
    /// The names the navigator sorts, filters and searches by on a large Pre-bill (docs/specs/prebill-review-ux-v2.md §11, step 8b2c):
    /// a read-only mirror of the Matter directory and the Professionals, each text as its search key (<see cref="ListText.SearchKey"/>),
    /// written at generation and refreshed through the outbox (<c>matter-changed</c>, <c>person-renamed</c>, <c>professional-renamed</c>)
    /// and by every reviewer change. Nothing shows them: screens name the section from the directories. All null on a Pre-bill generated
    /// before they existed (<see cref="Prebill.SectionNames"/> false).
    /// </summary>
    public Guid? ClientId { get; private set; }

    /// <summary>The Client's code, as a search key.</summary>
    public string? ClientCode { get; private set; }

    /// <summary>The Client's name, as a search key.</summary>
    public string? ClientName { get; private set; }

    /// <summary>The Matter's code, as a search key.</summary>
    public string? MatterCode { get; private set; }

    /// <summary>The Matter's title, as a search key.</summary>
    public string? MatterTitle { get; private set; }

    /// <summary>The Matter's Responsible Partner (a Professional).</summary>
    public Guid? ResponsiblePartnerId { get; private set; }

    /// <summary>The Responsible Partner's name, as a search key.</summary>
    public string? ResponsiblePartnerName { get; private set; }

    /// <summary>The Section Reviewer's name (<see cref="ReviewerProfessionalId"/>), as a search key.</summary>
    public string? ReviewerName { get; private set; }

    public const int CodeKeyMaxLength = 120;
    public const int NameKeyMaxLength = 255;
    public const int TitleKeyMaxLength = 200;

    public PrebillSectionState State { get; private set; }
    public string? ConcludedBy { get; private set; }
    public DateTimeOffset? ConcludedAt { get; private set; }

    /// <summary>What <i>Concluída com restrições</i> says to the billing team (≤ 2,000).</summary>
    public string? Restriction { get; private set; }

    /// <summary>The instruction it was returned with (≤ 2,000), shown as a banner until it is concluded again.</summary>
    public string? ReturnInstruction { get; private set; }

    public string? ReturnedBy { get; private set; }
    public DateTimeOffset? ReturnedAt { get; private set; }

    /// <summary>Open: not concluded (counted by <see cref="PrebillTotalsRow.OpenSections"/>).</summary>
    public bool IsOpen => State is PrebillSectionState.Pending or PrebillSectionState.InReview or PrebillSectionState.Returned;

    /// <summary>The flow as ids, in order.</summary>
    public IReadOnlyList<Guid> Flow() => ParseFlow(ReviewerFlow);

    /// <summary>The flow's text for <paramref name="ids"/> (each once, in order); at most <see cref="MaxFlow"/> steps.</summary>
    public static string? FlowText(IEnumerable<Guid> ids)
    {
        var text = string.Join(",", ids.Distinct().Take(MaxFlow).Select(i => i.ToString("N")));
        return text.Length == 0 ? null : text;
    }

    public static IReadOnlyList<Guid> ParseFlow(string? text) =>
        string.IsNullOrEmpty(text) ? [] : text.Split(',').Select(t => Guid.ParseExact(t, "N")).ToList();

    /// <summary>The longest flow kept: 40 steps of 32 characters and a comma fit the column (1,400).</summary>
    public const int MaxFlow = 40;

    public const int FlowMaxLength = 1400;

    public const int TextMaxLength = 2000;

    /// <summary>The names mirrored for the navigator (generation and the outbox's refresh): each text as its search key, cut to its column.</summary>
    internal void Name(SectionNameSet names)
    {
        var keyed = names.Keyed();
        ClientId = keyed.ClientId;
        ClientCode = keyed.ClientCode;
        ClientName = keyed.ClientName;
        MatterCode = keyed.MatterCode;
        MatterTitle = keyed.MatterTitle;
        ResponsiblePartnerId = keyed.ResponsiblePartnerId;
        ResponsiblePartnerName = keyed.ResponsiblePartnerName;
    }

    /// <summary>The Section Reviewer's name, after generation and every act that changes who reviews.</summary>
    internal void NameReviewer(string? name) => ReviewerName = Key(name, NameKeyMaxLength);

    /// <summary>A text as the mirror keeps it: its search key, at most <paramref name="max"/> characters.</summary>
    public static string? Key(string? text, int max) => ListText.SearchKey(text) is { } key ? key.Length > max ? key[..max] : key : null;


    /// <summary>Generation: the flow, its first step as Section Reviewer, and where it came from (none when empty).</summary>
    internal void AssignFlow(IReadOnlyList<Guid> flow, ReviewerOrigin origin)
    {
        ReviewerOrigin = flow.Count == 0 ? ReviewerOrigin.None : origin;
        ReviewerFlow = FlowText(flow);
        ReviewerStep = 0;
        ReviewerProfessionalId = flow.Count == 0 ? null : flow[0];
    }

    /// <summary><b>Concluir</b> (with a restriction: <i>com restrições</i>): only an open section.</summary>
    internal void Conclude(string? restriction, string user, DateTimeOffset now)
    {
        State = string.IsNullOrEmpty(restriction) ? PrebillSectionState.Concluded : PrebillSectionState.ConcludedWithRestrictions;
        Restriction = string.IsNullOrEmpty(restriction) ? null : restriction;
        ReturnInstruction = null;
        ConcludedBy = user;
        ConcludedAt = now;
        ContentVersion++;
    }

    /// <summary><b>Reabrir</b>: a concluded section back to <i>Em revisão</i>.</summary>
    internal void Reopen()
    {
        State = PrebillSectionState.InReview;
        Restriction = null;
        ConcludedBy = null;
        ConcludedAt = null;
        ContentVersion++;
    }

    /// <summary><b>Devolver ao revisor</b>: a concluded section to <i>Devolvida</i>, with the instruction its reviewer sees.</summary>
    internal void Return(string instruction, string user, DateTimeOffset now)
    {
        State = PrebillSectionState.Returned;
        Restriction = null;
        ConcludedBy = null;
        ConcludedAt = null;
        ReturnInstruction = instruction;
        ReturnedBy = user;
        ReturnedAt = now;
        ContentVersion++;
    }

    /// <summary>
    /// A new Section Reviewer (<i>Delegar</i>, <i>Assumir</i>; LegalDesk 12 <c>AtualizarFluxoRevisores</c>): when <paramref name="to"/>
    /// is already a step of the flow, the section moves to that step; otherwise <paramref name="to"/> replaces the current step's
    /// reviewer (or becomes the flow when it was empty). The state and the content version stay: who reviews is not what is reviewed.
    /// </summary>
    internal void Delegate(Guid to)
    {
        var flow = Flow().ToList();
        var at = flow.IndexOf(to);
        if (at >= 0)
        {
            ReviewerStep = at;
        }
        else if (flow.Count == 0)
        {
            flow.Add(to);
            ReviewerStep = 0;
        }
        else
        {
            flow[Math.Clamp(ReviewerStep, 0, flow.Count - 1)] = to;
        }

        ReviewerFlow = FlowText(flow);
        ReviewerProfessionalId = to;
    }

    /// <summary>
    /// <b>Pedir segunda revisão</b> (prebill-review §3.2; owner decision 2026-12-04): <paramref name="to"/> is put in the flow
    /// right after the current step (taken out of any other step first) and becomes the Section Reviewer, so <i>Devolver ao revisor
    /// anterior</i> goes back to the first reviewer. The section is <i>Em revisão</i>: a concluded one is reopened as <see cref="Reopen"/>
    /// does; an open one keeps its content version and its return instruction.
    /// </summary>
    internal void RequestSecondReview(Guid to)
    {
        var flow = Flow().ToList();
        Guid? current = flow.Count == 0 ? null : flow[Math.Clamp(ReviewerStep, 0, flow.Count - 1)];
        flow.Remove(to);
        var at = current is { } c ? flow.IndexOf(c) + 1 : 0;
        flow.Insert(at, to);
        ReviewerFlow = FlowText(flow);
        ReviewerStep = at;
        ReviewerProfessionalId = to;
        if (!IsOpen)
        {
            Reopen();
        }
        else
        {
            State = PrebillSectionState.InReview;
        }
    }

    /// <summary><i>Passar ao próximo revisor</i> (+1) or <i>Devolver ao revisor anterior</i> (−1). False when there is no such step.</summary>
    internal bool Move(int by)
    {
        var flow = Flow();
        var to = ReviewerStep + by;
        if (to < 0 || to >= flow.Count)
        {
            return false;
        }

        ReviewerStep = to;
        ReviewerProfessionalId = flow[to];
        return true;
    }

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

/// <summary>The names a section mirrors (<see cref="PrebillMatter.Name"/>), as the directories give them.</summary>
internal sealed record SectionNameSet(Guid? ClientId, string? ClientCode, string? ClientName, string? MatterCode, string? MatterTitle, Guid? ResponsiblePartnerId, string? ResponsiblePartnerName)
{
    /// <summary>The same names as the columns keep them: search keys, cut to their columns.</summary>
    public SectionNameSet Keyed() => this with
    {
        ClientCode = PrebillMatter.Key(ClientCode, PrebillMatter.CodeKeyMaxLength),
        ClientName = PrebillMatter.Key(ClientName, PrebillMatter.NameKeyMaxLength),
        MatterCode = PrebillMatter.Key(MatterCode, PrebillMatter.CodeKeyMaxLength),
        MatterTitle = PrebillMatter.Key(MatterTitle, PrebillMatter.TitleKeyMaxLength),
        ResponsiblePartnerName = PrebillMatter.Key(ResponsiblePartnerName, PrebillMatter.NameKeyMaxLength),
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

    /// <summary>
    /// The entry's Worked Time when the line joined (prebill-review-ux-v2.md §3.1, the per-Professional summary's "Trabalhado"; LegalDesk 12
    /// <c>FAT_PREFATURA_PROFISSIONAL.TEMPO_TRABALHADO</c>). A review never changes an entry's Worked Time, so it stays the entry's. Null
    /// for lines that are not time.
    /// </summary>
    public int? WorkedMinutes { get; private set; }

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

    /// <summary>
    /// In the totals (<see cref="PrebillLineState.Billable"/>) or kept visible out of them (docs/specs/prebill-review.md §3.4: non-billable;
    /// written off, deferred and removed come with plan step 9). Only billable lines are in the rounding groups.
    /// </summary>
    public PrebillLineState State { get; private set; }

    /// <summary>
    /// Differs from its originals now (§3.1 as amended by docs/specs/prebill-review-ux-v2.md §8): <see cref="ChangedFields"/> is not empty.
    /// Recomputed in every edit transaction, so putting every field back, by <i>Voltar ao original</i> or by hand, clears it. Stored for
    /// the lines' filter and the section's <see cref="PrebillMatter.EditedLines"/>.
    /// </summary>
    public bool Edited { get; private set; }

    /// <summary>Which fields differ from the originals now (<see cref="PrebillLineChanges"/>), compared in every edit transaction.</summary>
    public PrebillLineChanges ChangedFields { get; private set; }

    /// <summary>
    /// The entry's values when the line joined (§3.1 "Originals on the line"), for <i>Voltar ao original</i>, the "era …" hints and the
    /// comparison above. Copied at the line's first edit, when they are still the line's and the entry's (an entry on a Pre-bill changes
    /// only through it), so emission writes nothing more per line; kept from then on (they never change). <see cref="OriginalMinutes"/>
    /// and <see cref="OriginalProductiveMinutes"/> are the stored times (null: followed the Worked Time). The original Narrative is the
    /// <c>before</c> of the entry's first <c>prebill</c> history row since then, never copied: only its hash, to compare.
    /// </summary>
    public int? OriginalMinutes { get; private set; }

    public bool? OriginalBillable { get; private set; }
    public Guid? OriginalBilledAsId { get; private set; }
    public DateOnly? OriginalDay { get; private set; }
    public Guid? OriginalActivityTypeId { get; private set; }
    public decimal? OriginalValue { get; private set; }
    public int? OriginalProductiveMinutes { get; private set; }

    /// <summary>
    /// The SHA-256 of the original Narrative (<see cref="PrebillLineFacts.HashOf"/>): null on a line whose originals were copied before
    /// the comparison was kept (its Narrative and Productive Time then count as changed until <i>Voltar ao original</i>).
    /// </summary>
    public string? OriginalNarrativeHash { get; private set; }

    /// <summary>Its originals were copied (at its first edit).</summary>
    public bool HasOriginals => OriginalBilledAsId is not null;

    /// <summary>For an instalment: "3/12", its reference period, base value and description (billing-arrangements §4.1).</summary>
    public string? Instalment { get; private set; }

    /// <summary>
    /// A read-only mirror of the Time Entry's facts for the entries' filter (docs/specs/prebill-review-ux-v2.md §11 "The Time Entry's
    /// facts", step 8b2a): who worked, the Activity Type and the Productive Time in effect. Written at generation from the Item Stage
    /// and rewritten by every review edit from the entry it just saved, in the same transaction; nothing reads them as the source
    /// (the lines page, panel, exports and issue read the entry). Who worked never changes on a Pre-bill. Null on lines that aren't
    /// time and on lines generated before step 8b2a (those Pre-bills don't offer these fields).
    /// </summary>
    public Guid? WorkedById { get; private set; }

    public Guid? ActivityTypeId { get; private set; }

    public int? ProductiveMinutes { get; private set; }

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
        WorkedMinutes = line.WorkedMinutes,
        Rate = line.Rate,
        RateCurrency = line.RateCurrency,
        Value = line.Value,
        Factor = line.Factor,
        ValuationId = line.ValuationId,
        Fingerprint = line.Fingerprint,
        ReviewState = line.ReviewState,
        Instalment = line.Instalment,
        WorkedById = line.WorkedById,
        ActivityTypeId = line.ActivityTypeId,
        ProductiveMinutes = line.ProductiveMinutes,
    };

    /// <summary>
    /// A reviewer's edit of the line's entry, recomputed from it (§3.1): the entry's facts and its valuation now. On its first edit the
    /// line keeps the entry's values from before it (<paramref name="before"/>) and its own value as the originals; then it compares
    /// the entry with them (<see cref="Compare"/>). Returns whether it was edited before.
    /// </summary>
    internal bool Revise(
        PrebillLineFacts before, PrebillLineFacts after, PrebillLineChanges acted, bool backToOriginal, Guid? categoryId, Guid? invoiceCategoryId, decimal rate,
        string? rateCurrency, decimal value, string fingerprint, string reviewState)
    {
        var was = Edited;
        Keep(before);
        State = after.Billable ? PrebillLineState.Billable : PrebillLineState.NonBillable;
        (Minutes, BilledAsId, Day, CategoryId, InvoiceCategoryId, Rate, RateCurrency, Value, Fingerprint, ReviewState) =
            (after.EffectiveMinutes, after.BilledAsId, after.Day, categoryId, invoiceCategoryId, rate, rateCurrency, value, fingerprint, reviewState);
        Mirror(after);
        Compare(after, acted, backToOriginal);
        return was;
    }

    /// <summary>An edit that changes no amount (Narrative, Productive Time, review state): the review state shown, the originals, the comparison.</summary>
    internal bool Touch(PrebillLineFacts before, PrebillLineFacts after, PrebillLineChanges acted, bool backToOriginal, string reviewState)
    {
        var was = Edited;
        Keep(before);
        ReviewState = reviewState;
        Mirror(after);
        Compare(after, acted, backToOriginal);
        return was;
    }

    /// <summary>The filter's mirror of the entry just saved (<see cref="WorkedById"/>): its Activity Type and Productive Time in effect.</summary>
    private void Mirror(PrebillLineFacts after) =>
        (ActivityTypeId, ProductiveMinutes) = (after.ActivityTypeId, after.ProductiveMinutes ?? after.WorkedMinutes);

    /// <summary>The originals, at the first edit (the entry's values before it).</summary>
    private void Keep(PrebillLineFacts before)
    {
        if (HasOriginals)
        {
            return;
        }

        (OriginalMinutes, OriginalBillable, OriginalBilledAsId, OriginalDay, OriginalActivityTypeId, OriginalProductiveMinutes, OriginalNarrativeHash, OriginalValue) =
            (before.BillableMinutes, before.Billable, before.BilledAsId, before.Day, before.ActivityTypeId, before.ProductiveMinutes, before.NarrativeHash, Value);
    }

    /// <summary>
    /// Which fields differ from the originals now (ux-v2 §8), and so whether the line is edited. A line whose originals were copied before
    /// the Narrative's hash was kept can't compare its Narrative and Productive Time: they stay marked once changed (<paramref name="acted"/>)
    /// until every field is back (<paramref name="backToOriginal"/>), which also starts its comparison from then on.
    /// </summary>
    private void Compare(PrebillLineFacts now, PrebillLineChanges acted, bool backToOriginal)
    {
        if (backToOriginal && OriginalNarrativeHash is null)
        {
            (OriginalProductiveMinutes, OriginalNarrativeHash) = (now.ProductiveMinutes, now.NarrativeHash); // equal to the originals now
        }

        var changed = PrebillLineChanges.None;
        // Times compare as they bill: a stored time typed equal to the Worked Time it followed is the original again (LegalDesk 12's tag
        // is a comparison of values).
        if (now.EffectiveMinutes != (OriginalMinutes ?? now.WorkedMinutes))
        {
            changed |= PrebillLineChanges.BillableMinutes;
        }

        if (now.Billable != OriginalBillable)
        {
            changed |= PrebillLineChanges.Billable;
        }

        if (now.BilledAsId != OriginalBilledAsId)
        {
            changed |= PrebillLineChanges.BilledAs;
        }

        if (now.Day != OriginalDay)
        {
            changed |= PrebillLineChanges.Day;
        }

        if (OriginalActivityTypeId is { } type && now.ActivityTypeId != type)
        {
            changed |= PrebillLineChanges.ActivityType;
        }

        if (OriginalNarrativeHash is null)
        {
            const PrebillLineChanges unknown = PrebillLineChanges.Narrative | PrebillLineChanges.ProductiveMinutes;
            changed |= (ChangedFields | acted) & unknown;
        }
        else
        {
            if (now.NarrativeHash != OriginalNarrativeHash)
            {
                changed |= PrebillLineChanges.Narrative;
            }

            if ((now.ProductiveMinutes ?? now.WorkedMinutes) != (OriginalProductiveMinutes ?? now.WorkedMinutes))
            {
                changed |= PrebillLineChanges.ProductiveMinutes;
            }
        }

        ChangedFields = changed;
        Edited = changed != PrebillLineChanges.None;
    }
}

/// <summary>
/// A Time Entry's facts a line compares with its originals (ux-v2 §8): the stored Billable and Productive Times (null: they follow the
/// Worked Time), the Billable Time in effect, the Worked Time (which a Pre-bill never changes), the billable flag, billed-as, day,
/// Activity Type, and the Narrative's hash.
/// </summary>
internal readonly record struct PrebillLineFacts(
    int? BillableMinutes, int EffectiveMinutes, int? ProductiveMinutes, int WorkedMinutes, bool Billable, Guid BilledAsId, DateOnly Day, Guid ActivityTypeId,
    string NarrativeHash)
{
    /// <summary>The SHA-256 of a Narrative (UTF-8, as stored; null as empty), in hex: equal texts, equal hashes.</summary>
    public static string HashOf(string? narrative) =>
        Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(narrative ?? "")));
}

/// <summary>
/// The fields of a line that differ from its originals (docs/specs/prebill-review-ux-v2.md §8), stored as a bitmask in
/// <c>prebill_line.changed_fields</c> and sent to the grid as <c>changedFields</c>, whose cells are marked by it.
/// </summary>
[Flags]
public enum PrebillLineChanges
{
    None = 0,
    BillableMinutes = 1,
    ProductiveMinutes = 2,
    Billable = 4,
    BilledAs = 8,
    Day = 16,
    ActivityType = 32,
    Narrative = 64,

    /// <summary>Only in the grid's answer, never stored: the value differs from the original value (revaluations after an edit included).</summary>
    Value = 128,
}

/// <summary>Whether a Pre-bill line counts in its totals (docs/specs/prebill-review.md §3.1 <c>prebill_line.state</c>).</summary>
[System.Text.Json.Serialization.JsonConverter(typeof(System.Text.Json.Serialization.JsonStringEnumConverter<PrebillLineState>))]
public enum PrebillLineState
{
    /// <summary>In the totals (every generated line).</summary>
    Billable,

    /// <summary>Marked non-billable on the Pre-bill: out of the totals, kept visible (struck through), its entry still linked.</summary>
    NonBillable,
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
    /// The currency of this Payor's invoices when it is not the Pre-bill's (its override, billing-arrangements §1.2), and the Exchange Rate
    /// frozen from the Pre-bill's currency to it (billing-methods-m3b.md §3.4); null in one currency.
    /// </summary>
    public string? PayorCurrency { get; private set; }

    public decimal? PayorRate { get; private set; }

    /// <summary>
    /// The billing office of this Payor's documents, frozen at generation (invoices.md §3.3, §3.4.2): the Payor's own office, else the
    /// arrangement's, as the snapshot keeps it. The issue numbers this Payor's Draft Invoice in this office's series and dates it on this
    /// office's calendar; a later change on the arrangement or the Payor never moves it (SISJURI: <c>pd_multipayer</c>'s
    /// <c>nvl(payor's ORGNCODIG, pré-fatura's)</c>). Null only on rows from before 2026-12-04 whose Pre-bill had no office.
    /// </summary>
    public Guid? BillingOfficeId { get; private set; }

    /// <summary>The net in <see cref="PayorCurrency"/>: what this Payor's invoice will bill, <c>Round(net × rate)</c>; null in one currency.</summary>
    public decimal? NetInPayorCurrency => PayorRate is { } rate ? PrebillConversion.PayorNet(Net, rate) : null;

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
    internal static IEnumerable<PrebillPayorTotal> Of(
        Guid prebillId, IEnumerable<PrebillDraftPayorAmount> amounts, IReadOnlyDictionary<Guid, SnapshotPayor> payors, DateTimeOffset now,
        IReadOnlyDictionary<Guid, (string Currency, decimal Rate)>? currencies = null) =>
        amounts.GroupBy(a => (a.PayorId, a.PayorPosition)).OrderBy(g => g.Key.PayorPosition).Select(g =>
        {
            var gross = g.Sum(a => a.Gross);
            var discounts = g.Sum(a => a.Discounts);
            var payor = payors.GetValueOrDefault(g.Key.PayorId);
            (string Currency, decimal Rate)? other = currencies is not null && currencies.TryGetValue(g.Key.PayorId, out var c) ? c : null;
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
                PayorCurrency = other?.Currency,
                PayorRate = other?.Rate,
                BillingOfficeId = payor?.BillingOfficeId,
            };
        });
}

/// <summary>
/// Who may see a Pre-bill without <c>prebills.view</c> (docs/specs/prebill-review.md §3.2 "Visibility"): every Professional who was ever
/// in a section's reviewer flow or its Section Reviewer, one row per section, kept until the Pre-bill is forwarded. Written at
/// generation and when a section is delegated or taken over, under that section's lock, so two writers never race on a row.
/// </summary>
public sealed class PrebillReviewer
{
    private PrebillReviewer()
    {
    }

    public Guid PrebillId { get; private set; }
    public int MatterPosition { get; private set; }
    public Guid ProfessionalId { get; private set; }

    internal static PrebillReviewer Of(Guid prebillId, int matterPosition, Guid professionalId) =>
        new() { PrebillId = prebillId, MatterPosition = matterPosition, ProfessionalId = professionalId };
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

    /// <summary>A section concluded (with or without restrictions); detail: the Matter, before and after, entries marked Reviewed.</summary>
    SectionConcluded,

    /// <summary>A concluded section reopened by its reviewer.</summary>
    SectionReopened,

    /// <summary>A concluded section returned to its reviewer; the reason is the instruction.</summary>
    SectionReturned,

    /// <summary>A section's reviewer changed: delegated, taken over (<i>Assumir</i>), or moved along its flow; detail: from, to, how.</summary>
    ReviewerChanged,

    /// <summary>The Pre-bill rolled up to <i>Revisada</i> (±) or back to <i>Em revisão</i>; detail: before and after.</summary>
    RolledUp,

    /// <summary>
    /// A review edit of lines (prebill-review §3.16): detail: the action, lines changed and refused, and each touched section's
    /// amounts before and after; the reason is the justification of a cut. Its request key finds the entries' history rows.
    /// </summary>
    Edited,

    /// <summary><i>Encaminhada para minuta</i> (invoices.md §3.4.2); detail: before and after.</summary>
    Forwarded,

    /// <summary><i>Recolher</i>: back for adjustment before issue; the reason is the instruction.</summary>
    Recalled,

    /// <summary><i>Retornar à revisão</i> from <i>Em ajuste</i>; detail: the state it went back to.</summary>
    ReturnedToReview,

    /// <summary>An issue unit started (<i>Emitindo</i>); detail: the Issuance and request.</summary>
    Issuing,

    /// <summary>Its Draft Invoices were issued; detail: numbers, Issuance, rates kept or updated.</summary>
    DraftsIssued,

    /// <summary>An issue unit was refused or failed and nothing was issued; the reason is the code.</summary>
    IssueFailed,

    /// <summary><i>Cancelar minuta e ajustar pré-fatura</i> (O2); the reason is the instruction; detail: the numbers cancelled.</summary>
    DraftsCanceled,

    /// <summary>
    /// <i>Pedir segunda revisão</i> (prebill-review §3.2, owner decision 2026-12-04): the section went to another reviewer after
    /// the current one; detail: from, to, the section's state before and after; the reason is the request's.
    /// </summary>
    SecondReviewRequested,

    /// <summary>Its Invoices were issued (<i>Faturada</i>, invoices.md §3.4.4); detail: numbers, Issuance, series, issue date.</summary>
    InvoicesIssued,

    /// <summary>
    /// Its Invoices were issued from Draft Invoices still awaiting the Client's approval, which the Tenant requires (<i>Emitir mesmo
    /// assim</i>, invoices.md §3.4.6): by whom; detail: the Issuance and those Drafts' numbers. Written with <see cref="InvoicesIssued"/>.
    /// </summary>
    ApprovalSkipped,

    /// <summary>One of its Invoices replaced by <i>Reemitir</i> (invoices.md §3.7.5): detail: the old and the new Invoice and numbers.</summary>
    InvoiceReissued,

    /// <summary>
    /// Its Invoices cancelled by <i>Cancelar e corrigir</i> (→ <i>Em ajuste</i>) or <i>Cancelar e liberar lançamentos</i> (→ <i>Cancelada</i>)
    /// (invoices.md §3.7.5): detail: the way, the numbers, the instruction.
    /// </summary>
    InvoicesCanceled,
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
