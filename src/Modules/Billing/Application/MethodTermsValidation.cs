using LegalDesk.Modules.Billing.Domain;

namespace LegalDesk.Modules.Billing.Application;

/// <summary>
/// The Misto, Valor mínimo and cap terms as sent (billing-methods-m3.md §3.2-3.6): each value that is there is valid; what is
/// missing only keeps the arrangement incomplete, as for the fixed-fee terms.
/// </summary>
internal static class MethodTermsValidation
{
    private const decimal MaxAmount = 999_999_999_999m;

    public static IEnumerable<FieldProblem> Validate(ExcessTerms? excess, MinimumTerms? minimum, CapTerms? caps)
    {
        if (excess is not null)
        {
            if (excess.FrequencyMonths is { } f && (f < 1 || f > 120))
            {
                yield return new("excess.frequencyMonths", "invalid-value", "From 1 to 120 months.");
            }

            if (excess.AllowanceKind is { } k && !Enum.IsDefined(k))
            {
                yield return new("excess.allowanceKind", "invalid-value", "Choose a value or a number of hours.");
            }

            if (excess.AllowanceValue is { } v && !Amount(v, allowZero: true))
            {
                yield return new("excess.allowanceValue", "invalid-value", "Zero or more, with up to two decimals.");
            }

            if (excess.AllowanceHours is { } h && !Hours(h))
            {
                yield return new("excess.allowanceHours", "invalid-value", "Zero or more hours, with up to two decimals.");
            }
        }

        if (minimum is not null)
        {
            if (minimum.Variant is { } variant && !Enum.IsDefined(variant))
            {
                yield return new("minimum.variant", "invalid-value", "Choose how the minimum is computed.");
            }

            if (minimum.DiscountPercent is { } p && (p <= 0 || p > 100 || decimal.Round(p, 2) != p))
            {
                yield return new("minimum.discountPercent", "invalid-value", "More than 0 and up to 100, with up to two decimals.");
            }

            if (minimum.AllowanceHours is { } h && !Hours(h))
            {
                yield return new("minimum.allowanceHours", "invalid-value", "Zero or more hours, with up to two decimals.");
            }
        }

        if (caps is not null)
        {
            if (caps.Currency is { } c && !string.IsNullOrWhiteSpace(c) && (c.Trim().Length != 3 || !c.Trim().All(char.IsAsciiLetter)))
            {
                yield return new("caps.currency", "invalid-currency", "Use the currency's three-letter code, for example BRL or USD.");
            }

            if (caps.OverallAmount is { } o && !Amount(o, allowZero: false))
            {
                yield return new("caps.overallAmount", "invalid-value", "More than zero, with up to two decimals.");
            }

            if (caps.OpeningConsumed is { } oc && !Amount(oc, allowZero: true))
            {
                yield return new("caps.openingConsumed", "invalid-value", "Zero or more, with up to two decimals.");
            }

            if (caps.InvoiceAmount is { } i && !Amount(i, allowZero: false))
            {
                yield return new("caps.invoiceAmount", "invalid-value", "More than zero, with up to two decimals.");
            }
        }
    }

    private static bool Amount(decimal v, bool allowZero) => (allowZero ? v >= 0 : v > 0) && decimal.Round(v, 2) == v && v <= MaxAmount;

    private static bool Hours(decimal h) => h >= 0 && decimal.Round(h, 2) == h && h <= 9_999_999m;
}
