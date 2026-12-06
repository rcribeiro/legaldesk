using LegalDesk.Platform.Tenancy.Contracts;

namespace LegalDesk.Modules.Billing.Domain;

/// <summary>Where an <see cref="Issuance"/> stands (docs/specs/invoices.md §3.4, §3.4.2).</summary>
[System.Text.Json.Serialization.JsonConverter(typeof(System.Text.Json.Serialization.JsonStringEnumConverter<IssuanceState>))]
public enum IssuanceState
{
    /// <summary>Its amounts are being written (step 3); a retry deletes them and writes them again.</summary>
    Preparing,

    /// <summary>Committed with its documents (step 6): the only state documents, LEDES and the NFS-e read.</summary>
    Done,

    /// <summary>The unit was refused or failed: no number was taken, its amount rows were deleted, the code says why.</summary>
    Failed,
}

/// <summary>
/// One issue act of a Pre-bill (glossary <b>Issuance</b>, internal; docs/specs/invoices.md §3.2): the amounts per Payor, Matter and Item
/// Kind and the Exchange Rates it used, materialised once with <see cref="PrebillMath.SplitSection"/>, so an issued amount never depends
/// on a later code change. Its Draft Invoices (and, from plan step 4, Invoices) point to it.
/// </summary>
public sealed class Issuance
{
    public const int CodeMaxLength = 60;

    private Issuance()
    {
        CreatedBy = "";
    }

    public Guid Id { get; private set; }
    public Guid PrebillId { get; private set; }

    /// <summary>The issue request whose unit made it.</summary>
    public Guid RequestId { get; private set; }

    /// <summary>What it issues: Draft Invoices or Invoices.</summary>
    public SeriesDocument Document { get; private set; }

    public IssuanceState State { get; private set; }

    /// <summary>The day it ran, in the Tenant's time zone (invoices.md §7 D1: always today).</summary>
    public DateOnly IssueDate { get; private set; }

    /// <summary>The Exchange Rates were looked up again at issue (prebill-review §3.10; plan step 3b). False: the Pre-bill's frozen rates.</summary>
    public bool RatesUpdated { get; private set; }

    /// <summary>
    /// Invoices from approved Draft Invoices with the rates kept (invoices.md §3.4, plan step 4d): the Drafts' Issuance, whose amount,
    /// discount and rate rows these Invoices reuse; this Issuance then has none of its own. Null for every other Issuance.
    /// </summary>
    public Guid? AmountsIssuanceId { get; private set; }

    /// <summary>The Issuance whose rows hold this one's amounts: its own, or the Drafts' it reuses.</summary>
    public Guid AmountsId => AmountsIssuanceId ?? Id;

    /// <summary>Why it failed (a refusal code such as <c>no-series</c>); null unless <see cref="IssuanceState.Failed"/>.</summary>
    public string? FailureCode { get; private set; }

