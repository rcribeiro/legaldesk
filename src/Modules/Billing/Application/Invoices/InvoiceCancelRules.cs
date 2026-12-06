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
/// <c>carried-balance-used</c> (invoices.md §3.7.5 (vii), owner decision B4 (c), 2026-12-05): a cancel is refused when giving back this
/// Pre-bill's net <c>Carry</c> would make its arrangement's Carried Balance negative counting issued Pre-bills only (<see cref="Issued"/>:
/// an issue commit in flight reads the same as one just done), i.e. issued Pre-bills already drew
/// what it carried. SISJURI warns on the same case (<c>OperacaoFaturaDetalheFA.pas:171-201</c>, invoices not cancelled). Read under level 1,
/// which every writer of <c>Carry</c> and <c>Draw</c> rows holds. Until the owner's (b) "flag and clamp" ships (step 7d), <i>Cancelar e
/// liberar</i> is also refused while a Pre-bill not issued holds a draw on that balance (the stricter option (a), so nothing is billed twice
/// meanwhile). The refusal names the drawing Pre-bills, whatever their number (first <see cref="NamedMax"/> by number, then a count).
/// </summary>
internal static class CarriedBalanceRule
{
    /// <summary>At most this many Pre-bills are named; the rest are counted.</summary>
    public const int NamedMax = 20;

    /// <summary>
    /// Counted as issued: <i>Faturada</i>, <i>Emitindo</i>, and the states committed to issue that no re-spread reaches before it (forwarded,
    /// draft issued); the builder's reading of B4-gap (b), for the owner to confirm (§3.7.5 (vii)).
    /// </summary>
    private static readonly PrebillState[] Issued =
        [PrebillState.Invoiced, PrebillState.Issuing, PrebillState.ForwardedDraft, PrebillState.DraftIssued, PrebillState.ForwardedInvoice];

    /// <summary>Whether the cancel is refused, the drawing Pre-bills' numbers (≤ <paramref name="namedMax"/>) and how many more there are.</summary>
    public static async Task<(bool Refused, IReadOnlyList<long> Named, int More)> RefusedByAsync(
        BillingDbContext db, Prebill prebill, IReadOnlyList<CapLedgerEntry> moved, InvoiceCancelWay way, CancellationToken ct, int namedMax = NamedMax)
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
            var others = db.CapLedger.AsNoTracking()
                .Where(e => e.ArrangementId == arrangementId && e.Currency == currency && (e.Kind == CapLedgerKind.Carry || e.Kind == CapLedgerKind.Draw)
                    && e.PrebillId != null && e.PrebillId != prebill.Id);
            // One per-invoice cap per arrangement, in its single currency: carried_balance is that currency's running sum.
            var balance = await db.Arrangements.AsNoTracking().Where(a => a.Id == arrangementId).Select(a => a.CarriedBalance).FirstAsync(ct);
            var unissued = await others
                .Join(db.Prebills.AsNoTracking().Where(p => !Issued.Contains(p.State) && p.State != PrebillState.Canceled), e => e.PrebillId, p => (Guid?)p.Id, (e, _) => e.Amount)
                .SumAsync(ct);
            var drawing = others.Where(e => e.Kind == CapLedgerKind.Draw).GroupBy(e => e.PrebillId!.Value).Where(g => g.Sum(e => e.Amount) < 0m).Select(g => g.Key);
            IQueryable<long>? named = null;
            if (balance - unissued - net < 0m)
            {
                // Issued Pre-bills drew what this one carried: they are cancelled first (any number: a drawer may precede it).
                named = drawing.Join(db.Prebills.AsNoTracking().Where(p => Issued.Contains(p.State)), id => id, p => p.Id, (_, p) => p.Number);
            }
            else if (way == InvoiceCancelWay.Released)
            {
                // Interim (a) until 7d: a Pre-bill not issued that drew on this balance would keep an unbacked draw.
                named = drawing.Join(db.Prebills.AsNoTracking().Where(p => !Issued.Contains(p.State) && p.State != PrebillState.Canceled), id => id, p => p.Id, (_, p) => p.Number);
                if (!await named.AnyAsync(ct))
                {
                    continue;
                }
            }

            if (named is null)
            {
                continue;
            }

            refused = true;
            // Only on this rare refusal path: the first numbers, then a count for "and N more".
            numbers.UnionWith(await named.OrderBy(n => n).Take(namedMax).ToListAsync(ct));
            total += await named.CountAsync(ct);
        }

        var first = numbers.Take(namedMax).ToList();
        return (refused, first, Math.Max(0, total - first.Count));
    }
}
