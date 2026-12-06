using System.Globalization;
using System.Text.Json.Nodes;
using LegalDesk.Modules.Billing.Contracts.Documents;
using LegalDesk.Modules.Billing.Domain;
using LegalDesk.Modules.Billing.Infrastructure;
using LegalDesk.Modules.Legal.Contracts;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Modules.Billing.Application.Documents;

/// <summary>
/// Builds the Invoice Print Model v1 of a document file (docs/specs/invoices.md §3.8.2), one model per section, in the worker: from the
/// Draft Invoice or Invoice row (its frozen addressee and issuer), its Issuance's amounts, discounts and rates for this Payor, the
/// arrangement's code, name and presentation, the Matters' codes and titles and the Client. Seven statements whatever the size
/// (budget <c>invoice-document.model</c>); amounts come only from rows written at issue, so a regenerated file prints the same numbers.
/// </summary>
internal sealed class InvoicePrintModelBuilder(BillingDbContext db, IMatterDirectory matters, IClientDirectory clients, BillingClock clock)
{
    /// <summary>The models of <paramref name="document"/>'s sections, in order; null when its owner is gone (never expected).</summary>
    public async Task<IReadOnlyList<DocumentRenderSection>?> BuildAsync(InvoiceDocument document, CancellationToken ct)
    {
        var owner = await OwnerAsync(document, ct);
        if (owner is null)
        {
            return null;
        }

        var amounts = await db.IssuanceAmounts.AsNoTracking()
            .Where(a => a.IssuanceId == owner.IssuanceId && a.PayorPosition == owner.PayorPosition)
            .OrderBy(a => a.MatterPosition).ThenBy(a => a.ItemKind)
            .Select(a => new { a.MatterId, a.MatterPosition, a.ItemKind, a.Gross, a.Discounts, a.Net })
            .ToListAsync(ct);
        var discounts = await db.IssuanceDiscounts.AsNoTracking()
            .Where(d => d.IssuanceId == owner.IssuanceId && d.PayorPosition == owner.PayorPosition)
            .OrderBy(d => d.MatterPosition).ThenBy(d => d.Position)
            .Select(d => new PrintDiscount(d.MatterPosition, d.Position, d.Label, d.Percent, d.Base, d.Amount))
            .ToListAsync(ct);
        var rates = await db.IssuanceExchangeRates.AsNoTracking()
            .Where(r => r.IssuanceId == owner.IssuanceId)
            .OrderBy(r => r.FromCurrency).ThenBy(r => r.ToCurrency)
            .Select(r => new PrintExchangeRate(r.FromCurrency, r.ToCurrency, r.Rate, r.RateDate, r.Source, r.Bulletin ?? ""))
            .ToListAsync(ct);
        var arrangement = await db.Arrangements.AsNoTracking().Where(a => a.Id == owner.ArrangementId)
            .Select(a => new { a.Code, a.Name, a.Presentation }).FirstOrDefaultAsync(ct);
        var names = amounts.Count == 0 ? new Dictionary<Guid, MatterSummary>() : await matters.GetAsync(amounts.Select(a => a.MatterId).Distinct().ToList(), ct);
        var client = (await clients.GetAsync([owner.ClientId], ct)).GetValueOrDefault(owner.ClientId);

        var printed = new PrintDocument(
            owner.Kind == SeriesDocument.Invoice ? "invoice" : "draft-invoice", owner.Number, owner.Prefix ?? "", DisplayNumber(owner.Prefix, owner.Number),
            owner.IssueDate, owner.DueDate, owner.Currency, owner.PrebillNumber, "", owner.ApprovalDue);
        var addressee = Addressee(owner.Addressee);
        var issuer = Issuer(owner.Issuer);
        var printedMatters = amounts.Select(a => new PrintMatter(a.MatterPosition, names.GetValueOrDefault(a.MatterId)?.Code ?? "",
            names.GetValueOrDefault(a.MatterId)?.Title ?? "", a.ItemKind, a.Gross, a.Discounts, a.Net)).ToList();
        var totals = owner.PayorCurrency is { } payorCurrency && payorCurrency != owner.Currency
            ? new PrintTotals(owner.Gross, owner.Discounts, owner.Net, payorCurrency, owner.PayorRate, owner.NetPayorCurrency)
            : new PrintTotals(owner.Gross, owner.Discounts, owner.Net, "", null, null);
        var presentation = arrangement?.Presentation == InvoicePresentation.AsOneMatter ? "as-one-matter" : "each-matter";
        var now = clock.Now;

        return document.SectionList().Select(section => new DocumentRenderSection(
            new InvoicePrintModel(
                new PrintMeta(InvoicePrintModel.SchemaVersion, section.Language, InvoiceDocument.PartCode(section.Part),
                    owner.Kind == SeriesDocument.Draft ? DraftWatermark(section.Language) : "", now),
                printed, issuer, addressee,
                new PrintClient(client?.Code ?? "", client?.Name ?? ""),
                new PrintArrangement(arrangement?.Code ?? "", arrangement?.Name ?? "", presentation),
                printedMatters, discounts, totals, rates,
                new PrintPayment("", ""), new PrintTexts(""), [], null),
            section.TemplateCode, section.TemplateVersion)).ToList();
    }