    public string CreatedBy { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset? EndedAt { get; private set; }

    /// <summary>
    /// The attempt of the <c>invoice-issue</c> job whose run owns it (invoices.md §3.4.3 item i): stamped when a run starts or resumes it.
    /// The worker's claim raises the attempt, so a run that outlived its lease finds a higher stamp and stops without writing.
    /// </summary>
    public int RunAttempt { get; private set; }

    /// <summary>When a re-date at commit set <see cref="IssueDate"/>; null: the start (<see cref="CreatedAt"/>) did.</summary>
    public DateTimeOffset? RedatedAt { get; private set; }

    /// <summary>The instant <see cref="IssueDate"/> is the day of: the due dates are computed from it.</summary>
    public DateTimeOffset DatedAt => RedatedAt ?? CreatedAt;

    internal static Issuance Start(
        Guid prebillId, Guid requestId, SeriesDocument document, DateOnly issueDate, string user, DateTimeOffset now, int runAttempt = 0, Guid? amountsFrom = null) => new()
        {
            Id = Guid.CreateVersion7(now),
            PrebillId = prebillId,
            RequestId = requestId,
            Document = document,
            AmountsIssuanceId = amountsFrom,
            State = IssuanceState.Preparing,
            IssueDate = issueDate,
            CreatedBy = user,
            CreatedAt = now,
            RunAttempt = runAttempt,
        };

    /// <summary>
    /// The commit found the day changed since the start (a unit across midnight, or resumed the next day): the Issuance takes the day
    /// its numbers will be taken on, so a higher number never has an earlier date in its series (invoices.md §3.3, §3.4.3 item ii).
    /// </summary>
    internal void Redate(DateOnly issueDate, DateTimeOffset now)
    {
        IssueDate = issueDate;
        RedatedAt = now;
    }

    internal void Done(DateTimeOffset now)
    {
        State = IssuanceState.Done;
        EndedAt = now;
    }

    internal void Fail(string code, DateTimeOffset now)
    {
        State = IssuanceState.Failed;
        FailureCode = code.Length > CodeMaxLength ? code[..CodeMaxLength] : code;
        EndedAt = now;
    }
}

/// <summary>A Payor's part of one Matter's amounts of one Item Kind in an <see cref="Issuance"/> (<c>issuance_amount</c>, invoices.md §3.2).</summary>
public sealed class IssuanceAmount
{
    private IssuanceAmount()
    {
        ItemKind = "";
    }

    public Guid Id { get; private set; }
    public Guid IssuanceId { get; private set; }
    public Guid PayorId { get; private set; }
    public int PayorPosition { get; private set; }
    public Guid MatterId { get; private set; }
    public int MatterPosition { get; private set; }
    public string ItemKind { get; private set; }
    public decimal Gross { get; private set; }
    public decimal Discounts { get; private set; }
    public decimal Net { get; private set; }

    internal static IssuanceAmount Create(Guid issuanceId, Guid payorId, int payorPosition, Guid matterId, int matterPosition, string itemKind, decimal gross, decimal discounts, DateTimeOffset now) => new()
    {
        Id = Guid.CreateVersion7(now),
        IssuanceId = issuanceId,
        PayorId = payorId,
        PayorPosition = payorPosition,
        MatterId = matterId,
        MatterPosition = matterPosition,
        ItemKind = itemKind,
        Gross = gross,
        Discounts = discounts,
        Net = gross - discounts,
    };
}

/// <summary>A Payor's part of one discount line of a Matter in an <see cref="Issuance"/> (<c>issuance_discount</c>, invoices.md §3.2): printed as a discount line.</summary>
public sealed class IssuanceDiscount
{
    public const int LabelMaxLength = 400;

    private IssuanceDiscount()
    {
        Source = Label = "";
    }

    public Guid Id { get; private set; }
    public Guid IssuanceId { get; private set; }
    public int PayorPosition { get; private set; }
    public Guid MatterId { get; private set; }
    public int MatterPosition { get; private set; }

    /// <summary>The Pre-bill's discount line (<c>prebill_discount</c>) this part comes from.</summary>
    public Guid DiscountLineId { get; private set; }

    public string Source { get; private set; }

    /// <summary>The text printed, in the invoice language, as the Pre-bill's line says it.</summary>
    public string Label { get; private set; }

    public decimal? Percent { get; private set; }

    /// <summary>The whole line's base, as the Pre-bill's line keeps it.</summary>
    public decimal Base { get; private set; }

    /// <summary>This Payor's part of the line.</summary>
    public decimal Amount { get; private set; }

    /// <summary>Print order within the Matter (the line's position).</summary>
    public int Position { get; private set; }

    internal static IssuanceDiscount Create(Guid issuanceId, int payorPosition, int matterPosition, PrebillDiscount line, decimal amount, DateTimeOffset now) => new()
    {
        Id = Guid.CreateVersion7(now),
        IssuanceId = issuanceId,
        PayorPosition = payorPosition,
        MatterId = line.MatterId,
        MatterPosition = matterPosition,
        DiscountLineId = line.Id,
        Source = line.Source,
        Label = line.Label.Length > LabelMaxLength ? line.Label[..LabelMaxLength] : line.Label,
        Percent = line.Percent,
        Base = line.Base,
        Amount = amount,
        Position = line.Position,
    };
}

/// <summary>An Exchange Rate an <see cref="Issuance"/> used (<c>issuance_exchange_rate</c>, invoices.md §3.6), copied from the Pre-bill's or looked up again.</summary>
public sealed class IssuanceExchangeRate
{
    private IssuanceExchangeRate()
    {
        FromCurrency = ToCurrency = Source = "";
    }

