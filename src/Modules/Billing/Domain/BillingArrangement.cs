using LegalDesk.Modules.Billing.Contracts;
using LegalDesk.Platform.Tenancy.Contracts;
using LegalDesk.Platform.Tenancy.Contracts.Lists;

namespace LegalDesk.Modules.Billing.Domain;

/// <summary>
/// How some of one Client's work is billed and who pays (glossary: Billing Arrangement; ADR-0045, docs/specs/billing-arrangements.md).
/// Its <see cref="Coverage"/> says which kinds of items of which Matters it bills, from which month. Values are copied from the
/// Client when it is created, never inherited live.
/// </summary>
public sealed class BillingArrangement : IVersioned
{
    public const int NameMaxLength = 200;
    public const int TextMaxLength = 4000;
    public const string DefaultCurrency = "BRL";
    public const string DefaultLanguage = "pt-BR";

    /// <summary>The invoice languages the platform prints (ADR-0008).</summary>
    public static readonly IReadOnlyList<string> Languages = ["pt-BR", "en", "es"];

    private readonly List<ArrangementPayor> _payors = [];
    private readonly List<BillingCoverage> _coverage = [];
    private readonly List<ArrangementDiscount> _discounts = [];

    private BillingArrangement()
    {
        Code = Name = NameKey = Currency = InvoiceLanguage = CreatedBy = UpdatedBy = "";
    }

    public Guid Id { get; private set; }

    /// <summary>Sequential per Tenant; migrated rows keep their legacy code (ADR-0016).</summary>
    public string Code { get; private set; }

    /// <summary>Unique per Client, ignoring case and extra spaces. A Matter's own arrangement is named after the Matter.</summary>
    public string Name { get; private set; }

    /// <summary>The name in lower case with single spaces: unique per Client.</summary>
    public string NameKey { get; private set; }

    /// <summary>The name's search key (ListText.SearchKey): lists find and sort by it ignoring case and accents.</summary>
    public string? NameSearch { get; private set; }

    /// <summary>The Client it bills; can't change after creation.</summary>
    public Guid ClientId { get; private set; }

    /// <summary>Null only on arrangements created without one (a Tenant with no active hourly Fee Type): not ready to bill.</summary>
    public Guid? FeeTypeId { get; private set; }

    /// <summary>
    /// The billing office ("Escritório faturador"; spec §1): the Office whose invoice series numbers its Invoices and whose calendar dates
    /// them. Every Pre-bill freezes it at generation (SISJURI <c>PASTA.ORGNCODIG</c> → <c>PRE_FATURA.ORGNCODIG</c>). Null only on an
    /// arrangement the platform couldn't give one (a Matter created without an Office, a legacy Caso without one): not ready to bill.
    /// </summary>
    public Guid? BillingOfficeId { get; private set; }

    /// <summary>Billing Currency, ISO 4217 (BRL, USD, EUR...).</summary>
    public string Currency { get; private set; }

    public string InvoiceLanguage { get; private set; }
    public string? CoverLetterLanguage { get; private set; }

    /// <summary>Printed on Invoices.</summary>
    public string? Narrative { get; private set; }

    /// <summary>Internal notes, never printed.</summary>
    public string? Notes { get; private set; }

    public bool Active { get; private set; }
    public string? InactiveReason { get; private set; }

    /// <summary>
    /// Ready to bill, incomplete or inactive (spec §2 rule 7), as of <see cref="StatusMonth"/>. Computed by the application after
    /// every save and when the month turns (BillingDbContext.RefreshStatusAsync), never typed; stored so lists count it cheaply.
    /// </summary>
    public ArrangementStatus Status { get; private set; }

    /// <summary>The month <see cref="Status"/> was computed for: coverage in force changes only when the month turns.</summary>
    public DateOnly StatusMonth { get; private set; }

    /// <summary>
    /// A User changed the Payors on this arrangement: the Pre-load, run again, no longer replaces them with the legacy Payor
    /// (ADR-0017: the Tenant's edits made in the platform win).
    /// </summary>
    public bool PayorsChangedByUser { get; private set; }

    /// <summary>
    /// Billing's Pre-load set the Payors from the legacy billing data (SISJURI's multipayer rows): the Payors belong to the arrangement
    /// (ADR-0045), so Legal's step no longer puts back the Matter's single legacy Payor on a re-run. Billing's step keeps them in step.
    /// </summary>
    public bool PayorsSetByBillingPreload { get; private set; }

    /// <summary>
    /// <see cref="Currency"/> came from a legacy currency with no ISO code (<see cref="Domain.CurrencyCheck"/>): the Pre-load sets it,
    /// emission refuses the arrangement while it is <see cref="CurrencyCheck.Unconfirmed"/>, a User's explicit choice of this field confirms it.
    /// </summary>
    public CurrencyCheck CurrencyCheck { get; private set; }

    /// <summary>The same for <see cref="CapCurrency"/> (the caps' currency, or the legacy currency of a migrated cap balance).</summary>
    public CurrencyCheck CapCurrencyCheck { get; private set; }

    /// <summary>Some currency of the arrangement is still a placeholder: never billed.</summary>
    public bool CurrencyUnconfirmed => CurrencyCheck == CurrencyCheck.Unconfirmed || CapCurrencyCheck == CurrencyCheck.Unconfirmed;

    public CurrencyCheck CheckOf(ArrangementCurrencyField field) => field == ArrangementCurrencyField.Currency ? CurrencyCheck : CapCurrencyCheck;

    private void SetCheck(ArrangementCurrencyField field, CurrencyCheck check)
    {
        if (field == ArrangementCurrencyField.Currency)
        {
            CurrencyCheck = check;
        }
        else
        {
            CapCurrencyCheck = check;
        }
    }

    /// <summary>The Pre-load found a legacy currency with no ISO code for this field; one a User already confirmed stays confirmed.</summary>
    internal bool MarkCurrencyUnconfirmed(ArrangementCurrencyField field = ArrangementCurrencyField.Currency)
    {
        if (CheckOf(field) != CurrencyCheck.None)
        {
            return false;
        }

        SetCheck(field, CurrencyCheck.Unconfirmed);
        return true;
    }

    /// <summary>A Pre-load re-run found the field's ISO code: nothing left to confirm there.</summary>
    internal void CurrencyMapped(ArrangementCurrencyField field)
    {
        if (CheckOf(field) == CurrencyCheck.Unconfirmed)
        {
            SetCheck(field, CurrencyCheck.None);
        }
    }

    /// <summary>A User picked or confirmed this field's currency in the editor; the other field stays as it is.</summary>
    internal bool ConfirmCurrency(ArrangementCurrencyField field)
    {
        if (CheckOf(field) != CurrencyCheck.Unconfirmed)
        {
            return false;
        }

        SetCheck(field, CurrencyCheck.Confirmed);
        return true;
    }