    /// <summary>The word across each page of a Draft Invoice (§3.8.1), in the section's language.</summary>
    public static string DraftWatermark(string language) => language switch
    {
        "en" => "DRAFT",
        "es" => "BORRADOR",
        _ => "MINUTA",
    };

    public static string DisplayNumber(string? prefix, long number) => (prefix ?? "") + number.ToString(CultureInfo.InvariantCulture);

    private sealed record Owner(
        SeriesDocument Kind, Guid IssuanceId, int PayorPosition, long Number, string? Prefix, DateOnly IssueDate, DateOnly DueDate, DateOnly? ApprovalDue,
        string Currency, long PrebillNumber, Guid ArrangementId, Guid ClientId, decimal Gross, decimal Discounts, decimal Net, string? PayorCurrency,
        decimal? PayorRate, decimal? NetPayorCurrency, string Addressee, string? Issuer);

    private async Task<Owner?> OwnerAsync(InvoiceDocument document, CancellationToken ct) => document.OwnerKind == SeriesDocument.Invoice
        ? await db.Invoices.AsNoTracking().Where(i => i.Id == document.OwnerId)
            .Select(i => new Owner(SeriesDocument.Invoice, i.IssuanceId, i.PayorPosition, i.Number, i.Prefix, i.IssueDate, i.DueDate, null, i.Currency,
                i.PrebillNumber, i.ArrangementId, i.ClientId, i.Gross, i.Discounts, i.Net, i.PayorCurrency, i.PayorRate, i.NetPayorCurrency, i.Addressee, i.Issuer))
            .FirstOrDefaultAsync(ct)
        : await db.DraftInvoices.AsNoTracking().Where(d => d.Id == document.OwnerId)
            .Select(d => new Owner(SeriesDocument.Draft, d.IssuanceId, d.PayorPosition, d.Number, d.Prefix, d.IssueDate, d.DueDate, d.ApprovalDue, d.Currency,
                d.PrebillNumber, d.ArrangementId, d.ClientId, d.Gross, d.Discounts, d.Net, d.PayorCurrency, d.PayorRate, d.NetPayorCurrency, d.Addressee, d.Issuer))
            .FirstOrDefaultAsync(ct);

    /// <summary>The addressee frozen at issue (§3.2): the Payor's name and tax ID, its address, its primary Invoice Contact and PO number.</summary>
    internal static PrintAddressee Addressee(string json)
    {
        var root = Parse(json);
        var payor = root?["payor"];
        var primary = (payor?["invoiceContacts"] as JsonArray)?.FirstOrDefault(c => Bool(c?["primary"]))?["personId"] is { } p ? Text(p) : null;
        var contact = (root?["contacts"] as JsonArray)?.FirstOrDefault(c => primary is not null && Text(c?["personId"]) == primary);
        return new PrintAddressee(
            Text(root?["person"]?["name"]) ?? "", Text(root?["person"]?["taxId"]) ?? "", Text(root?["address"]?["label"]) ?? "",
            Text(contact?["name"]) ?? "", Text(contact?["email"]) ?? "", Text(payor?["poNumber"]) ?? "");
    }

    /// <summary>The issuer frozen at issue (§3.8.2): legal name, CNPJ, address and phone stay empty until the Office holds them (§7 O10).</summary>
    internal static PrintIssuer Issuer(string? json)
    {
        var root = json is null ? null : Parse(json);
        return new PrintIssuer(Text(root?["code"]) ?? "", Text(root?["name"]) ?? "", Text(root?["municipalityCode"]) ?? "", Text(root?["uf"]) ?? "",
            Text(root?["countryCode"]) ?? "", "", "", "", "");
    }

    /// <summary>The issuer JSON frozen on a Draft Invoice or Invoice in the issue's commit.</summary>
    internal static string IssuerJson(OfficeLocation? office, Guid officeId) => new JsonObject
    {
        ["officeId"] = officeId,
        ["code"] = office?.Code,
        ["name"] = office?.Name,
        ["municipalityCode"] = office?.MunicipalityCode,
        ["uf"] = office?.Uf,
        ["countryCode"] = office?.CountryCode,
    }.ToJsonString();

    private static JsonNode? Parse(string json)
    {
        try
        {
            return JsonNode.Parse(json);
        }
        catch (System.Text.Json.JsonException)
        {
            return null;
        }
    }

    private static string? Text(JsonNode? node) => node is JsonValue v && v.TryGetValue<string>(out var s) ? s : node is JsonValue g ? g.ToString() : null;

    private static bool Bool(JsonNode? node) => node is JsonValue v && v.TryGetValue<bool>(out var b) && b;
}