    public Guid Id { get; private set; }
    public Guid IssuanceId { get; private set; }
    public string FromCurrency { get; private set; }
    public string ToCurrency { get; private set; }

    /// <summary>"1 from = rate to", <c>numeric(18,10)</c>.</summary>
    public decimal Rate { get; private set; }

    public DateOnly ReferenceDate { get; private set; }
    public DateOnly RateDate { get; private set; }
    public string Source { get; private set; }
    public string? Bulletin { get; private set; }
    public int LookbackDays { get; private set; }

    /// <summary>Looked up again at issue (plan step 3b); false: the Pre-bill's frozen rate, kept.</summary>
    public bool Updated { get; private set; }

    internal static IssuanceExchangeRate Kept(Guid issuanceId, PrebillExchangeRate rate, DateTimeOffset now) => new()
    {
        Id = Guid.CreateVersion7(now),
        IssuanceId = issuanceId,
        FromCurrency = rate.FromCurrency,
        ToCurrency = rate.ToCurrency,
        Rate = rate.Rate,
        ReferenceDate = rate.ReferenceDate,
        RateDate = rate.RateDate,
        Source = rate.Source,
        Bulletin = rate.Bulletin,
        LookbackDays = rate.LookbackDays,
    };
}

/// <summary>Where a Draft Invoice stands (invoices.md §3.1).</summary>
[System.Text.Json.Serialization.JsonConverter(typeof(System.Text.Json.Serialization.JsonStringEnumConverter<DraftInvoiceState>))]
public enum DraftInvoiceState
{
    /// <summary><i>Aguardando aprovação</i>: issued, waiting for the Client.</summary>
    AwaitingApproval,

    /// <summary><i>Aprovada</i>: someone recorded the Client's approval.</summary>
    Approved,

    /// <summary><i>Faturada</i>: an Invoice was issued from it (plan step 4).</summary>
    Invoiced,

    /// <summary><i>Cancelada</i>: its number is kept; the Pre-bill went back for adjustment.</summary>
    Canceled,
}

/// <summary>
/// A Draft Invoice (<i>Minuta</i>, glossary; invoices.md §3.1): one Payor's share of a Pre-bill, numbered in its billing office's draft
/// series, with its dates and the Payor's data frozen at issue, waiting for the Client's approval. Never deleted: a cancelled one keeps
/// its number and amounts (SISJURI <c>RCR.FATURAMINUTA</c>).
/// </summary>
public sealed class DraftInvoice : IVersioned
{
    public const int ApproverMaxLength = 200;
    public const int TextMaxLength = 2000;

    /// <summary>The <c>addressee</c> JSON's ceiling (invoices.md §3.2: ≤ 10 KB).</summary>
    public const int AddresseeMaxLength = 10_000;

    private DraftInvoice()
    {
        Currency = Addressee = CreatedBy = "";
    }

    public Guid Id { get; private set; }
    public Guid IssuanceId { get; private set; }
    public Guid PrebillId { get; private set; }
    public long PrebillNumber { get; private set; }
    public Guid ArrangementId { get; private set; }
    public Guid ClientId { get; private set; }
    public Guid OfficeId { get; private set; }
    public Guid SeriesId { get; private set; }
    public long Number { get; private set; }

    /// <summary>The series' display prefix when it was issued (printed, never part of the number's uniqueness).</summary>
    public string? Prefix { get; private set; }

    public Guid PayorId { get; private set; }
    public int PayorPosition { get; private set; }
    public Guid PersonId { get; private set; }

    /// <summary>The Payor's name at issue, for the list and search without reading the addressee.</summary>
    public string? PayorName { get; private set; }

