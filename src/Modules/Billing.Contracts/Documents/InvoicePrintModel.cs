namespace LegalDesk.Modules.Billing.Contracts.Documents;

/// <summary>
/// The Invoice Print Model, version 1 (docs/specs/invoices.md §3.8.2): the only data an Invoice Template reads to print an Invoice or a
/// Draft Invoice. Built by Billing from the Issuance and the addressee frozen at issue; every amount is already computed and rounded by the
/// platform's one money function (ADR-0055), so a template formats and never sums or rounds. Adding an optional member keeps version 1;
/// removing, renaming or changing a member's meaning is version 2 (§3.8.2 "Versioning").
/// </summary>
public sealed record InvoicePrintModel(
    PrintMeta Meta,
    PrintDocument Document,
    PrintIssuer Issuer,
    PrintAddressee Addressee,
    PrintClient Client,
    PrintArrangement Arrangement,
    IReadOnlyList<PrintMatter> Matters,
    IReadOnlyList<PrintDiscount> Discounts,
    PrintTotals Totals,
    IReadOnlyList<PrintExchangeRate> ExchangeRates,
    PrintPayment Payment,
    PrintTexts Texts,
    IReadOnlyList<PrintWithholding> Withholdings,
    PrintTimeDetailReference? TimeDetailReference)
{
    /// <summary>The version this record describes.</summary>
    public const int SchemaVersion = 1;
}

/// <param name="SchemaVersion">The Print Model version (1).</param>
/// <param name="Language">The invoice language: <c>pt-BR</c>, <c>en</c> or <c>es</c>.</param>
/// <param name="Part">The part being printed: <c>letter</c> (carta de cobrança), <c>report</c> (relatório da fatura) or <c>time-detail</c>. One model serves both kinds; each template reads what it needs.</param>
/// <param name="Watermark">Empty, or the word printed across each page (<c>MINUTA</c>, <c>PRÉVIA</c>), already in the invoice language.</param>
public sealed record PrintMeta(int SchemaVersion, string Language, string Part, string Watermark, DateTimeOffset GeneratedAt);

/// <param name="Kind"><c>invoice</c> or <c>draft-invoice</c>.</param>
/// <param name="DisplayNumber">The prefix and number as printed.</param>
/// <param name="ReplacesDisplayNumber">The Invoice this one replaces (a Reissue); empty otherwise.</param>
/// <param name="ApprovalDue">A Draft Invoice's approval deadline, when the arrangement has one.</param>
public sealed record PrintDocument(
    string Kind, long Number, string Prefix, string DisplayNumber, DateOnly IssueDate, DateOnly DueDate, string Currency, long PrebillNumber,
    string ReplacesDisplayNumber, DateOnly? ApprovalDue);

/// <summary>The billing office. Legal name, CNPJ, address and phone stay empty until the Office holds them (§7 O10).</summary>
public sealed record PrintIssuer(
    string OfficeCode, string OfficeName, string MunicipalityCode, string State, string CountryCode, string LegalName, string TaxId, string AddressLabel, string Phone);

/// <summary>The Payor and its primary Invoice Contact as frozen at issue (§3.2).</summary>
/// <param name="TaxId">The Payor's CPF or CNPJ in full: it is the Payor's own document.</param>
/// <param name="AddressLabel">The Payor's billing address on one line, as Legal formats it.</param>
/// <param name="AttentionOf">The primary Invoice Contact's name (<i>A/C</i>); empty when there is none.</param>
public sealed record PrintAddressee(string Name, string TaxId, string AddressLabel, string AttentionOf, string AttentionOfEmail, string PoNumber);

public sealed record PrintClient(string Code, string Name);

/// <param name="Presentation"><c>each-matter</c> or <c>as-one-matter</c>.</param>
public sealed record PrintArrangement(string Code, string Name, string Presentation);

/// <summary>One Matter of this Payor, with this Payor's share of its amounts (the Issuance).</summary>
public sealed record PrintMatter(int Position, string Code, string Title, string ItemKind, decimal Gross, decimal Discounts, decimal Net);

/// <summary>One discount line of this Payor, in print order.</summary>
public sealed record PrintDiscount(int MatterPosition, int Position, string Label, decimal? Percent, decimal Base, decimal Amount);

/// <summary>The totals; the Payor-currency members are set only when the Payor pays in another currency.</summary>
public sealed record PrintTotals(decimal Gross, decimal Discounts, decimal Net, string PayorCurrency, decimal? PayorRate, decimal? NetPayorCurrency);

public sealed record PrintExchangeRate(string FromCurrency, string ToCurrency, decimal Rate, DateOnly RateDate, string Source, string Bulletin);

/// <summary>Payment method and bank account: empty in version 1 until the arrangement holds them (§3.8.2).</summary>
public sealed record PrintPayment(string Method, string BankAccount);

/// <summary>Texts printed on the Invoice: the arrangement's invoice narrative, when the Pre-bill's snapshot keeps it.</summary>
public sealed record PrintTexts(string Narrative);

/// <summary>The reserved "Retenções" block: always empty in version 1 (filled by the tax Spec, M6).</summary>
public sealed record PrintWithholding(string Code, string Label, decimal Base, decimal Rate, decimal Amount);

/// <summary>The reference to the Pre-bill's complete time detail (§3.8.1): its line count, volumes and the sentence in the invoice language.</summary>
public sealed record PrintTimeDetailReference(long PrebillNumber, int LineCount, int VolumeCount, string Sentence);