    /// <summary>Where a migrated row came from (ADR-0016), e.g. <c>ldesk.cad_caso</c> for a migrated Matter's own arrangement.</summary>
    public string? LegacySource { get; private set; }

    public string? LegacyId { get; private set; }

    public IReadOnlyList<ArrangementPayor> Payors => _payors;

    /// <summary>
    /// The Payors in the one order a Pre-bill uses (positions, the leftover cent to the first, the snapshot): largest share first,
    /// then by id. The stored rows have no order of their own, and each database may return them differently.
    /// </summary>
    public IReadOnlyList<ArrangementPayor> PayorsInOrder() => [.. _payors.OrderByDescending(p => p.Share).ThenBy(p => p.Id)];
    public IReadOnlyList<BillingCoverage> Coverage => _coverage;

    /// <summary>The fixed-fee terms (spec §4.1), for the methods that use them; all null otherwise. Stored as the fixed_* columns.</summary>
    public FixedFeeTerms FixedFee
    {
        get => new()
        {
            Currency = FixedCurrency,
            BaseValue = FixedBaseValue,
            BaseDate = FixedBaseDate,
            PeriodicityMonths = FixedPeriodicityMonths,
            ReferenceStart = FixedReferenceStart,
            ReferenceEnd = FixedReferenceEnd,
            FirstDueDate = FixedFirstDueDate,
            Correction = FixedCorrection,
            CorrectionIndex = FixedCorrectionIndex,
            CorrectionPeriodicityMonths = FixedCorrectionPeriodicityMonths,
            CorrectionRateFrom = FixedCorrectionRateFrom,
            CorrectionRateTo = FixedCorrectionRateTo,
            OpenEnded = FixedOpenEnded,
            BillAtMatterEnd = FixedBillAtMatterEnd,
            Description = FixedDescription,
        };
        private set
        {
            FixedCurrency = value.Currency;
            FixedBaseValue = value.BaseValue;
            FixedBaseDate = value.BaseDate;
            FixedPeriodicityMonths = value.PeriodicityMonths;
            FixedReferenceStart = value.ReferenceStart;
            FixedReferenceEnd = value.ReferenceEnd;
            FixedFirstDueDate = value.FirstDueDate;
            FixedCorrection = value.Correction;
            FixedCorrectionIndex = value.CorrectionIndex;
            FixedCorrectionPeriodicityMonths = value.CorrectionPeriodicityMonths;
            FixedCorrectionRateFrom = value.CorrectionRateFrom;
            FixedCorrectionRateTo = value.CorrectionRateTo;
            FixedOpenEnded = value.OpenEnded;
            FixedBillAtMatterEnd = value.BillAtMatterEnd;
            FixedDescription = value.Description;
        }
    }

    public string? FixedCurrency { get; private set; }
    public decimal? FixedBaseValue { get; private set; }
    public DateOnly? FixedBaseDate { get; private set; }
    public int? FixedPeriodicityMonths { get; private set; }
    public DateOnly? FixedReferenceStart { get; private set; }
    public DateOnly? FixedReferenceEnd { get; private set; }
    public DateOnly? FixedFirstDueDate { get; private set; }
    public FixedFeeCorrection FixedCorrection { get; private set; }
    public string? FixedCorrectionIndex { get; private set; }
    public int? FixedCorrectionPeriodicityMonths { get; private set; }
    public string? FixedCorrectionRateFrom { get; private set; }
    public string? FixedCorrectionRateTo { get; private set; }
    public bool FixedOpenEnded { get; private set; }
    public bool FixedBillAtMatterEnd { get; private set; }
    public string? FixedDescription { get; private set; }

    /// <summary>
    /// "Data do câmbio" (docs/specs/prebill-review.md §3.10, billing-methods-m3b.md §3.4): the date whose Exchange Rate the issue of a Draft
    /// Invoice or Invoice will propose (milestone 5), <see cref="Domain.ExchangeRateDate.IssueDate"/> (the default) or
    /// <see cref="Domain.ExchangeRateDate.PrebillDate"/>. Recorded only for now: the Pre-bill always freezes the rate of the day before it
    /// was generated.
    /// </summary>
    public ExchangeRateDate ExchangeRateDate { get; private set; }

    /// <summary>Its instalments need approval before a Pre-bill bills them (LegalDesk 12 <c>REQUER_APROVACAO_PARCELAS</c>, SISJURI <c>APROVAR_PARCELAS</c>).</summary>
    public bool InstalmentsNeedApproval { get; private set; }

    /// <summary>
    /// The arrangement's Payment Terms (glossary; docs/specs/invoices.md §3.5), as JSON (<see cref="PaymentTermsCodec"/>): copied from the
    /// Client's default when the arrangement is created; null means the Tenant's default days (<c>billing.defaultDueDays.*</c>).
    /// </summary>
    public string? PaymentTermsJson { get; private set; }

    public PaymentTerms? PaymentTerms => PaymentTermsCodec.Read(PaymentTermsJson);

    /// <summary>A User set the Payment Terms: the Pre-load leaves them alone from then on (ADR-0017).</summary>
    public bool PaymentTermsSetByUser { get; private set; }

    /// <summary>Sets the Payment Terms (null: none); true when they changed.</summary>
    public bool SetPaymentTerms(PaymentTerms? terms)
    {
        if (PaymentTermsCodec.Same(PaymentTermsJson, terms))
        {
            return false;
        }

        PaymentTermsJson = PaymentTermsCodec.Write(terms);
        return true;
    }

    /// <summary>Misto excess terms (spec billing-methods-m3.md §3.2), columns prefixed excess_.</summary>
    public ExcessTerms Excess
    {
        get => new()
        {
            FrequencyMonths = ExcessFrequencyMonths,
            AllowanceKind = ExcessAllowanceKind,
            AllowanceValue = ExcessAllowanceValue,
            AllowanceHours = ExcessAllowanceHours,
        };
        private set
        {
            ExcessFrequencyMonths = value.FrequencyMonths;
            ExcessAllowanceKind = value.AllowanceKind;
            ExcessAllowanceValue = value.AllowanceKind == AllowanceKind.Value ? value.AllowanceValue : null;
            ExcessAllowanceHours = value.AllowanceKind == AllowanceKind.Hours ? value.AllowanceHours : null;
        }
    }

    public int? ExcessFrequencyMonths { get; private set; }
    public AllowanceKind? ExcessAllowanceKind { get; private set; }
    public decimal? ExcessAllowanceValue { get; private set; }
    public decimal? ExcessAllowanceHours { get; private set; }

    /// <summary>Valor mínimo variant (spec billing-methods-m3.md §3.3), columns prefixed minimum_; the minimum is the fixed base value.</summary>
    public MinimumTerms Minimum
    {
        get => new() { Variant = MinimumVariant, DiscountPercent = MinimumDiscountPercent, AllowanceHours = MinimumAllowanceHours };
        private set
        {
            MinimumVariant = value.Variant;
            MinimumDiscountPercent = value.Variant == Domain.MinimumVariant.MinimumDiscount ? value.DiscountPercent : null;
            MinimumAllowanceHours = value.Variant == Domain.MinimumVariant.HourAllowance ? value.AllowanceHours : null;
        }
    }

