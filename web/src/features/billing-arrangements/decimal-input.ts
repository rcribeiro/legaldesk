import type { Locale } from "@/i18n/locale";

/** The separators a User types in each language: pt-BR and es "5.000,50", en "5,000.50". */
const SEPARATORS: Record<Locale, { group: string; decimal: string }> = {
  "pt-BR": { group: ".", decimal: "," },
  es: { group: ".", decimal: "," },
  en: { group: ",", decimal: "." },
};

const escape = (c: string) => `\\${c}`;

/**
 * A number as typed in the User's language: "5.000,50" in pt-BR and es, "5,000.50" in en; grouping is optional ("5000,5")
 * but, when used, must be in groups of three, and amounts have at most two decimals. Null when blank; NaN when it isn't a
 * number in that language, so "5.000" typed in English or "5,000" in Portuguese is refused instead of silently read as 5
 * (the form says so before saving and shows how each amount was read).
 */
export function parseDecimalInput(text: string, locale: Locale, maxDecimals = 2): number | null {
  // A pasted "R$ 5.000,00", "US$ 1,000.00", "5.000,00 BRL" or "10%" keeps only the number (spaces include no-break ones).
  const t = text
    .replace(/[\s\u00a0]/g, "")
    .replace(/^(?:[A-Z]{0,3}\$|[A-Z]{3}|€|£)/i, "")
    .replace(/(?:[A-Z]{3}|%)$/i, "");
  if (t === "") return null;
  const { group, decimal } = SEPARATORS[locale];
  const integer = `\\d{1,3}(?:${escape(group)}\\d{3})+|\\d+`;
  const fraction = maxDecimals > 0 ? `(?:${escape(decimal)}(\\d{1,${maxDecimals}}))?` : "";
  // ",5" (pt-BR, es) and ".5" (en) are half: the integer part may be left out when there is a fraction.
  const m = new RegExp(`^(-?)(${integer})?${fraction}$`).exec(t);
  if (!m || (!m[2] && !m[3])) return Number.NaN;
  return Number(`${m[1]}${(m[2] ?? "0").split(group).join("")}${m[3] ? `.${m[3]}` : ""}`);
}

/**
 * A whole number as typed (months, days): "3"; "3,5" or "3.5" is NaN, so the form names the field instead of the server
 * refusing the save.
 */
export const parseIntegerInput = (text: string, locale: Locale): number | null => parseDecimalInput(text, locale, 0);

/** A number for an input's value in the User's language ("5000.5" → "5000,5" in pt-BR), without grouping. */
export const formatDecimalInput = (value: number | null | undefined, locale: Locale): string =>
  value === null || value === undefined ? "" : String(value).replace(".", SEPARATORS[locale].decimal);
