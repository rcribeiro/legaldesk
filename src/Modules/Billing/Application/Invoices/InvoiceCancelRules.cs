using System.Text.Json.Nodes;
using LegalDesk.Modules.Billing.Domain;
using LegalDesk.Modules.Billing.Infrastructure;
using LegalDesk.Modules.Legal.Contracts;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Modules.Billing.Application.Invoices;

/// <summary>
/// The Payor data a <i>Reemitir</i> refreshes (invoices.md §3.7.5 (iii), owner decision B1 (b), 5 Dec): every field
/// that does not decide amounts or labels is taken as it is now (address, PO number, Invoice Contacts, the Person's name and tax ID, the
/// payment terms used, the texts typed in the dialog); what decides amounts, series or wording stays as issued (the payor overrides:
/// currency, invoice and cover-letter languages, discount, billing office). Template, bank account and payment method join the refreshed
/// fields when they exist on the Invoice (steps 5 and M7).
/// </summary>
internal static class ReissueAddressee
{
    /// <summary>The new Invoice's <c>addressee</c>, from the issued one; the §3.2 size guard drops the contacts first.</summary>
    public static string Build(
        string issued, ArrangementPayor payor, IReadOnlyList<InvoiceContact> contacts, PersonSummary person, PersonAddressSummary address,
        IReadOnlyDictionary<Guid, PersonSummary> found, PayorDue rule, string origin, string? texts)
    {
        var addressee = JsonNode.Parse(issued) as JsonObject ?? [];
        var snapshotPayor = (addressee["payor"] as JsonObject)?.DeepClone() as JsonObject ?? [];
        snapshotPayor["addressId"] = payor.AddressId;
        snapshotPayor["poNumber"] = payor.PoNumber;
        snapshotPayor["invoiceContacts"] = new JsonArray([.. contacts.Select(c => (JsonNode)new JsonObject
        {
            ["contactId"] = c.Id,
            ["primary"] = c.IsPrimary,
            ["personId"] = c.PersonId,
        })]);
        addressee["payor"] = snapshotPayor;
        addressee["person"] = new JsonObject { ["id"] = person.Id, ["kind"] = person.Kind, ["name"] = person.Name, ["taxId"] = person.TaxId };
        addressee["address"] = new JsonObject { ["id"] = address.Id, ["label"] = address.Label };
        addressee["contacts"] = new JsonArray([.. contacts.OrderByDescending(c => c.IsPrimary).Take(20).Select(c => (JsonNode)new JsonObject
        {
            ["personId"] = c.PersonId,
            ["name"] = found.GetValueOrDefault(c.PersonId)?.Name,
            ["email"] = found.GetValueOrDefault(c.PersonId)?.Email,
        })]);
        addressee["paymentTerms"] = new JsonObject
        {
            ["origin"] = origin,
            ["summary"] = PaymentTermsCodec.Summary(rule.Terms),
            ["defaultDays"] = rule.DefaultDays,
        };
        if (texts is not null)
        {
            // The invoice texts typed in the dialog (§3.7.1): printed instead of the Pre-bill's (step 5's document reads this first).
            addressee["texts"] = texts;
        }

        var json = addressee.ToJsonString();
        if (json.Length > DraftInvoice.AddresseeMaxLength)
        {
            addressee.Remove("contacts");
            json = addressee.ToJsonString();
        }

        return json;
    }
}

/// <summary>
/// <c>carried-balance-used</c> (invoices.md §3.7.5 (vii), owner decision B4 (c), 5 Dec): a cancel is refused only when giving back this
/// Pre-bill's net <c>Carry</c> would make its arrangement's Carried Balance negative, counting issued Pre-bills only, i.e. later issued
/// Pre-bills already drew what it carried. SISJURI warns on the same case (<c>OperacaoFaturaDetalheFA.pas:171-201</c>, later invoices not cancelled). It
/// names the later Pre-bills still drawing: <i>later</i> is the Pre-bill number, taken from a database counter at generation under the
/// arrangement's lock (level 1), which is the order their Carry and Draw rows were written in, never the application's clock; only
/// <i>Faturada</i> ones count, as SISJURI counts issued invoices. Read under level 1.
/// </summary>
internal static class CarriedBalanceRule
{
    /// <summary>At most this many later Pre-bills are named; the rest are counted.</summary>
    public const int NamedMax = 20;

    /// <summary>Whether the cancel is refused, the later Pre-bills' numbers (≤ <see cref="NamedMax"/>) and how many more there are.</summary>
    public static async Task<(bool Refused, IReadOnlyList<long> Later, int More)> RefusedByAsync(BillingDbContext db, Prebill prebill, IReadOnlyList<CapLedgerEntry> moved, CancellationToken ct)
    {
        var numbers = new SortedSet<long>();
        var refused = false;
        var total = 0;
        foreach (var carried in moved.Where(e => e.Kind == CapLedgerKind.Carry).GroupBy(e => (e.ArrangementId, e.Currency)))
        {
            var net = carried.Sum(e => e.Amount);
            if (net <= 0m)
            {
                continue;
            }

            var (arrangementId, currency) = carried.Key;
            // The balance as issued Pre-bills (and the Pre-load) left it: the Carry and Draw of Pre-bills not Faturada, still in review or
            // Em ajuste, are left out (owner, 5 Dec: "counting issued Pre-bills only"); a cancelled Pre-bill's rows already net to zero.
            var balance = await db.Arrangements.AsNoTracking().Where(a => a.Id == arrangementId).Select(a => a.CarriedBalance).FirstAsync(ct);
            var unissued = await db.CapLedger.AsNoTracking()
                .Where(e => e.ArrangementId == arrangementId && (e.Kind == CapLedgerKind.Carry || e.Kind == CapLedgerKind.Draw) && e.PrebillId != null && e.PrebillId != prebill.Id)
                .Join(db.Prebills.AsNoTracking().Where(p => p.State != PrebillState.Invoiced), e => e.PrebillId, p => (Guid?)p.Id, (e, _) => e.Amount)
                .SumAsync(ct);
            if (balance - unissued - net >= 0m)
            {
                continue;
            }

            refused = true;
            var number = prebill.Number;
            var drawing = db.CapLedger.AsNoTracking()
                .Where(e => e.ArrangementId == arrangementId && e.Currency == currency && e.Kind == CapLedgerKind.Draw && e.PrebillId != null && e.PrebillId != prebill.Id)
                .GroupBy(e => e.PrebillId!.Value)
                .Where(g => g.Sum(e => e.Amount) < 0m)
                .Select(g => g.Key)
                .Join(db.Prebills.AsNoTracking().Where(p => p.Number > number && p.State == PrebillState.Invoiced), id => id, p => p.Id, (_, p) => p.Number);
            // Refused even when no Faturada Pre-bill is named (one still in review drew it): the balance must never go negative.
            // Only on this rare refusal path: the first numbers, then a count for "and N more".
            numbers.UnionWith(await drawing.OrderBy(n => n).Take(NamedMax).ToListAsync(ct));
            total += await drawing.CountAsync(ct);
        }

        var named = numbers.Take(NamedMax).ToList();
        return (refused, named, Math.Max(0, total - named.Count));
    }
}
