using System.Text.Json;
using LegalDesk.Modules.Billing.Contracts;

namespace LegalDesk.Modules.Billing.Domain;

/// <summary>
/// One of a Billing Arrangement's discounts (spec billing-arrangements.md §3; ADR-0045 §5): itemised on the Pre-bill and the
/// Invoice as a line with its label, base and amount, never folded into rates. The first one, when it is a percentage on fees
/// for every Matter, is the <b>standard discount</b> (SISJURI <c>DESCPADRAO</c>, LegalDesk 12 <c>PERC_DESC_PADRAO</c>), which a
/// coverage row's Matter discount replaces. Amounts are computed only by <see cref="PrebillMath"/>.
/// </summary>
public sealed class ArrangementDiscount
{
    public const int LabelMaxLength = 100;

    private ArrangementDiscount()
    {
        Label = "";
    }

    public Guid Id { get; private set; }
    public Guid ArrangementId { get; private set; }

    /// <summary>The print order (spec §3).</summary>
    public int SortOrder { get; private set; }

    /// <summary>The label on the invoice, in Portuguese; <see cref="LabelEn"/> and <see cref="LabelEs"/> when the invoice language is another.</summary>
    public string Label { get; private set; }

    public string? LabelEn { get; private set; }
    public string? LabelEs { get; private set; }
    public DiscountKind Kind { get; private set; }

    /// <summary>A percentage with two decimals (−99.99 to 100.00; negative is a surcharge) or an amount in the arrangement's currency.</summary>
    public decimal Value { get; private set; }

    public bool AppliesToFees { get; private set; }
    public bool AppliesToServices { get; private set; }
    public bool AppliesToExpenses { get; private set; }
    public bool AppliesToSuccessFees { get; private set; }

    /// <summary>The Matters it applies to, as a JSON array of ids; null for every covered Matter.</summary>
    public string? MatterIdsJson { get; private set; }

    public DiscountBase Base { get; private set; }

    /// <summary>First and last month it is in force (first day of the month); null is open.</summary>
    public DateOnly? FromMonth { get; private set; }

    public DateOnly? ToMonth { get; private set; }

    /// <summary>Shown as its own line; when false the invoice prints it as a sentence.</summary>
    public bool Itemise { get; private set; }

    public IReadOnlyList<Guid>? MatterIds => MatterIdsJson is null ? null : JsonSerializer.Deserialize<List<Guid>>(MatterIdsJson);

    public IReadOnlyList<ItemKind> AppliesTo =>
        [.. new[] { (AppliesToFees, ItemKind.Fees), (AppliesToServices, ItemKind.Services), (AppliesToExpenses, ItemKind.Expenses), (AppliesToSuccessFees, ItemKind.SuccessFees) }
            .Where(x => x.Item1).Select(x => x.Item2)];

    /// <summary>Whether it is in force in <paramref name="month"/>.</summary>
    public bool InForce(DateOnly month) =>
        (FromMonth is not { } from || from <= Months.Start(month)) && (ToMonth is not { } to || Months.Start(month) <= to);

    internal static ArrangementDiscount Create(Guid arrangementId, DiscountData data, int order, DateTimeOffset now)
    {
        var discount = new ArrangementDiscount { Id = Guid.CreateVersion7(now), ArrangementId = arrangementId };
        discount.Set(data, order);
        return discount;
    }

    internal void Set(DiscountData data, int order)
    {
        SortOrder = order;
        Label = data.Label.Trim();
        LabelEn = string.IsNullOrWhiteSpace(data.LabelEn) ? null : data.LabelEn.Trim();
        LabelEs = string.IsNullOrWhiteSpace(data.LabelEs) ? null : data.LabelEs.Trim();
        Kind = data.Kind;
        Value = data.Value;
        var kinds = data.AppliesTo is { Count: > 0 } a ? a : [ItemKind.Fees];
        AppliesToFees = kinds.Contains(ItemKind.Fees);
        AppliesToServices = kinds.Contains(ItemKind.Services);
        AppliesToExpenses = kinds.Contains(ItemKind.Expenses);
        AppliesToSuccessFees = kinds.Contains(ItemKind.SuccessFees);
        MatterIdsJson = data.MatterIds is { Count: > 0 } ids ? JsonSerializer.Serialize(ids.Distinct().Order().ToList()) : null;
        Base = data.Base;
        FromMonth = data.FromMonth is { } f ? Months.Start(f) : null;
        ToMonth = data.ToMonth is { } t ? Months.Start(t) : null;
        Itemise = data.Itemise;
    }

    /// <summary>How the history and the money function read it.</summary>
    public string Describe() =>
        $"{Label} {(Kind == DiscountKind.Percentage ? Value.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) + "%" : Value.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture))}"
        + $" [{string.Join(',', AppliesTo)}]" + (MatterIdsJson is null ? "" : $" {MatterIds!.Count} matters") + (Base == DiscountBase.AfterAbove ? " after above" : "")
        + (FromMonth is { } f ? $" from {Months.Text(f)}" : "") + (ToMonth is { } t ? $" until {Months.Text(t)}" : "") + (Itemise ? "" : " not itemised");
}

/// <summary>A discount as sent; <see cref="Id"/> keeps a saved one's row.</summary>
public sealed record DiscountData(
    string Label, DiscountKind Kind, decimal Value, IReadOnlyList<ItemKind>? AppliesTo = null, IReadOnlyList<Guid>? MatterIds = null,
    DiscountBase Base = DiscountBase.Gross, DateOnly? FromMonth = null, DateOnly? ToMonth = null, bool Itemise = true, string? LabelEn = null,
    string? LabelEs = null, Guid? Id = null);

/// <summary>How the Invoice heads the arrangement's Matters (spec §5, ADR-0045 §6).</summary>
[System.Text.Json.Serialization.JsonConverter(typeof(System.Text.Json.Serialization.JsonStringEnumConverter<InvoicePresentation>))]
public enum InvoicePresentation
{
    /// <summary>A section per Matter (default).</summary>
    EachMatter,

    /// <summary>One heading: the lead Matter's number and title, or a typed title.</summary>
    AsOneMatter,
}

/// <summary>The presentation settings as sent.</summary>
public sealed record PresentationData(InvoicePresentation Mode, Guid? PresentedAsMatterId = null, string? PresentedAsTitle = null, bool ShowLineMatter = false);

/// <summary>The arrangement's terms as <see cref="PrebillMath"/> reads them (prebill-emission.md §3.4 step 7).</summary>
public static class ArrangementMath
{
    /// <summary>The discounts on fees in force in <paramref name="month"/>, in print order, the standard one marked.</summary>
    public static IReadOnlyList<MathDiscount> FeesDiscounts(BillingArrangement arrangement, DateOnly month)
    {
        var standard = arrangement.StandardDiscountIn(month);
        return arrangement.Discounts.OrderBy(d => d.SortOrder).ThenBy(d => d.Id).Where(d => d.AppliesToFees && d.InForce(month))
            .Select(d => new MathDiscount(d.Id.ToString(), d.Kind, d.Value, d.Base, d.MatterIds, d == standard)).ToList();
    }

    /// <summary>The Payors in the arrangement's order, with their shares and own discounts (prebill-emission.md §3.6 step 6).</summary>
    public static IReadOnlyList<MathPayor> Payors(BillingArrangement arrangement) =>
        arrangement.PayorsInOrder().Select(p => new MathPayor(p.Id, p.Share, p.DiscountOverride)).ToList();
}
