using LegalDesk.Platform.Tenancy.Contracts;

namespace LegalDesk.Modules.Billing.Domain;

/// <summary>Where an Invoice stands (invoices.md §3.1).</summary>
[System.Text.Json.Serialization.JsonConverter(typeof(System.Text.Json.Serialization.JsonStringEnumConverter<InvoiceState>))]
public enum InvoiceState
{
    /// <summary><i>Emitida</i>: issued with its number; amounts never change again.</summary>
    Issued,

    /// <summary><i>Cancelada</i>: its number, amounts and data are kept for good (plan step 7).</summary>
    Canceled,
}

/// <summary>How a <i>Cancelada</i> Invoice was cancelled (invoices.md §3.7.5).</summary>
[System.Text.Json.Serialization.JsonConverter(typeof(System.Text.Json.Serialization.JsonStringEnumConverter<InvoiceCancelWay>))]
public enum InvoiceCancelWay
{
    /// <summary><i>Reemitir</i>: replaced by a new Invoice with the same amounts (§3.7.1).</summary>
    Reissued,

    /// <summary><i>Cancelar e corrigir</i>: its Pre-bill went back to <i>Em ajuste</i> (§3.7.2).</summary>
    Corrected,

    /// <summary><i>Cancelar e liberar lançamentos</i>: its Pre-bill was cancelled and its items released (§3.7.3).</summary>
    Released,
}

/// <summary>
/// An Invoice (<i>Fatura</i>, glossary; invoices.md §3.1): one Payor's share of a Pre-bill, numbered in its billing office's Invoice
/// Numbering Series (the Series Kind chosen by <see cref="InvoiceSeries.Choose"/>), with its dates and the Payor's data frozen at issue.
/// Never deleted: a cancelled one keeps its number and amounts (SISJURI <c>RCR.FATURA</c> with <c>SITUACAO = 'C'</c>).
/// </summary>
public sealed class Invoice : IVersioned
{
    public const int TextMaxLength = 2000;

    /// <summary>The unique index of one live Invoice per Pre-bill and Payor (invoices.md §8, plan step 4d), named alike on both databases.</summary>
    public const string LiveIndex = "UX_INVOICE_LIVE_PAYOR";

    private Invoice()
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
    public SeriesKind SeriesKind { get; private set; }
    public long Number { get; private set; }

    /// <summary>The series' display prefix when it was issued (printed, never part of the number's uniqueness).</summary>
    public string? Prefix { get; private set; }

    public Guid PayorId { get; private set; }
    public int PayorPosition { get; private set; }
    public Guid PersonId { get; private set; }

    /// <summary>The Payor's name at issue, for the list and search without reading the addressee.</summary>
    public string? PayorName { get; private set; }

    public Guid? BillingAttorneyId { get; private set; }
    public InvoiceState State { get; private set; }
    public DateOnly IssueDate { get; private set; }
    public DateOnly DueDate { get; private set; }

    /// <summary>The Pre-bill's currency: the amounts below are in it.</summary>
    public string Currency { get; private set; }

    public decimal Gross { get; private set; }
    public decimal Discounts { get; private set; }
    public decimal Net { get; private set; }

    /// <summary>The Payor's own currency when it is not <see cref="Currency"/>, its frozen rate and the net in it (billing-methods-m3b.md §3.4).</summary>
    public string? PayorCurrency { get; private set; }

    public decimal? PayorRate { get; private set; }
    public decimal? NetPayorCurrency { get; private set; }

    /// <summary>The Payor's data frozen at issue (JSON, ≤ 10 KB, invoices.md §3.2): never read from the Person again.</summary>
    public string Addressee { get; private set; }

    /// <summary>A migrated Invoice's legacy key (the invoice history Pre-load, plan step 9); null for one the platform issued.</summary>
    public string? LegacyKey { get; private set; }

    public string? CanceledBy { get; private set; }
    public DateTimeOffset? CanceledAt { get; private set; }
    public string? CancelReason { get; private set; }

    /// <summary>How it was cancelled; null while <i>Emitida</i>.</summary>
    public InvoiceCancelWay? CancelWay { get; private set; }