    public Guid? BillingAttorneyId { get; private set; }
    public DraftInvoiceState State { get; private set; }
    public DateOnly IssueDate { get; private set; }
    public DateOnly DueDate { get; private set; }

    /// <summary>The last day to approve, in business days of the billing office; null until the arrangement has approval days (plan step 3c).</summary>
    public DateOnly? ApprovalDue { get; private set; }

    /// <summary>The Pre-bill's currency: the amounts below are in it.</summary>
    public string Currency { get; private set; }

    public decimal Gross { get; private set; }
    public decimal Discounts { get; private set; }
    public decimal Net { get; private set; }

    /// <summary>The Payor's own currency when it is not <see cref="Currency"/>, its frozen rate and the net in it (billing-methods-m3b.md §3.4).</summary>
    public string? PayorCurrency { get; private set; }

    public decimal? PayorRate { get; private set; }
    public decimal? NetPayorCurrency { get; private set; }

    /// <summary>The Payor's data frozen at issue (JSON, ≤ 10 KB, invoices.md §3.2, §3.4.2): never read from the Person again.</summary>
    public string Addressee { get; private set; }

    /// <summary>
    /// The billing office as printed, frozen in the issue's commit (invoices.md §3.8.2 <c>Issuer</c>): JSON with the office's id, code,
    /// name, municipality, state and country. Null for documents issued before plan step 5a, whose documents read the office as it is.
    /// </summary>
    public string? Issuer { get; private set; }

    /// <summary>Freezes the issuer in the issue's commit; never changed afterwards.</summary>
    internal void FreezeIssuer(string issuer) => Issuer ??= issuer;

    public string? ApprovedBy { get; private set; }
    public DateTimeOffset? ApprovedAt { get; private set; }

    /// <summary>Who approved on the Client's side, as typed (≤ 200).</summary>
    public string? ApproverName { get; private set; }

    public string? ApprovalNote { get; private set; }
    public string? CanceledBy { get; private set; }
    public DateTimeOffset? CanceledAt { get; private set; }
    public string? CancelReason { get; private set; }

    /// <summary>The Invoice issued from it (<i>Faturada</i>, plan step 4d); null before.</summary>
    public Guid? InvoiceId { get; private set; }

