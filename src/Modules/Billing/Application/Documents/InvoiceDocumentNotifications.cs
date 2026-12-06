using LegalDesk.Platform.Notifications.Contracts;

namespace LegalDesk.Modules.Billing.Application.Documents;

/// <summary>
/// The notification kind <c>invoices.document-failed</c> (docs/specs/invoices.md §3.8.4 "Failure"): a Draft Invoice's or Invoice's PDF
/// could not be generated after its retries. To whoever issued or regenerated it, in the app and by e-mail; it names the document's number
/// and links to its page, where <i>Gerar documento de novo</i> tries again.
/// </summary>
internal static class InvoiceDocumentNotifications
{
    public static readonly NotificationKind Failed = new(InvoiceDocumentJob.FailedKind, EmailByDefault: true, Email);

    private static EmailText Email(string locale, IReadOnlyDictionary<string, string> values)
    {
        var number = values.GetValueOrDefault("number") ?? "";
        var draft = values.GetValueOrDefault("document") == "draft-invoice";
        return locale switch
        {
            "en" => new($"The PDF of {(draft ? "draft invoice" : "invoice")} {number} was not generated",
                $"LegalDesk could not generate the PDF of {(draft ? "draft invoice" : "invoice")} {number}. Open it in LegalDesk and choose \"Generate document again\"."),
            "es" => new($"No se generó el PDF de {(draft ? "el borrador de factura" : "la factura")} {number}",
                $"LegalDesk no pudo generar el PDF de {(draft ? "el borrador de factura" : "la factura")} {number}. Ábrelo en LegalDesk y elige \"Generar el documento de nuevo\"."),
            _ => new($"O PDF {(draft ? "da minuta" : "da fatura")} {number} não foi gerado",
                $"O LegalDesk não conseguiu gerar o PDF {(draft ? "da minuta" : "da fatura")} {number}. Abra-a no LegalDesk e escolha \"Gerar documento de novo\"."),
        };
    }
}