    public MinimumVariant? MinimumVariant { get; private set; }
    public decimal? MinimumDiscountPercent { get; private set; }
    public decimal? MinimumAllowanceHours { get; private set; }

    /// <summary>Caps (spec billing-methods-m3.md §3.4-3.5), columns prefixed cap_.</summary>
    public CapTerms Caps
    {
        get => new() { Currency = CapCurrency, OverallAmount = CapOverallAmount, OpeningConsumed = CapOpeningConsumed, InvoiceAmount = CapInvoiceAmount };
        private set
        {
            CapCurrency = value.Currency;
            CapOverallAmount = value.OverallAmount;
            CapOpeningConsumed = value.OverallAmount is null ? null : value.OpeningConsumed;
            CapInvoiceAmount = value.InvoiceAmount;
        }
    }

    public string? CapCurrency { get; private set; }
    public decimal? CapOverallAmount { get; private set; }
    public decimal? CapOpeningConsumed { get; private set; }
    public decimal? CapInvoiceAmount { get; private set; }

    /// <summary>What open and billed Pre-bills reserved of the overall cap: the running sum of the Cap Ledger (spec §3.4).</summary>
    public decimal CapReserved { get; private set; }

    /// <summary>The Carried Balance of the per-invoice cap: the running sum of the Cap Ledger's carries and draws (spec §3.5).</summary>
    public decimal CarriedBalance { get; private set; }

    /// <summary>What is left of the overall cap; null without one. Never below zero (SISJURI <c>RCR.LIMITE</c>).</summary>
    public decimal? CapRemaining => CapMath.Remaining(CapOverallAmount, CapOpeningConsumed, CapLegacyConsumed, CapsFromPreload, CapReserved);

    /// <summary>
    /// What SISJURI had invoiced against the overall cap (<c>fn_retornavalfaturado</c>), written only by the cap Pre-load slice
    /// (billing-methods-m3.md §6) so it never overwrites <see cref="CapOpeningConsumed"/> (<c>SALDOINICIALHORA</c>) or the reverse.
    /// </summary>
    public decimal? CapLegacyConsumed { get; private set; }

    /// <summary>The Pre-load set the caps: the remaining is unknown until <see cref="CapLegacyConsumed"/> is migrated.</summary>
    public bool CapsFromPreload { get; private set; }

    /// <summary>The cap Pre-load: what SISJURI had invoiced against the overall cap (billing-methods-m3.md §6); true when it changed.</summary>
    internal bool SetCapLegacyConsumed(decimal consumed)
    {
        if (CapLegacyConsumed == consumed)
        {
            return false;
        }

        CapLegacyConsumed = consumed;
        return true;
    }

    /// <summary>
    /// The last Minimum Period a User confirmed billing at once (its first day): more than <see cref="MinimumFee.PeriodsWithoutConfirmation"/>
    /// ended periods bill in one batch only through it (billing-methods-m3.md §3.3, Billing Issue <c>minimum-many-periods</c>).
    /// </summary>
    public DateOnly? MinimumConfirmedThrough { get; private set; }

    internal void ConfirmMinimumPeriods(DateOnly through, string user, DateTimeOffset now)
    {
        MinimumConfirmedThrough = Months.Start(through);
        Touch(user, now);
    }

    /// <summary>The Pre-load: its caps, and whether SISJURI's consumption is still to come.</summary>
    internal void MarkCapsFromPreload(bool fromPreload) => CapsFromPreload = fromPreload;

    /// <summary>
    /// Billing Stopped per Item Kind (glossary; spec billing-arrangements.md §4.4), columns prefixed stopped_: a kind with a reason is
    /// not billed and its items stay Unbilled.
    /// </summary>
    public BillingStop Stopped
    {
        get => new(StoppedFeesReason, StoppedServicesReason, StoppedExpensesReason, StoppedSuccessFeesReason);
        private set
        {
            StoppedFeesReason = BillingStop.Clean(value.Fees);
            StoppedServicesReason = BillingStop.Clean(value.Services);
            StoppedExpensesReason = BillingStop.Clean(value.Expenses);
            StoppedSuccessFeesReason = BillingStop.Clean(value.SuccessFees);
        }
    }

    public string? StoppedFeesReason { get; private set; }
    public string? StoppedServicesReason { get; private set; }
    public string? StoppedExpensesReason { get; private set; }
    public string? StoppedSuccessFeesReason { get; private set; }

    private static BillingStop Normalized(BillingStop s) =>
        new(BillingStop.Clean(s.Fees), BillingStop.Clean(s.Services), BillingStop.Clean(s.Expenses), BillingStop.Clean(s.SuccessFees));

    /// <summary>Whether any kind is stopped (the list field <c>billingStopped</c>).</summary>
    public bool AnyStopped => Stopped.Any;

    /// <summary>The stops are the legacy's, set by the Pre-load (<c>billing_stopped_from_preload</c>; cleared when a User changes them).</summary>
    public bool StoppedFromPreload { get; private set; }

    /// <summary>A User changed the stops: the Pre-load never touches them again.</summary>
    public bool StoppedByUser { get; private set; }

    /// <summary>
    /// The Pre-load's stops (SISJURI <c>ENC_HONOR</c>/<c>ENC_DESP</c>, LegalDesk 12 <c>ENCERRAMENTO_COBRANCA_*</c>): applied while no User
    /// changed them, so the legacy decides until the Cutover (ADR-0017); true when something changed.
    /// </summary>
    internal bool StopFromPreload(BillingStop stop)
    {
        if (StoppedByUser || (stop == Stopped && (StoppedFromPreload || !stop.Any)))
        {
            return false;
        }

        Stopped = stop;
        StoppedFromPreload = stop.Any;
        return true;
    }

    /// <summary>The discounts in print order (spec §3); the first, a percentage on fees for all Matters, is the standard discount.</summary>
    public IReadOnlyList<ArrangementDiscount> Discounts => _discounts;

    /// <summary>How the Invoice heads the Matters (spec §5). The Pre-bill always keeps each item's real Matter.</summary>
    public InvoicePresentation Presentation { get; private set; }

    /// <summary>With "as one Matter": the lead Matter (a covered one), or <see cref="PresentedAsTitle"/>.</summary>
    public Guid? PresentedAsMatterId { get; private set; }

    public string? PresentedAsTitle { get; private set; }

    /// <summary>With "as one Matter": print each line's real Matter.</summary>
    public bool ShowLineMatter { get; private set; }