    /// <summary>
    /// The Invoice this one replaces (<i>Substitui a fatura N</i>, invoices.md §3.7.5): the one <i>Reemitir</i> cancelled (same Issuance), or
    /// the Payor's Invoice <i>Cancelar e corrigir</i> cancelled before this Pre-bill was issued again (an earlier Issuance).
    /// </summary>
    public Guid? ReplacesId { get; private set; }
    public string CreatedBy { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public int Version { get; private set; }

    void IVersioned.IncrementVersion() => Version++;

    /// <summary><i>Emitida</i> → <i>Cancelada</i> (invoices.md §3.7.5); the number, amounts and data stay.</summary>
    internal void Cancel(InvoiceCancelWay way, string reason, string user, DateTimeOffset now)
    {
        if (State != InvoiceState.Issued)
        {
            throw new InvalidOperationException($"Invoice {Number} is {State}; only an issued Invoice is cancelled.");
        }

        State = InvoiceState.Canceled;
        CancelWay = way;
        CancelReason = reason;
        CanceledBy = user;
        CanceledAt = now;
    }

    /// <summary>Issued again after <i>Cancelar e corrigir</i>: this Invoice replaces the Payor's cancelled one (set in the issue commit).</summary>
    internal void Replaces(Guid invoiceId) => ReplacesId = invoiceId;

    /// <summary>
    /// <i>Reemitir</i> (invoices.md §3.7.1, §3.7.5): a new Invoice of the same Issuance, Payor position, office and amounts as
    /// <paramref name="old"/>, with a new number and dates and the Payor's current data. The caller cancels <paramref name="old"/>.
    /// </summary>
    internal static Invoice Reissue(Invoice old, long number, string? prefix, Guid seriesId, SeriesKind kind, DateOnly issueDate, DateOnly dueDate,
        string? payorName, string addressee, string user, DateTimeOffset now) => new()
        {
            Id = Guid.CreateVersion7(now),
            IssuanceId = old.IssuanceId,
            PrebillId = old.PrebillId,
            PrebillNumber = old.PrebillNumber,
            ArrangementId = old.ArrangementId,
            ClientId = old.ClientId,
            OfficeId = old.OfficeId,
            SeriesId = seriesId,
            SeriesKind = kind,
            Number = number,
            Prefix = prefix,
            PayorId = old.PayorId,
            PayorPosition = old.PayorPosition,
            PersonId = old.PersonId,
            PayorName = payorName is { Length: > 300 } name ? name[..300] : payorName,
            BillingAttorneyId = old.BillingAttorneyId,
            State = InvoiceState.Issued,
            IssueDate = issueDate,
            DueDate = dueDate,
            Currency = old.Currency,
            Gross = old.Gross,
            Discounts = old.Discounts,
            Net = old.Net,
            PayorCurrency = old.PayorCurrency,
            PayorRate = old.PayorRate,
            NetPayorCurrency = old.NetPayorCurrency,
            Addressee = addressee,
            ReplacesId = old.Id,
            CreatedBy = user,
            CreatedAt = now,
            Version = 1,
        };

    internal static Invoice Issue(DraftInvoiceData d, long number, string? prefix, Guid seriesId, SeriesKind kind, string user, DateTimeOffset now) => new()
    {
        Id = Guid.CreateVersion7(now),
        IssuanceId = d.IssuanceId,
        PrebillId = d.PrebillId,
        PrebillNumber = d.PrebillNumber,
        ArrangementId = d.ArrangementId,
        ClientId = d.ClientId,
        OfficeId = d.OfficeId,
        SeriesId = seriesId,
        SeriesKind = kind,
        Number = number,
        Prefix = prefix,
        PayorId = d.PayorId,
        PayorPosition = d.PayorPosition,
        PersonId = d.PersonId,
        PayorName = d.PayorName is { Length: > 300 } name ? name[..300] : d.PayorName,
        BillingAttorneyId = d.BillingAttorneyId,
        State = InvoiceState.Issued,
        IssueDate = d.IssueDate,
        DueDate = d.DueDate,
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
}
