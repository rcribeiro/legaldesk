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

    /// <summary>
    /// The billing office as printed, frozen in the issue's commit (invoices.md §3.8.2 <c>Issuer</c>): JSON with the office's id, code,
    /// name, municipality, state and country. Null for documents issued before plan step 5a, whose documents read the office as it is.
    /// </summary>
    public string? Issuer { get; private set; }

    /// <summary>Freezes the issuer in the issue's commit; never changed afterwards.</summary>
    internal void FreezeIssuer(string issuer) => Issuer ??= issuer;

    /// <summary>A migrated Invoice's legacy key (the invoice history Pre-load, plan step 9); null for one the platform issued.</summary>
    public string? LegacyKey { get; private set; }

    public string? CanceledBy { get; private set; }
    public DateTimeOffset? CanceledAt { get; private set; }
    public string? CancelReason { get; private set; }
    public string CreatedBy { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public int Version { get; private set; }

    void IVersioned.IncrementVersion() => Version++;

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
