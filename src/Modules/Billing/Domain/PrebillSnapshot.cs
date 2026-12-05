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
                var office = PayorTerms.BillingOfficeOf(a, p);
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
                        // The office that numbers and dates this Payor's documents (invoices.md §3.3), frozen here and on prebill_payor_total.
                        billingOffice = new { origin = office.Origin.ToString(), officeId = office.Office },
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

    /// <summary>
    /// Each Payor's Person, share and own discount as the snapshot keeps them, by Payor id (copied onto <c>prebill_payor_total</c> at
    /// generation). Reads only the <c>payors</c> array; an unreadable snapshot gives none.
    /// </summary>
    public static IReadOnlyDictionary<Guid, SnapshotPayor> Payors(string snapshot)
    {
        var payors = new Dictionary<Guid, SnapshotPayor>();
        foreach (var payor in PayorElements(snapshot))
        {
            if (payor.TryGetProperty("payorId", out var id) && id.TryGetGuid(out var payorId)
                && payor.TryGetProperty("personId", out var person) && person.TryGetGuid(out var personId)
                && payor.TryGetProperty("share", out var share) && share.TryGetDecimal(out var percent))
            {
                // Its own discount: the effective discount whose origin is the Payor (PayorTerms.Resolve), as emission's MathPayor.
                decimal? own = payor.TryGetProperty("overrides", out var o) && o.ValueKind == JsonValueKind.Object
                    && o.TryGetProperty("discount", out var d) && d.ValueKind == JsonValueKind.Object
                    && d.TryGetProperty("origin", out var origin) && origin.ValueKind == JsonValueKind.String && origin.GetString() == nameof(EffectiveOrigin.Payor)
                    && d.TryGetProperty("percent", out var p) && p.TryGetDecimal(out var value) ? value : null;
                // Its billing office: the effective one (its own, else the arrangement's), absent from snapshots written before 2026-12-04.
                Guid? office = o.ValueKind == JsonValueKind.Object && o.TryGetProperty("billingOffice", out var b) && b.ValueKind == JsonValueKind.Object
                    && b.TryGetProperty("officeId", out var bo) && bo.ValueKind == JsonValueKind.String && bo.TryGetGuid(out var officeId) ? officeId : null;
                payors[payorId] = new SnapshotPayor(personId, percent, own, office);
            }
        }

        return payors;
    }

    /// <summary>
    /// Whether the arrangement asked for a Draft Invoice before its Invoice (invoices.md §3.1, <c>draftRequired</c>): such a Pre-bill is
    /// never invoiced straight from <i>para faturar</i>. Absent (every snapshot before plan step 3c writes it) or unreadable: false.
    /// </summary>
    public static bool DraftRequired(string? snapshot)
    {
        if (string.IsNullOrEmpty(snapshot))
        {
            return false;
        }

        try
        {
            using var document = JsonDocument.Parse(snapshot);
            return document.RootElement.ValueKind == JsonValueKind.Object
                && document.RootElement.TryGetProperty("draftRequired", out var required) && required.ValueKind == JsonValueKind.True;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    /// <summary>The Payor at <paramref name="position"/> as the snapshot keeps it, in camelCase; null when there is none.</summary>
    public static JsonNode? PayorAt(string snapshot, int position)
    {
        foreach (var payor in PayorElements(snapshot))
        {
            if (payor.TryGetProperty("position", out var p) && p.TryGetInt32(out var at) && at == position)
            {
                return CamelCase(JsonNode.Parse(payor.GetRawText()));
            }
        }

        return null;
    }

    private static List<JsonElement> PayorElements(string snapshot)
    {
        if (string.IsNullOrEmpty(snapshot))
        {
            return [];
        }

        try
        {
            using var document = JsonDocument.Parse(snapshot);
            return document.RootElement.ValueKind == JsonValueKind.Object && document.RootElement.TryGetProperty("payors", out var payors) && payors.ValueKind == JsonValueKind.Array
                ? payors.EnumerateArray().Where(p => p.ValueKind == JsonValueKind.Object).Select(p => p.Clone()).ToList()
                : [];
        }
        catch (JsonException)
        {
            return [];
        }
    }

    private static string Camel(string key) =>
        Renamed.TryGetValue(key, out var renamed) ? renamed
        : key.Length > 0 && char.IsUpper(key[0]) ? string.Concat(char.ToLowerInvariant(key[0]).ToString(), key.AsSpan(1))
        : key;
}

/// <summary>
/// A Payor as the snapshot keeps it: its Person, share (%), own discount (%, null when none) and the billing office of its documents (its
/// own, else the arrangement's; null in snapshots written before 2026-12-04).
/// </summary>
public sealed record SnapshotPayor(Guid PersonId, decimal Share, decimal? OwnDiscountPercent, Guid? BillingOfficeId = null);