    public string CreatedBy { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public int Version { get; private set; }

    void IVersioned.IncrementVersion() => Version++;

    internal static DraftInvoice Issue(DraftInvoiceData d, long number, string? prefix, Guid seriesId, string user, DateTimeOffset now) => new()
    {
        Id = Guid.CreateVersion7(now),
        IssuanceId = d.IssuanceId,
        PrebillId = d.PrebillId,
        PrebillNumber = d.PrebillNumber,
        ArrangementId = d.ArrangementId,
        ClientId = d.ClientId,
        OfficeId = d.OfficeId,
        SeriesId = seriesId,
        Number = number,
        Prefix = prefix,
        PayorId = d.PayorId,
        PayorPosition = d.PayorPosition,
        PersonId = d.PersonId,
        PayorName = d.PayorName is { Length: > 300 } name ? name[..300] : d.PayorName,
        BillingAttorneyId = d.BillingAttorneyId,
        State = DraftInvoiceState.AwaitingApproval,
        IssueDate = d.IssueDate,
        DueDate = d.DueDate,
        ApprovalDue = d.ApprovalDue,
        Currency = d.Currency,
        Gross = d.Gross,
        Discounts = d.Discounts,
        Net = d.Gross - d.Discounts,
        PayorCurrency = d.PayorCurrency,
        PayorRate = d.PayorRate,
        NetPayorCurrency = d.PayorRate is { } rate ? PrebillConversion.PayorNet(d.Gross - d.Discounts, rate) : null,
        Addressee = d.Addressee,
        CreatedBy = user,
        CreatedAt = now,
        Version = 1,
    };

    /// <summary><b>Registrar aprovação</b>: <i>Aguardando aprovação</i> → <i>Aprovada</i>.</summary>
    internal void Approve(string? approverName, string? note, string user, DateTimeOffset now)
    {
        Require(DraftInvoiceState.AwaitingApproval);
        State = DraftInvoiceState.Approved;
        ApproverName = approverName;
        ApprovalNote = note;
        ApprovedBy = user;
        ApprovedAt = now;
    }

    /// <summary><b>Desfazer aprovação</b>: <i>Aprovada</i> → <i>Aguardando aprovação</i> (the reason goes to the event).</summary>
    internal void UndoApproval()
    {
        Require(DraftInvoiceState.Approved);
        State = DraftInvoiceState.AwaitingApproval;
        ApproverName = null;
        ApprovalNote = null;
        ApprovedBy = null;
        ApprovedAt = null;
    }

    /// <summary>
    /// <b>Emitir fatura</b> committed (plan step 4d): <i>Faturada</i>, pointing to the Invoice that replaced it. Approved, or awaiting
    /// approval when the Tenant does not require it (the commit checked which under the Draft's lock).
    /// </summary>
    internal void Invoiced(Guid invoiceId)
    {
        Require(DraftInvoiceState.AwaitingApproval, DraftInvoiceState.Approved);
        State = DraftInvoiceState.Invoiced;
        InvoiceId = invoiceId;
    }

    /// <summary>With its Pre-bill (<i>Cancelar minuta e ajustar pré-fatura</i>, O2): its number, amounts and data are kept.</summary>
    internal void Cancel(string reason, string user, DateTimeOffset now)
    {
        Require(DraftInvoiceState.AwaitingApproval, DraftInvoiceState.Approved);
        State = DraftInvoiceState.Canceled;
        CancelReason = reason;
        CanceledBy = user;
        CanceledAt = now;
    }

    /// <summary>A second guard behind the services' checks under the Draft's lock: a transition from any other state is a bug.</summary>
    private void Require(params DraftInvoiceState[] from)
    {
        if (!from.Contains(State))
        {
            throw new InvalidOperationException($"Draft Invoice {Id} is {State}; this transition needs {string.Join(" or ", from)}.");
        }
    }
}

/// <summary>What a Draft Invoice is issued with: the issue unit's per-Payor result before its number is taken.</summary>
public sealed record DraftInvoiceData(
    Guid IssuanceId, Guid PrebillId, long PrebillNumber, Guid ArrangementId, Guid ClientId, Guid OfficeId, Guid PayorId, int PayorPosition, Guid PersonId,
    string? PayorName, Guid? BillingAttorneyId, DateOnly IssueDate, DateOnly DueDate, DateOnly? ApprovalDue, string Currency, decimal Gross, decimal Discounts,
    string? PayorCurrency, decimal? PayorRate, string Addressee);

/// <summary>What happened to a Draft Invoice or Invoice (invoices.md §3.16).</summary>
[System.Text.Json.Serialization.JsonConverter(typeof(System.Text.Json.Serialization.JsonStringEnumConverter<InvoiceEventKind>))]
public enum InvoiceEventKind
{
    Issued,
    Approved,
    ApprovalUndone,
    Canceled,

    /// <summary>A Draft Invoice replaced by its Payor's Invoice (plan step 4d).</summary>
    Invoiced,

    /// <summary>
    /// Invoiced while still awaiting the Client's approval, which the Tenant requires (invoices.md §3.4.6): by whom (the issuer, who holds
    /// <c>invoices.issue-unapproved</c> and confirmed it); detail: the Issuance and the Invoice. Written with <see cref="Invoiced"/>.
    /// </summary>
    ApprovalSkipped,

    /// <summary>A PDF of the document is ready (invoices.md §3.8.4); detail: the document's id, part, language and version.</summary>
    DocumentGenerated,

    /// <summary>A PDF failed after its retries; detail: the document's id and the error code.</summary>
    DocumentFailed,

    /// <summary><i>Gerar documento de novo</i>: a new version was queued; by whom; detail: the version.</summary>
    DocumentRequested,
}

/// <summary>One change of a Draft Invoice or Invoice, append-only (<c>invoice_event</c>, invoices.md §3.16).</summary>
public sealed class InvoiceEvent
{
    public const int DetailMaxLength = 4000;

