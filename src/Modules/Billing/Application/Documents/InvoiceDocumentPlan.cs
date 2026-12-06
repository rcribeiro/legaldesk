using System.Text.Json.Nodes;
using LegalDesk.Modules.Billing.Contracts.Documents;
using LegalDesk.Modules.Billing.Domain;

namespace LegalDesk.Modules.Billing.Application.Documents;

/// <summary>How a document's letter and report are delivered (docs/specs/invoices.md §3.8.1): in one file, or one file each.</summary>
public enum DocumentDelivery
{
    Combined,
    Separate,
}

/// <summary>The templates a document is printed with, one per kind (§3.8.1, §3.8.3 "Choice"); null for a kind the document doesn't print.</summary>
public sealed record DocumentTemplates(string? Letter, string Report, DocumentDelivery Delivery);

/// <summary>
/// Which files a Draft Invoice or Invoice gets, and in which languages (docs/specs/invoices.md §3.8.1 "Two document kinds", §3.8.4 "Rows
/// first"): the letter in the Payor's cover-letter language, the report in its invoice language, in one combined file or one file each.
/// Pure; the Issuance commit and the regenerate write what it returns.
/// </summary>
public static class InvoiceDocumentPlan
{
    public const string DefaultLanguage = "pt-BR";

    /// <summary>
    /// The built-in templates (§3.8.3 "Built-in templates") until Tenant templates and their choice arrive (plan step 5c): the letter
    /// *Carta de cobrança* and the report *Horas detalhadas*, combined.
    /// </summary>
    public static readonly DocumentTemplates BuiltIn = new(BuiltInTemplates.Letter, BuiltInTemplates.DetailedReport, DocumentDelivery.Combined);

    public static IReadOnlyList<InvoiceDocument> Files(
        Guid owner, SeriesDocument ownerKind, string addressee, DocumentTemplates templates, int documentVersion, DateOnly issueDate, string user, DateTimeOffset now)
    {
        var (invoiceLanguage, letterLanguage) = Languages(addressee);
        var report = new DocumentSection(InvoiceDocumentPart.Report, templates.Report, null, invoiceLanguage);
        if (templates.Letter is not { } letterTemplate)
        {
            return [Queue(InvoiceDocumentPart.Report, invoiceLanguage, [report])];
        }

        var letter = new DocumentSection(InvoiceDocumentPart.Letter, letterTemplate, null, letterLanguage);
        return templates.Delivery == DocumentDelivery.Combined
            ? [Queue(InvoiceDocumentPart.Combined, invoiceLanguage, [letter, report])]
            : [Queue(InvoiceDocumentPart.Letter, letterLanguage, [letter]), Queue(InvoiceDocumentPart.Report, invoiceLanguage, [report])];

        InvoiceDocument Queue(InvoiceDocumentPart part, string language, IReadOnlyList<DocumentSection> sections) =>
            InvoiceDocument.Queue(owner, ownerKind, part, language, documentVersion, sections, InvoicePrintModel.SchemaVersion, issueDate, user, now);
    }

    /// <summary>
    /// The Payor's effective invoice and cover-letter languages as frozen in the addressee (its snapshot's <c>overrides</c>, §3.2); the
    /// cover letter falls back to the invoice language, which falls back to <see cref="DefaultLanguage"/>. Only the platform's languages.
    /// </summary>
    public static (string Invoice, string Letter) Languages(string addressee)
    {
        JsonNode? root;
        try
        {
            root = JsonNode.Parse(addressee);
        }
        catch (System.Text.Json.JsonException)
        {
            root = null;
        }

        var overrides = root?["payor"]?["overrides"];
        var invoice = Known(overrides?["invoiceLanguage"]?["language"]) ?? DefaultLanguage;
        var letter = Known(overrides?["coverLetterLanguage"]?["language"]) ?? invoice;
        return (invoice, letter);
    }

    private static string? Known(JsonNode? node) =>
        node is JsonValue v && v.TryGetValue<string>(out var text) && BillingArrangement.Languages.Contains(text) ? text : null;
}

/// <summary>The codes of the platform's built-in templates (§3.8.3); Tenant templates have their own codes.</summary>
public static class BuiltInTemplates
{
    public const string Letter = "builtin.carta-de-cobranca";
    public const string DetailedReport = "builtin.horas-detalhadas";
}