    /// <summary>
    /// The standard discount in <paramref name="month"/> (spec §3): the first discount in force that month, in print order
    /// (then by id, so the choice is deterministic), when it is a percentage on fees for every Matter. A discount that ended
    /// or hasn't started is ignored, so the next one in force can be the standard discount.
    /// </summary>
    public ArrangementDiscount? StandardDiscountIn(DateOnly month) =>
        _discounts.Where(d => d.InForce(month)).OrderBy(d => d.SortOrder).ThenBy(d => d.Id).FirstOrDefault()
            is { Kind: DiscountKind.Percentage, AppliesToFees: true, MatterIdsJson: null } first ? first : null;

    public string CreatedBy { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public string UpdatedBy { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }

    /// <summary>Optimistic concurrency (ADR-0026): checked on update, incremented on every save.</summary>
    public int Version { get; private set; }

    void IVersioned.IncrementVersion() => Version++;

    public static string Normalize(string name) => string.Join(' ', name.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    public static BillingArrangement Create(Guid clientId, string code, ArrangementData data, IReadOnlyList<PayorData> payors, string user, DateTimeOffset now, Guid? id = null)
    {
        var arrangement = new BillingArrangement
        {
            Id = id ?? Guid.CreateVersion7(now),
            ClientId = clientId,
            Code = code,
            Active = true,
            Status = ArrangementStatus.Incomplete,
            StatusMonth = DateOnly.MinValue,
            CreatedBy = user,
            CreatedAt = now,
        };
        arrangement.Update(data, payors, user, now);
        return arrangement;
    }

    /// <summary>
    /// Applies already-validated settings and Payors (see BillingArrangementService). Payors keep their id per Person; null keeps the
    /// Payors as they are (the Pre-load, when a User changed them or the legacy repeats a Person).
    /// </summary>
    public void Update(ArrangementData data, IReadOnlyList<PayorData>? payors, string user, DateTimeOffset now)
    {
        Name = Normalize(data.Name);
        NameKey = Name.ToLowerInvariant();
        NameSearch = ListText.SearchKey(Name);
        FeeTypeId = data.FeeTypeId;
        if (data.BillingOfficeId is { } office)
        {
            BillingOfficeId = office;
        }

        Currency = data.Currency.Trim().ToUpperInvariant();
        InvoiceLanguage = data.InvoiceLanguage;
        CoverLetterLanguage = data.CoverLetterLanguage;
        Narrative = string.IsNullOrWhiteSpace(data.Narrative) ? null : data.Narrative.Trim();
        Notes = string.IsNullOrWhiteSpace(data.Notes) ? null : data.Notes.Trim();
        if (data.FixedFee is { } terms)
        {
            FixedFee = terms with
            {
                Currency = string.IsNullOrWhiteSpace(terms.Currency) ? null : terms.Currency.Trim().ToUpperInvariant(),
                CorrectionIndex = string.IsNullOrWhiteSpace(terms.CorrectionIndex) || terms.Correction != FixedFeeCorrection.Index ? null : terms.CorrectionIndex.Trim(),
                CorrectionRateFrom = string.IsNullOrWhiteSpace(terms.CorrectionRateFrom) || terms.Correction != FixedFeeCorrection.ConversionTable ? null : terms.CorrectionRateFrom.Trim().ToUpperInvariant(),
                CorrectionRateTo = string.IsNullOrWhiteSpace(terms.CorrectionRateTo) || terms.Correction != FixedFeeCorrection.ConversionTable ? null : terms.CorrectionRateTo.Trim().ToUpperInvariant(),
                Description = string.IsNullOrWhiteSpace(terms.Description) ? null : terms.Description.Trim(),
            };
        }

        if (data.Excess is { } excess)
        {
            Excess = excess;
        }

        if (data.Minimum is { } minimum)
        {
            Minimum = minimum;
        }

        if (data.Caps is { } caps)
        {
            Caps = caps with { Currency = string.IsNullOrWhiteSpace(caps.Currency) ? null : caps.Currency.Trim().ToUpperInvariant() };
        }

        if (data.Stopped is { } stopped && Normalized(stopped) != Stopped)
        {
            Stopped = stopped;
            StoppedFromPreload = false; // a User's choice from now on
            StoppedByUser = true;
        }

        if (data.InstalmentsNeedApproval is { } approval)
        {
            InstalmentsNeedApproval = approval;
        }

        if (data.ExchangeRateDate is { } rateDate && Enum.IsDefined(rateDate))
        {
            ExchangeRateDate = rateDate;
        }

        if (data.PaymentTerms is { } paymentTerms)
        {
            SetPaymentTerms(paymentTerms.Value);
            PaymentTermsSetByUser = true;
        }

        if (data.Presentation is { } p)
        {
            Presentation = p.Mode;
            PresentedAsMatterId = p.Mode == InvoicePresentation.AsOneMatter ? p.PresentedAsMatterId : null;
            PresentedAsTitle = p.Mode == InvoicePresentation.AsOneMatter && !string.IsNullOrWhiteSpace(p.PresentedAsTitle) ? p.PresentedAsTitle.Trim() : null;
            ShowLineMatter = p.Mode == InvoicePresentation.AsOneMatter && p.ShowLineMatter;
        }

        if (data.Discounts is { } discounts)
        {
            SetDiscounts(discounts, now);
        }

        if (payors is not null)
        {
            SetPayors(payors, now);
        }

        Touch(user, now);
    }

    internal void MarkPayorsChangedByUser() => PayorsChangedByUser = true;

    internal void MarkPayorsSetByBillingPreload() => PayorsSetByBillingPreload = true;

    /// <summary>The legacy billing data no longer gives Payors (none brought over, or a Person twice): Legal's step may restore the Matter's.</summary>
    internal void ReleasePayorsSetByBillingPreload() => PayorsSetByBillingPreload = false;

    /// <summary>A Fee Type whose method uses no fixed fee clears the terms (spec §2 rule 14).</summary>
    internal void ClearFixedFee() => FixedFee = new();

    /// <summary>A Fee Type change clears the terms the new method doesn't use (spec §2 rule 14; billing-methods-m3.md §3.6).</summary>
    internal void ClearMethodTerms(BillingMethod? method)
    {
        if (method != BillingMethod.Mixed)
        {
            Excess = new();
        }

        if (method != BillingMethod.MinimumValue)
        {
            Minimum = new();
        }

        if (method is not (BillingMethod.HourlyOverallCap or BillingMethod.HourlyInvoiceCap))
        {
            Caps = new();
            CapsFromPreload = false;
            CapLegacyConsumed = null;
        }
    }

    /// <summary>Emission and the Pre-load move the running cap amounts with a <see cref="CapLedgerEntry"/> in the same transaction.</summary>
    internal void Apply(CapLedgerEntry entry)
    {
        if (entry.Kind is CapLedgerKind.Carry or CapLedgerKind.Draw)
        {
            CarriedBalance += entry.Amount;
        }
        else if (entry.Kind is not (CapLedgerKind.Consume or CapLedgerKind.Unconsume)) // they record a reservation already counted (invoices.md §3.4 step 6, §3.7.5)
        {
            CapReserved += entry.Amount;
        }
    }

    /// <summary>Replaces the discounts in the order sent, keeping the row (and its id) of one sent with its id.</summary>
    private void SetDiscounts(IReadOnlyList<DiscountData> discounts, DateTimeOffset now)
    {
        var existing = _discounts.ToDictionary(d => d.Id);
        _discounts.Clear();
        for (var i = 0; i < discounts.Count; i++)
        {
            var data = discounts[i];
            if (data.Id is { } id && existing.Remove(id, out var row))
            {
                row.Set(data, i);
                _discounts.Add(row);
            }
            else
            {
                _discounts.Add(ArrangementDiscount.Create(Id, data, i, now));
            }
        }
    }

    /// <summary>Replaces the Payors, keeping the row (and its id) of a Person that stays.</summary>
    public void SetPayors(IReadOnlyList<PayorData> payors, DateTimeOffset now)
    {
        // A migrated duplicate (same Person twice) keeps its first row; the save that removes the other fixes it.
        var existing = _payors.GroupBy(p => p.PersonId).ToDictionary(g => g.Key, g => g.OrderBy(p => p.Id).First());
        _payors.Clear();
        foreach (var p in payors)
        {
            if (existing.TryGetValue(p.PersonId, out var row))
            {
                row.Set(p, now);
                _payors.Add(row);
            }
            else
            {
                var payor = new ArrangementPayor(Guid.CreateVersion7(now), p.PersonId, p.AddressId, p.Share, p.PoNumber);
                payor.Set(p, now);
                _payors.Add(payor);
            }
        }
    }

    public void Touch(string user, DateTimeOffset now)
    {
        UpdatedBy = user;
        UpdatedAt = now;
    }

    public void AddCoverage(BillingCoverage row) => _coverage.Add(row);

    public void RemoveCoverage(BillingCoverage row) => _coverage.Remove(row);

    public void Deactivate(string reason, string user, DateTimeOffset now)
    {
        Active = false;
        InactiveReason = reason;
        Touch(user, now);
    }

    public void Activate(string user, DateTimeOffset now)
    {
        Active = true;
        InactiveReason = null;
        Touch(user, now);
    }

    internal void SetLegacyKey(string source, string id)
    {
        LegacySource = source;
        LegacyId = id;
    }

    /// <summary>
    /// Merged Persons' shares move to the kept Person (ADR-0028 §5, spec rule 13). If both paid, they become one Payor with the
    /// shares added, at the kept Person's own row's address, so each Person still appears once and the shares still add up.
    /// </summary>
    /// <param name="notes">Receives what the merge discarded (a merged Payor's own discount or own billing office), for the history.</param>
    internal bool MovePayors(IReadOnlySet<Guid> merged, Guid kept, List<string>? notes = null)
    {
        // Invoice Contacts are a role of their Person too (ADR-0035 §6): they move to the kept Person with their contact points,
        // whose ids the merge keeps.
        var contactsMoved = false;
        foreach (var payor in _payors)
        {
            contactsMoved |= payor.MoveContacts(merged, kept);
        }

        if (!_payors.Any(p => merged.Contains(p.PersonId)))
        {
            return contactsMoved;
        }

        var keptOwn = _payors.Where(p => p.PersonId == kept).ToHashSet();
        foreach (var payor in _payors.Where(p => merged.Contains(p.PersonId)))
        {
            payor.MoveTo(kept);
        }

        foreach (var group in _payors.GroupBy(p => p.PersonId).Where(g => g.Count() > 1).ToList())
        {
            // The kept Person's own row wins (its address is the one the firm chose); otherwise the largest share. Never row order.
            var ordered = group.OrderBy(p => keptOwn.Contains(p) ? 0 : 1).ThenByDescending(p => p.Share).ThenBy(p => p.Id).ToList();
            var first = ordered[0];
            foreach (var other in ordered.Skip(1))
            {
                if (first.Absorb(other) is { } note)
                {
                    notes?.Add(note);
                }

                _payors.Remove(other);
            }
        }

        return true;
    }
}

/// <summary>A Person paying a share of a Billing Arrangement's Invoices, at a billing address of its own (glossary: Payor).</summary>
public sealed class ArrangementPayor(Guid id, Guid personId, Guid? addressId, decimal share, string? poNumber)
{
    public const int PoNumberMaxLength = 50;

    private readonly List<InvoiceContact> _contacts = [];

    public Guid Id { get; private set; } = id;
    public Guid PersonId { get; private set; } = personId;

    /// <summary>Its billing address: the invoice and the NFS-e go there by default (ADR-0045 §4).</summary>
    public Guid? AddressId { get; private set; } = addressId;

    /// <summary>Percentage with two decimals; an arrangement's shares add up to exactly 100.00.</summary>
    public decimal Share { get; private set; } = share;

    /// <summary>The client's purchase order number for this Payor's invoices (LegalDesk 12 <c>PO_NUMBER</c>).</summary>
    public string? PoNumber { get; private set; } = poNumber;

    /// <summary>
    /// Per-Payor override of the arrangement's Billing Currency (spec §1.2; LegalDesk 12 <c>ID_MOEDA</c>): null means the
    /// arrangement's. Its Invoice is in this currency; the conversion is the Pre-bill's (Exchange Rates).
    /// </summary>
    public string? CurrencyOverride { get; private set; }

    /// <summary>Per-Payor override of the invoice language (LegalDesk 12 <c>ID_IDIOMARELATORIO</c>); null means the arrangement's.</summary>
    public string? InvoiceLanguageOverride { get; private set; }

    /// <summary>Per-Payor override of the cover letter language (LegalDesk 12 <c>ID_IDIOMACARTA</c>); null means the arrangement's.</summary>
    public string? CoverLetterLanguageOverride { get; private set; }

    /// <summary>
    /// The Payor's own discount (%), replacing the arrangement's percentage discounts on this Payor's share (spec §1.2, §3
    /// step 5; LegalDesk 12 <c>CAD_REGRA_FATURAMENTO_PAGADOR.DESCONTO_PADRAO</c>); null means the arrangement's discounts.
    /// −99.99 to 100.00, two decimals (negative is a surcharge).
    /// </summary>
    public decimal? DiscountOverride { get; private set; }

    /// <summary>The Payor's own Payment Terms (invoices.md §3.5), as JSON; null means the arrangement's.</summary>
    public string? PaymentTermsOverrideJson { get; private set; }

    /// <summary>
    /// The Payor's own billing office (spec §1.2, invoices.md §3.3; SISJURI <c>CAD_MULTIPAYER_PASTA.ORGNCODIG</c>): its Draft Invoices and
    /// Invoices are numbered in this office's series and dated on its calendar. Null means the arrangement's. Frozen per Payor on each
    /// Pre-bill at generation (<see cref="PrebillPayorTotal.BillingOfficeId"/>).
    /// </summary>
    public Guid? BillingOfficeOverrideId { get; private set; }

    public PaymentTerms? PaymentTermsOverride => PaymentTermsCodec.Read(PaymentTermsOverrideJson);

    /// <summary>
    /// Who receives this Payor's Invoice (glossary: Invoice Contact; ADR-0035 §7): exactly one primary (the addressee, "A/C"),
    /// the others copied, in <see cref="InvoiceContact.SortOrder"/>.
    /// </summary>
    public IReadOnlyList<InvoiceContact> Contacts => _contacts;

    /// <summary>Whether any override is set: the arrangement warns "N pagadores têm valores próprios".</summary>
    public bool HasOverrides =>
        CurrencyOverride is not null || InvoiceLanguageOverride is not null || CoverLetterLanguageOverride is not null || DiscountOverride is not null
        || PaymentTermsOverrideJson is not null || BillingOfficeOverrideId is not null;

    internal void Set(PayorData data, DateTimeOffset now)
    {
        AddressId = data.AddressId;
        Share = data.Share;
        PoNumber = data.PoNumber;
        if (data.Overrides is { } o)
        {
            CurrencyOverride = o.Currency;
            DiscountOverride = o.Discount;
            InvoiceLanguageOverride = o.InvoiceLanguage;
            CoverLetterLanguageOverride = o.CoverLetterLanguage;
            BillingOfficeOverrideId = o.BillingOfficeId;
            if (!PaymentTermsCodec.Same(PaymentTermsOverrideJson, o.PaymentTerms))
            {
                PaymentTermsOverrideJson = PaymentTermsCodec.Write(o.PaymentTerms); // values, not text: jsonb returns its own form
            }
        }

        if (data.Contacts is { } contacts)
        {
            SetContacts(contacts, now);
        }
        else if (_contacts.Count == 0)
        {
            // A new Payor starts with itself as its primary Invoice Contact, at its main e-mail (ADR-0035 §7).
            _contacts.Add(new InvoiceContact(Guid.CreateVersion7(now), PersonId, null, null, null, true, 0));
        }
    }

    /// <summary>Replaces the Invoice Contacts, keeping the row (and its id) of a Person that stays.</summary>
    private void SetContacts(IReadOnlyList<InvoiceContactData> contacts, DateTimeOffset now)
    {
        var existing = _contacts.GroupBy(c => c.PersonId).ToDictionary(g => g.Key, g => g.First());
        _contacts.Clear();
        for (var i = 0; i < contacts.Count; i++)
        {
            var data = contacts[i];
            var row = existing.TryGetValue(data.PersonId, out var found) ? found : new InvoiceContact(Guid.CreateVersion7(now), data.PersonId, null, null, null, false, i);
            row.Set(data, i);
            _contacts.Add(row);
        }
    }

    internal void MoveTo(Guid personId) => PersonId = personId;

    /// <summary>Contacts on a merged Person move to the kept one; if the kept one was already a contact, one row stays (the primary).</summary>
    internal bool MoveContacts(IReadOnlySet<Guid> merged, Guid kept)
    {
        if (!_contacts.Any(c => merged.Contains(c.PersonId)))
        {
            return false;
        }

        foreach (var contact in _contacts.Where(c => merged.Contains(c.PersonId)))
        {
            contact.MoveTo(kept);
        }

        foreach (var group in _contacts.GroupBy(c => c.PersonId).Where(g => g.Count() > 1).ToList())
        {
            var ordered = group.OrderByDescending(c => c.IsPrimary).ThenBy(c => c.SortOrder).ThenBy(c => c.Id).ToList();
            foreach (var other in ordered.Skip(1))
            {
                _contacts.Remove(other);
            }
        }

        return true;
    }

    /// <summary>
    /// Takes in a merged Payor's share and contacts. Its own discount is never carried over: applied to the whole merged share,
    /// it would change what the surviving Payor is billed; a discarded one is returned for the history, as is a different own billing
    /// office when both had one (the surviving Payor's is kept).
    /// </summary>
    internal string? Absorb(ArrangementPayor other)
    {
        Share += other.Share;
        AddressId ??= other.AddressId;
        PoNumber ??= other.PoNumber;
        CurrencyOverride ??= other.CurrencyOverride;
        InvoiceLanguageOverride ??= other.InvoiceLanguageOverride;
        CoverLetterLanguageOverride ??= other.CoverLetterLanguageOverride;
        PaymentTermsOverrideJson ??= other.PaymentTermsOverrideJson;
        // A second, different own billing office cannot be kept too (one Payor, one series): the surviving Payor's wins, and the history says so.
        var officeDropped = other.BillingOfficeOverrideId is { } o && BillingOfficeOverrideId is { } mine && o != mine
            ? $"billing office {o} of the merged Payor discarded; kept {mine}"
            : null;
        BillingOfficeOverrideId ??= other.BillingOfficeOverrideId;
        var discountDropped = other.DiscountOverride is { } d && d != DiscountOverride
            ? string.Create(System.Globalization.CultureInfo.InvariantCulture, $"discount {d:0.00}% of the merged Payor discarded; kept {(DiscountOverride is { } k ? $"{k:0.00}%" : "the arrangement's")}")
            : null;
        var discarded = (discountDropped, officeDropped) switch
        {
            (null, null) => null,
            ({ } x, null) => x,
            (null, { } y) => y,
            ({ } x, { } y) => $"{x}; {y}",
        };
        var next = _contacts.Count == 0 ? 0 : _contacts.Max(c => c.SortOrder) + 1;
        foreach (var c in other._contacts.Where(c => _contacts.All(mine => mine.PersonId != c.PersonId)).OrderBy(c => c.SortOrder))
        {
            // A copy: an owned row never changes owner (EF Core).
            _contacts.Add(new InvoiceContact(Guid.CreateVersion7(), c.PersonId, c.EmailId, c.AddressId, c.PhoneId, false, next++));
        }

        if (_contacts.Count > 0 && !_contacts.Any(c => c.IsPrimary))
        {
            _contacts.OrderBy(c => c.SortOrder).First().Promote();
        }

        return discarded;
    }
}

/// <summary>
/// A Person who receives a Payor's Invoices (glossary: Invoice Contact; ADR-0035 §7), reached at contact points chosen for the
/// role by reference (never copied). Blank e-mail or phone means the Person's main one; a blank delivery address means the
/// Payor's billing address, where the invoice and the NFS-e go by default (ADR-0045 §4).
/// </summary>
public sealed class InvoiceContact(Guid id, Guid personId, Guid? emailId, Guid? addressId, Guid? phoneId, bool isPrimary, int sortOrder)
{
    public Guid Id { get; private set; } = id;
    public Guid PersonId { get; private set; } = personId;
    public Guid? EmailId { get; private set; } = emailId;

    /// <summary>The delivery address, only when the invoice is mailed somewhere other than the Payor's billing address.</summary>
    public Guid? AddressId { get; private set; } = addressId;

    public Guid? PhoneId { get; private set; } = phoneId;

    /// <summary>The addressee ("A/C"); exactly one per Payor.</summary>
    public bool IsPrimary { get; private set; } = isPrimary;

    public int SortOrder { get; private set; } = sortOrder;

    internal void Set(InvoiceContactData data, int order)
    {
        EmailId = data.EmailId;
        AddressId = data.AddressId;
        PhoneId = data.PhoneId;
        IsPrimary = data.Primary;
        SortOrder = order;
    }

    internal void MoveTo(Guid personId) => PersonId = personId;

    internal void Promote() => IsPrimary = true;
}

/// <summary>
/// The terms that apply to one Payor's Invoice (spec §1.2): each override when set, else the arrangement's value, with where
/// it came from ("da regra" / "deste pagador"). The screen shows them; the Pre-bill snapshot stores them resolved (ADR-0055 §1).
/// </summary>
public static class PayorTerms
{
    /// <param name="month">The month whose standard discount the arrangement's value is (the screen: this month; a Pre-bill: its period).</param>
    public static EffectivePayorTerms Resolve(BillingArrangement arrangement, ArrangementPayor payor, DateOnly month) => new(
        Pick(payor.CurrencyOverride, arrangement.Currency),
        Pick(payor.InvoiceLanguageOverride, arrangement.InvoiceLanguage),
        Pick(payor.CoverLetterLanguageOverride, arrangement.CoverLetterLanguage),
        payor.DiscountOverride is { } own
            ? new EffectiveDiscount(own, EffectiveOrigin.Payor)
            : new EffectiveDiscount(arrangement.StandardDiscountIn(month)?.Value, EffectiveOrigin.Arrangement));

    /// <summary>The Payment Terms of this Payor's Invoices (invoices.md §3.5): its own, else the arrangement's; null means the Tenant's default days.</summary>
    public static Effective<PaymentTerms> PaymentTermsOf(BillingArrangement arrangement, ArrangementPayor payor) =>
        Pick(payor.PaymentTermsOverride, arrangement.PaymentTerms);

    /// <summary>
    /// The billing office of this Payor's documents (invoices.md §3.3): its own, else the arrangement's (null when neither has one). SISJURI's
    /// <c>pd_multipayer</c> takes <c>nvl(payor's ORGNCODIG, pré-fatura's)</c> the same way.
    /// </summary>
    public static (Guid? Office, EffectiveOrigin Origin) BillingOfficeOf(BillingArrangement arrangement, ArrangementPayor payor) =>
        payor.BillingOfficeOverrideId is { } own ? (own, EffectiveOrigin.Payor) : (arrangement.BillingOfficeId, EffectiveOrigin.Arrangement);

    private static Effective<T> Pick<T>(T? own, T? arrangement) =>
        own is not null ? new(own, EffectiveOrigin.Payor) : new(arrangement, EffectiveOrigin.Arrangement);
}

/// <summary>Where an effective value comes from.</summary>
[System.Text.Json.Serialization.JsonConverter(typeof(System.Text.Json.Serialization.JsonStringEnumConverter<EffectiveOrigin>))]
public enum EffectiveOrigin
{
    /// <summary>The arrangement's value ("da regra").</summary>
    Arrangement,

    /// <summary>This Payor's own value ("deste pagador").</summary>
    Payor,
}

public sealed record Effective<T>(T? Value, EffectiveOrigin Origin);

public sealed record EffectivePayorTerms(
    Effective<string> Currency, Effective<string> InvoiceLanguage, Effective<string> CoverLetterLanguage, EffectiveDiscount Discount);

/// <summary>A Payor's effective discount (%): its own, or the arrangement's standard discount in force (null when none).</summary>
public sealed record EffectiveDiscount(decimal? Percent, EffectiveOrigin Origin);

/// <summary>
/// One row of an arrangement's Billing Coverage (glossary: Billing Coverage): it bills one kind of item of one Matter from
/// <see cref="FromMonth"/> until <see cref="ToMonth"/> (open-ended when null). Months are stored as their first day. For one
/// Matter, kind and month, at most one row of any arrangement applies (ADR-0045 §2; checked by the application, see
/// BillingArrangementService).
/// </summary>
public sealed class BillingCoverage
{
    private BillingCoverage()
    {
        CreatedBy = "";
    }

    public Guid Id { get; private set; }
    public Guid ArrangementId { get; private set; }
    public Guid MatterId { get; private set; }
    public ItemKind ItemKind { get; private set; }
    public DateOnly FromMonth { get; private set; }
    public DateOnly? ToMonth { get; private set; }

    /// <summary>
    /// Fees rows only: the Matter discount (%), which replaces the arrangement's standard discount for this Matter (spec §1.1, §3;
    /// SISJURI per-Caso <c>DESCPADRAO</c>).
    /// </summary>
    public decimal? MatterDiscountPercent { get; private set; }

    public string CreatedBy { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }

    internal void SetMatterDiscount(decimal? percent) => MatterDiscountPercent = ItemKind == ItemKind.Fees ? percent : null;

    public static BillingCoverage Create(Guid arrangementId, Guid matterId, ItemKind kind, DateOnly from, DateOnly? to, string user, DateTimeOffset now) => new()
    {
        Id = Guid.CreateVersion7(now),
        ArrangementId = arrangementId,
        MatterId = matterId,
        ItemKind = kind,
        FromMonth = Months.Start(from),
        ToMonth = to is { } t ? Months.Start(t) : null,
        CreatedBy = user,
        CreatedAt = now,
    };

    /// <summary>Whether this row bills its kind of item of its Matter in the month of <paramref name="day"/>.</summary>
    public bool Covers(DateOnly day) => FromMonth <= Months.Start(day) && (ToMonth is not { } to || Months.Start(day) <= to);

    /// <summary>Whether this row and the months [from, to] share a month (to null: open-ended).</summary>
    public bool Overlaps(DateOnly from, DateOnly? to) => Months.Overlap(FromMonth, ToMonth, from, to);

    internal void EndAt(DateOnly month) => ToMonth = Months.Start(month);

    internal void Set(DateOnly from, DateOnly? to)
    {
        FromMonth = Months.Start(from);
        ToMonth = to is { } t ? Months.Start(t) : null;
    }
}

/// <summary>Months as their first day (Billing Coverage, Matter Rate Terms: ADR-0045 §2, ADR-0039).</summary>
public static class Months
{
    public static DateOnly Start(DateOnly day) => new(day.Year, day.Month, 1);

    public static DateOnly Previous(DateOnly month) => Start(month).AddMonths(-1);

    /// <summary>Whether [aFrom, aTo] and [bFrom, bTo] share a month; a null end is open-ended.</summary>
    public static bool Overlap(DateOnly aFrom, DateOnly? aTo, DateOnly bFrom, DateOnly? bTo) =>
        Start(aFrom) <= (bTo is { } bt ? Start(bt) : DateOnly.MaxValue) && Start(bFrom) <= (aTo is { } at ? Start(at) : DateOnly.MaxValue);

    /// <summary>yyyy-MM, as the API and history show a month.</summary>
    public static string Text(DateOnly month) => month.ToString("yyyy-MM", System.Globalization.CultureInfo.InvariantCulture);
}

/// <summary>An arrangement's settings as sent (Payors and Coverage apart).</summary>
/// <param name="FixedFee">Null keeps the fixed-fee terms.</param>
/// <param name="InstalmentsNeedApproval">Null keeps the setting.</param>
/// <param name="Discounts">Null keeps the discounts; a list replaces them.</param>
/// <param name="Presentation">Null keeps the presentation settings.</param>
public sealed record ArrangementData(
    string Name, Guid? FeeTypeId, string Currency, string InvoiceLanguage, string? CoverLetterLanguage, string? Narrative, string? Notes,
    FixedFeeTerms? FixedFee = null, bool? InstalmentsNeedApproval = null, IReadOnlyList<DiscountData>? Discounts = null,
    PresentationData? Presentation = null, ExcessTerms? Excess = null, MinimumTerms? Minimum = null, CapTerms? Caps = null, BillingStop? Stopped = null,
    PaymentTermsChange? PaymentTerms = null)
{
    /// <summary>"Data do câmbio"; null keeps what the arrangement has.</summary>
    public ExchangeRateDate? ExchangeRateDate { get; init; }

    /// <summary>The billing office (spec §1); null keeps what the arrangement has (it is never cleared once set).</summary>
    public Guid? BillingOfficeId { get; init; }
}

/// <summary>"Data do câmbio" of an arrangement (docs/specs/prebill-review.md §3.10): the date whose rate the issue will propose.</summary>
[System.Text.Json.Serialization.JsonConverter(typeof(System.Text.Json.Serialization.JsonStringEnumConverter<ExchangeRateDate>))]
public enum ExchangeRateDate
{
    /// <summary>The issue date: the rate of the day before it (the default).</summary>
    IssueDate,

    /// <summary>The Pre-bill's date: the rate the Pre-bill froze.</summary>
    PrebillDate,
}

/// <summary>Payment Terms as sent: null <see cref="ArrangementData.PaymentTerms"/> keeps them; a change with a null value removes them.</summary>
public sealed record PaymentTermsChange(PaymentTerms? Value);

/// <summary>
/// Billing Stopped per Item Kind (glossary; spec billing-arrangements.md §4.4): each kind's reason, null when it is billed. Reasons are
/// trimmed and at most <see cref="ReasonMaxLength"/> characters.
/// </summary>
public sealed record BillingStop(string? Fees = null, string? Services = null, string? Expenses = null, string? SuccessFees = null)
{
    public const int ReasonMaxLength = 200;

    public bool Any => Fees is not null || Services is not null || Expenses is not null || SuccessFees is not null;

    public string? For(ItemKind kind) => kind switch
    {
        ItemKind.Fees => Fees,
        ItemKind.Services => Services,
        ItemKind.Expenses => Expenses,
        _ => SuccessFees,
    };

    internal static string? Clean(string? reason) => string.IsNullOrWhiteSpace(reason) ? null : reason.Trim();
}

/// <summary>
/// A Payor as sent: <see cref="AddressId"/> null means the Person's main address. <see cref="Overrides"/> and
/// <see cref="Contacts"/> null keep what the Payor has (a new Payor: no overrides, itself as primary Invoice Contact).
/// </summary>
public sealed record PayorData(
    Guid PersonId, Guid? AddressId, decimal Share, string? PoNumber = null, PayorOverrides? Overrides = null, IReadOnlyList<InvoiceContactData>? Contacts = null);

/// <summary>A Payor's own values (spec §1.2): null means the arrangement's.</summary>
/// <param name="BillingOfficeId">The Payor's own billing office (invoices.md §3.3); null: the arrangement's.</param>
public sealed record PayorOverrides(
    string? Currency = null, string? InvoiceLanguage = null, string? CoverLetterLanguage = null, decimal? Discount = null, PaymentTerms? PaymentTerms = null,
    Guid? BillingOfficeId = null);

/// <summary>An Invoice Contact as sent: blank e-mail or phone means the Person's main one; blank address, the Payor's billing address.</summary>
public sealed record InvoiceContactData(Guid PersonId, Guid? EmailId = null, Guid? AddressId = null, Guid? PhoneId = null, bool Primary = false);

/// <summary>Whether an arrangement can bill (spec §2 rule 7). Declared in the order the list's tabs show them.</summary>
[System.Text.Json.Serialization.JsonConverter(typeof(System.Text.Json.Serialization.JsonStringEnumConverter<ArrangementStatus>))]
public enum ArrangementStatus
{
    Ready,
    Incomplete,
    Inactive,
}

/// <summary>What happened to an arrangement, for its history (spec §2 rule 11).</summary>
[System.Text.Json.Serialization.JsonConverter(typeof(System.Text.Json.Serialization.JsonStringEnumConverter<ArrangementChangeKind>))]
public enum ArrangementChangeKind
{
    Created,
    Updated,
    CoverageChanged,
    CoverageMovedIn,
    CoverageMovedOut,
    Deactivated,
    Activated,
    PayorsMerged,
    InstalmentsGenerated,
    InstalmentAdded,
    InstalmentChanged,
    InstalmentApproved,
    InstalmentUnapproved,
    InstalmentDeleted,
    MinimumPeriodsConfirmed,
}

/// <summary>
/// One change to a Billing Arrangement: who, when, the reason when asked, and the values before and after, in words
/// ("Moeda: BRL → USD"). Append-only.
/// </summary>
public sealed class ArrangementChange
{
    private ArrangementChange()
    {
        ChangedBy = "";
    }

    public Guid Id { get; private set; }
    public Guid ArrangementId { get; private set; }
    public ArrangementChangeKind Kind { get; private set; }
    public string? Reason { get; private set; }

    /// <summary>Field changes, one per line, as <c>field: before → after</c> with field keys the screen translates.</summary>
    public string? Detail { get; private set; }

    public string ChangedBy { get; private set; }
    public DateTimeOffset ChangedAt { get; private set; }

    public static ArrangementChange Record(Guid arrangementId, ArrangementChangeKind kind, string? reason, string? detail, string user, DateTimeOffset now) => new()
    {
        Id = Guid.CreateVersion7(now),
        ArrangementId = arrangementId,
        Kind = kind,
        Reason = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim(),
        Detail = string.IsNullOrWhiteSpace(detail) ? null : detail.Length > BillingArrangement.TextMaxLength ? detail[..BillingArrangement.TextMaxLength] : detail,
        ChangedBy = user,
        ChangedAt = now,
    };
}
