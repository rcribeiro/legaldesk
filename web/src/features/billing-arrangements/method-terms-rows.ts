import type { Locale } from "@/i18n/locale";

import type { BillingMethod, CapTerms, ExcessTerms, MinimumTerms } from "./api";
import { formatDecimalInput, parseDecimalInput, parseIntegerInput } from "./decimal-input.ts";

/** The Misto, Valor mínimo and cap terms as the form edits them: text for numbers ("" = not set). */
export type MethodTermsRow = {
  excessFrequencyMonths: string;
  allowanceKind: ExcessTerms["allowanceKind"];
  allowanceValue: string;
  allowanceHours: string;
  minimumVariant: MinimumTerms["variant"];
  minimumDiscountPercent: string;
  minimumAllowanceHours: string;
  capCurrency: string;
  overallAmount: string;
  openingConsumed: string;
  invoiceAmount: string;
};

export const CAP_METHODS: BillingMethod[] = ["HourlyOverallCap", "HourlyInvoiceCap"];

const text = (v: number | string | null | undefined) => (v === null || v === undefined ? "" : String(v));

export const methodTermsOf = (
  e: ExcessTerms | null | undefined,
  mt: MinimumTerms | null | undefined,
  c: CapTerms | null | undefined,
  locale: Locale,
): MethodTermsRow => ({
  excessFrequencyMonths: text(e?.frequencyMonths),
  allowanceKind: e?.allowanceKind ?? null,
  allowanceValue: formatDecimalInput(e?.allowanceValue, locale),
  allowanceHours: formatDecimalInput(e?.allowanceHours, locale),
  minimumVariant: mt ? mt.variant : "Plain",
  minimumDiscountPercent: formatDecimalInput(mt?.discountPercent, locale),
  minimumAllowanceHours: formatDecimalInput(mt?.allowanceHours, locale),
  capCurrency: text(c?.currency),
  overallAmount: formatDecimalInput(c?.overallAmount, locale),
  openingConsumed: formatDecimalInput(c?.openingConsumed, locale),
  invoiceAmount: formatDecimalInput(c?.invoiceAmount, locale),
});

/** The numeric fields the method uses that aren't numbers, keyed as the server names them (excess.allowanceValue…). */
export const methodTermsNumberErrors = (
  r: MethodTermsRow,
  method: BillingMethod | undefined,
  locale: Locale,
): string[] => {
  const fields: [string, string, boolean][] =
    method === "Mixed"
      ? [
          ["excess.frequencyMonths", r.excessFrequencyMonths, true],
          ["excess.allowanceValue", r.allowanceKind === "Value" ? r.allowanceValue : "", false],
          ["excess.allowanceHours", r.allowanceKind === "Hours" ? r.allowanceHours : "", false],
        ]
      : method === "MinimumValue"
        ? [
            ["minimum.discountPercent", r.minimumVariant === "MinimumDiscount" ? r.minimumDiscountPercent : "", false],
            ["minimum.allowanceHours", r.minimumVariant === "HourAllowance" ? r.minimumAllowanceHours : "", false],
          ]
        : method && CAP_METHODS.includes(method)
          ? [
              ["caps.overallAmount", r.overallAmount, false],
              ["caps.openingConsumed", r.openingConsumed, false],
              ["caps.invoiceAmount", r.invoiceAmount, false],
            ]
          : [];
  return fields
    .filter(([, v, whole]) => Number.isNaN(whole ? parseIntegerInput(v, locale) : parseDecimalInput(v, locale)))
    .map(([k]) => k);
};

/** The request fields for the chosen method; the others are left out (the server keeps only the method's own terms). */
export const methodTermsBody = (r: MethodTermsRow, method: BillingMethod | undefined, locale: Locale) => {
  if (method === "Mixed") {
    const excess: ExcessTerms = {
      frequencyMonths: parseIntegerInput(r.excessFrequencyMonths, locale),
      allowanceKind: r.allowanceKind,
      allowanceValue: r.allowanceKind === "Value" ? parseDecimalInput(r.allowanceValue, locale) : null,
      allowanceHours: r.allowanceKind === "Hours" ? parseDecimalInput(r.allowanceHours, locale) : null,
    };
    return { excess };
  }
  if (method === "MinimumValue") {
    const minimum: MinimumTerms = {
      variant: r.minimumVariant,
      discountPercent:
        r.minimumVariant === "MinimumDiscount" ? parseDecimalInput(r.minimumDiscountPercent, locale) : null,
      allowanceHours: r.minimumVariant === "HourAllowance" ? parseDecimalInput(r.minimumAllowanceHours, locale) : null,
    };
    return { minimum };
  }
  if (method && CAP_METHODS.includes(method)) {
    const caps: CapTerms = {
      currency: r.capCurrency.trim() || null,
      overallAmount: parseDecimalInput(r.overallAmount, locale),
      openingConsumed: parseDecimalInput(r.openingConsumed, locale),
      invoiceAmount: parseDecimalInput(r.invoiceAmount, locale),
    };
    return { caps };
  }
  return {};
};