    private InvoiceEvent()
    {
        By = "";
    }

    public Guid Id { get; private set; }
    public Guid DocumentId { get; private set; }
    public SeriesDocument Document { get; private set; }
    public InvoiceEventKind Kind { get; private set; }
    public DateTimeOffset At { get; private set; }
    public string By { get; private set; }
    public string? Reason { get; private set; }

    /// <summary>JSON: what the event names (numbers, Issuance, approver).</summary>
    public string? Detail { get; private set; }

    internal static InvoiceEvent Record(Guid documentId, SeriesDocument document, InvoiceEventKind kind, string by, DateTimeOffset now, string? reason = null, string? detail = null) => new()
    {
        Id = Guid.CreateVersion7(now),
        DocumentId = documentId,
        Document = document,
        Kind = kind,
        At = now,
        By = by,
        Reason = reason,
        Detail = detail is { Length: > DetailMaxLength } ? detail[..DetailMaxLength] : detail,
    };
}

/// <summary>Where an issue request stands.</summary>
[System.Text.Json.Serialization.JsonConverter(typeof(System.Text.Json.Serialization.JsonStringEnumConverter<IssueRequestState>))]
public enum IssueRequestState
{
    Queued,
    Running,

    /// <summary>Every unit ran: each issued or refused alone.</summary>
    Done,

    /// <summary>The job ended without running every unit (timed out, cancelled or failed); the units not run say so.</summary>
    Ended,
}

/// <summary>How one Pre-bill of an issue request ended.</summary>
[System.Text.Json.Serialization.JsonConverter(typeof(System.Text.Json.Serialization.JsonStringEnumConverter<IssueUnitOutcome>))]
public enum IssueUnitOutcome
{
    Pending,
    Issued,
    Refused,
}

/// <summary>
/// One issue act asked for by a User (invoices.md §3.4, §3.4.2): one or many Pre-bills, issued by one <c>invoice-issue</c> job, one unit
/// per Pre-bill, each succeeding or failing alone (ADR-0047 batches).
/// </summary>
public sealed class IssueRequest
{
    public const int MaxPrebills = 500;

    private IssueRequest()
    {
        RequestedBy = "";
    }

    public Guid Id { get; private set; }
    public SeriesDocument Document { get; private set; }
    public IssueRequestState State { get; private set; }
    public int Total { get; private set; }
    public int Issued { get; private set; }
    public int Refused { get; private set; }
    public string RequestedBy { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset? EndedAt { get; private set; }

    /// <summary>Why the job ended early (<c>timeout</c>, <c>canceled</c>); null otherwise.</summary>
    public string? EndCode { get; private set; }

    /// <summary>Invoices from the Pre-bills' approved Draft Invoices (plan step 4d): each unit issues from <i>Minuta emitida</i>.</summary>
    public bool FromDrafts { get; private set; }

    internal static IssueRequest Create(SeriesDocument document, int total, string user, DateTimeOffset now, bool fromDrafts = false) => new()
    {
        Id = Guid.CreateVersion7(now),
        Document = document,
        FromDrafts = fromDrafts,
        State = IssueRequestState.Queued,
        Total = total,
        RequestedBy = user,
        CreatedAt = now,
    };

    internal void Running() => State = IssueRequestState.Running;

    internal void Finish(DateTimeOffset now)
    {
        State = IssueRequestState.Done;
        EndedAt = now;
    }

    internal void End(string code, DateTimeOffset now)
    {
        State = IssueRequestState.Ended;
        EndCode = code.Length > Issuance.CodeMaxLength ? code[..Issuance.CodeMaxLength] : code;
        EndedAt = now;
    }
}

/// <summary>One Pre-bill of an <see cref="IssueRequest"/> and how it ended: the numbers taken, or the refusal code.</summary>
public sealed class IssueRequestUnit
{
    private IssueRequestUnit()
    {
    }

    public Guid RequestId { get; private set; }
    public int Seq { get; private set; }
    public Guid PrebillId { get; private set; }
    public IssueUnitOutcome Outcome { get; private set; }
    public string? Code { get; private set; }
    public Guid? IssuanceId { get; private set; }
    public long? FirstNumber { get; private set; }
    public long? LastNumber { get; private set; }

