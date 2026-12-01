using System.Text.Json;
using LegalDesk.Modules.Billing.Contracts;

namespace LegalDesk.Modules.Billing.Domain;

/// <summary>The snapshot of a Pre-bill (spec §3.3): one builder for emission and the Parity Run. Pure.</summary>
public static class PrebillSnapshot
{
    /// <summary>
    /// The arrangement's terms as this unit read them (spec §3.3, ADR-0055 §1): never changed after generation. Field names follow
    /// <c>PrebillService.ShownWithoutAmounts</c>: money sits under <c>amount</c>/<c>baseValue</c> only, hidden without amounts.
    /// </summary>
    public static string Of(BillingArrangement a, FeeType? feeType, IReadOnlyList<ArrangementDiscount> discounts, DateOnly? feesFrom, DateOnly feesTo) =>
        JsonSerializer.Serialize(new
        {
            arrangementId = a.Id,
            arrangementVersion = a.Version,
            code = a.Code,
            name = a.Name,
            feeTypeId = a.FeeTypeId,
            method = feeType?.Method.ToString(),
            currency = a.Currency,
            invoiceLanguage = a.InvoiceLanguage,
            coverLetterLanguage = a.CoverLetterLanguage,
            payors = a.PayorsInOrder().Select((p, n) =>
            {
                var terms = PayorTerms.Resolve(a, p, Months.Start(feesTo));
                return new
                {
                    payorId = p.Id,
                    personId = p.PersonId,
                    position = n + 1,
                    share = p.Share,
                    addressId = p.AddressId,
                    poNumber = p.PoNumber,
                    overrides = new
                    {
                        currency = new { origin = terms.Currency.Origin.ToString(), currencyCode = terms.Currency.Value },
                        invoiceLanguage = new { origin = terms.InvoiceLanguage.Origin.ToString(), language = terms.InvoiceLanguage.Value },
                        coverLetterLanguage = new { origin = terms.CoverLetterLanguage.Origin.ToString(), language = terms.CoverLetterLanguage.Value },
                        discount = new { origin = terms.Discount.Origin.ToString(), percent = terms.Discount.Percent },
                    },
                    invoiceContacts = p.Contacts.OrderBy(c => c.SortOrder).Select(c => new { contactId = c.Id, primary = c.IsPrimary, personId = c.PersonId }),
                };
            }),
            discounts = discounts.Select(d => new
            {
                discountId = d.Id,
                label = d.Label,
                kind = d.Kind.ToString(),
                percent = d.Kind == DiscountKind.Percentage ? d.Value : (decimal?)null,
                amount = d.Kind == DiscountKind.Percentage ? (decimal?)null : d.Value,
                @base = d.Base.ToString(),
                order = d.SortOrder,
                itemised = d.Itemise,
                matterIds = d.MatterIds,
            }),
            coverage = a.Coverage.Where(c => c.ItemKind == ItemKind.Fees && (c.Covers(feesTo) || (feesFrom is { } f && c.Covers(f)))).Select(c => new
            {
                matterId = c.MatterId,
                itemKind = c.ItemKind.ToString(),
                fromMonth = c.FromMonth,
                toMonth = c.ToMonth,
                percent = c.MatterDiscountPercent,
            }),
            fixedFee = feeType?.Method == BillingMethod.FixedInstalments
                ? new { a.FixedCurrency, baseValue = a.FixedBaseValue, a.FixedPeriodicityMonths, a.FixedFirstDueDate, a.InstalmentsNeedApproval }
                : null,
        });
}
