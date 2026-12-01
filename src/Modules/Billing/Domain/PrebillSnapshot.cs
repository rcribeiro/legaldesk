using System.Text.Json;
using System.Text.Json.Nodes;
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
                ? new
                {
                    currency = a.FixedCurrency,
                    baseValue = a.FixedBaseValue,
                    periodicityMonths = a.FixedPeriodicityMonths,
                    firstDueDate = a.FixedFirstDueDate,
                    instalmentsNeedApproval = a.InstalmentsNeedApproval,
                }
                : null,
        });

    /// <summary>
    /// The fixed-fee keys of snapshots written before 2026-12-01 (PascalCase, the property names) and what they are called now;
    /// <see cref="CamelCase"/> renames them on read, so old and new snapshots read alike.
    /// </summary>
    private static readonly IReadOnlyDictionary<string, string> Renamed = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["FixedCurrency"] = "currency",
        ["FixedPeriodicityMonths"] = "periodicityMonths",
        ["FixedFirstDueDate"] = "firstDueDate",
    };

    /// <summary>
    /// A stored snapshot or line JSON with every key in camelCase (spec §3.3): emission writes camelCase only, but snapshots and
    /// instalment lines written before 2026-12-01 mixed in PascalCase keys (<c>FixedCurrency</c>, <c>CorrectedValue</c>, ...). A
    /// fresh tree; the stored text is never changed (snapshots are immutable).
    /// </summary>
    public static JsonNode? CamelCase(JsonNode? node) => node switch
    {
        JsonObject o => new JsonObject(o.Select(p => KeyValuePair.Create(Camel(p.Key), CamelCase(p.Value)))),
        JsonArray a => new JsonArray([.. a.Select(CamelCase)]),
        null => null,
        _ => node.DeepClone(),
    };

    private static string Camel(string key) =>
        Renamed.TryGetValue(key, out var renamed) ? renamed
        : key.Length > 0 && char.IsUpper(key[0]) ? string.Concat(char.ToLowerInvariant(key[0]).ToString(), key.AsSpan(1))
        : key;
}