    /// <summary>Due dates the issuer typed per Payor position (JSON <c>{"1":"2027-01-15"}</c>), single Pre-bill only; null: Payment Terms.</summary>
    public string? DueDates { get; private set; }

    /// <summary>
    /// The Pre-bill's version when the issue was asked: the job refuses <c>stale</c> when it changed since (recalled, edited or forwarded
    /// again while the request waited), so it never issues amounts or due dates nobody looked at (invoices.md §3.4.2).
    /// </summary>
    public int PrebillVersion { get; private set; }

    /// <summary>
    /// How many times a run started this unit (invoices.md §3.4.3 item vi): counted before each start, in its own transaction, so a
    /// unit that keeps failing technically (or kills its worker) is refused <c>failed</c> after <see cref="MaxAttempts"/> and the
    /// request's other units still run.
    /// </summary>
    public int Attempts { get; private set; }

    /// <summary>Starts of one unit before it is refused <c>failed</c>.</summary>
    public const int MaxAttempts = 3;

    /// <summary>
    /// <i>Emitir mesmo assim</i> (invoices.md §3.4.6): the Draft Invoices awaiting approval that the issuer confirmed issuing without it
    /// (JSON array of ids, at most <see cref="MaxUnapprovedConfirmed"/>), single Pre-bill only; null: every Draft must be <i>Aprovada</i>
    /// when the Tenant requires it. The start and the commit refuse <c>draft-not-approved</c> when a Draft not in this list awaits approval.
    /// </summary>
    public string? UnapprovedConfirmed { get; private set; }

    /// <summary>Drafts one confirmation may name: 100 ids fit the column's 4,000 characters.</summary>
    public const int MaxUnapprovedConfirmed = 100;

    /// <summary>
    /// With <see cref="UnapprovedConfirmed"/>: the issuer's Active Profile at the request. The commit checks again, before its first lock,
    /// that the issuer still holds <c>invoices.issue</c> and <c>invoices.issue-unapproved</c> with it, else <c>permission-lost</c> (§3.4.6).
    /// </summary>
    public Guid? IssuerProfileId { get; private set; }

    internal static IssueRequestUnit Create(
        Guid requestId, int seq, Guid prebillId, int prebillVersion, string? dueDates, IReadOnlyCollection<Guid>? unapprovedConfirmed = null, Guid? issuerProfileId = null) => new()
        {
            RequestId = requestId,
            Seq = seq,
            PrebillId = prebillId,
            PrebillVersion = prebillVersion,
            Outcome = IssueUnitOutcome.Pending,
            DueDates = dueDates,
            UnapprovedConfirmed = unapprovedConfirmed is { Count: > 0 } ? System.Text.Json.JsonSerializer.Serialize(unapprovedConfirmed.Order()) : null,
            IssuerProfileId = unapprovedConfirmed is { Count: > 0 } ? issuerProfileId : null,
        };

    /// <summary>The ids of <see cref="UnapprovedConfirmed"/>; empty when none.</summary>
    public IReadOnlySet<Guid> ConfirmedUnapproved() =>
        UnapprovedConfirmed is null ? new HashSet<Guid>() : System.Text.Json.JsonSerializer.Deserialize<HashSet<Guid>>(UnapprovedConfirmed)!;

    /// <param name="last">The last number, in Payor order; null when the Drafts took numbers of more than one office's series (invoices.md §3.3).</param>
    internal void Issued(Guid issuanceId, long first, long? last)
    {
        Outcome = IssueUnitOutcome.Issued;
        IssuanceId = issuanceId;
        FirstNumber = first;
        LastNumber = last;
        Code = null;
    }

    internal void Refuse(string code, Guid? issuanceId)
    {
        Outcome = IssueUnitOutcome.Refused;
        Code = code.Length > Issuance.CodeMaxLength ? code[..Issuance.CodeMaxLength] : code;
        IssuanceId = issuanceId;
    }
}
