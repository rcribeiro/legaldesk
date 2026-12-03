import type { Locale } from "@/i18n/locale";

import type { BillingMethod, FixedFeeTerms } from "./api";
import { formatDecimalInput, parseDecimalInput, parseIntegerInput } from "./decimal-input.ts";

/** The terms as the form edits them: text for every field ("" = not set). */
export type FixedFeeRow = {
  currency: string;
  baseValue: string;
  baseDate: string;
  periodicityMonths: string;
  referenceStart: string;
  referenceEnd: string;
  firstDueDate: string;
  correction: FixedFeeTerms["correction"];
  correctionIndex: string;
  correctionPeriodicityMonths: string;
  correctionRateFrom: string;
  correctionRateTo: string;
  openEnded: boolean;
  billAtMatterEnd: boolean;
  description: string;
};

/** The billing methods that have fixed-fee terms (spec §4). */
export const FIXED_METHODS: BillingMethod[] = ["FixedInstalments", "Mixed", "MinimumValue"];

const text = (v: string | number | null | undefined) => (v === null || v === undefined ? "" : String(v));

export const fixedFeeOf = (t: FixedFeeTerms | null, locale: Locale): FixedFeeRow => ({
  currency: text(t?.currency),
  baseValue: formatDecimalInput(t?.baseValue, locale),
  baseDate: text(t?.baseDate),
  periodicityMonths: text(t?.periodicityMonths),
  referenceStart: text(t?.referenceStart),
  referenceEnd: text(t?.referenceEnd),
  firstDueDate: text(t?.firstDueDate),
  correction: t?.correction ?? "None",
  correctionIndex: text(t?.correctionIndex),
  correctionPeriodicityMonths: text(t?.correctionPeriodicityMonths),
  correctionRateFrom: text(t?.correctionRateFrom),
  correctionRateTo: text(t?.correctionRateTo),
  openEnded: t?.openEnded ?? false,
  billAtMatterEnd: t?.billAtMatterEnd ?? false,
  description: text(t?.description),
});

const orNull = (v: string) => (v.trim() === "" ? null : v.trim());

const numberOrNull = (v: string, locale: Locale) => parseDecimalInput(v, locale);

/** Months are whole numbers: "3,5" is refused in the form with the field named, never sent. */
const wholeOrNull = (v: string, locale: Locale) => parseIntegerInput(v, locale);

/**
 * A correction more often than every 12 months (billing-methods-m3b.md §3.3.1): Law 10.192/2001 art. 2 §1 voids it in Brazilian
 * contracts; the form warns and saves (the firm decides; contracts under foreign law exist).
 */
export const correctionUnderAYear = (r: Pick<FixedFeeRow, "correction" | "correctionPeriodicityMonths">): boolean => {
  const months = Number(r.correctionPeriodicityMonths);
  return r.correction === "Index" && Number.isInteger(months) && months >= 1 && months < 12;
};

/** By index with no periodicity (blank or 0): the amount is never corrected (billing-methods-m3b.md §3.3), so the form says so. */
export const correctionNever = (r: Pick<FixedFeeRow, "correction" | "correctionPeriodicityMonths">): boolean =>
  r.correction === "Index" &&
  (r.correctionPeriodicityMonths.trim() === "" || Number(r.correctionPeriodicityMonths) === 0);

/** The fields that take whole numbers. */
export const WHOLE_NUMBER_FIELDS = ["fixedFee.periodicityMonths", "fixedFee.correctionPeriodicityMonths"];

/** The terms' numeric fields that aren't numbers, keyed as the server names them (fixedFee.baseValue…). */
export const fixedFeeNumberErrors = (r: FixedFeeRow, locale: Locale): string[] =>
  (
    [
      ["baseValue", r.baseValue],
      ["periodicityMonths", r.periodicityMonths],
      ["correctionPeriodicityMonths", r.correction === "Index" ? r.correctionPeriodicityMonths : ""],
    ] as const
  )
    .filter(([k, v]) => Number.isNaN(k === "baseValue" ? parseDecimalInput(v, locale) : parseIntegerInput(v, locale)))
    .map(([k]) => `fixedFee.${k}`);

export const fixedFeeBody = (r: FixedFeeRow, locale: Locale): FixedFeeTerms => ({
  currency: orNull(r.currency),
  baseValue: numberOrNull(r.baseValue, locale),
  baseDate: orNull(r.baseDate),
  periodicityMonths: wholeOrNull(r.periodicityMonths, locale),
  referenceStart: orNull(r.referenceStart),
  referenceEnd: orNull(r.referenceEnd),
  firstDueDate: orNull(r.firstDueDate),
  correction: r.correction,
  correctionIndex: r.correction === "Index" ? orNull(r.correctionIndex) : null,
  correctionRateFrom: r.correction === "ConversionTable" ? orNull(r.correctionRateFrom) : null,
  correctionRateTo: r.correction === "ConversionTable" ? orNull(r.correctionRateTo) : null,
  correctionPeriodicityMonths: r.correction === "Index" ? wholeOrNull(r.correctionPeriodicityMonths, locale) : null,
  openEnded: r.openEnded,
  billAtMatterEnd: r.billAtMatterEnd,
  description: orNull(r.description),
});
