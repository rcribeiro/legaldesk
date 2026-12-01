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
  const t = text.trim().replace(/\s/g, "");
  if (t === "") return null;
  const { group, decimal } = SEPARATORS[locale];
  const pattern = new RegExp(
    `^(-?)(\\d{1,3}(?:${escape(group)}\\d{3})+|\\d+)(?:${escape(decimal)}(\\d{1,${maxDecimals}}))?$`,
  );
  const m = pattern.exec(t);
  if (!m) return Number.NaN;
  return Number(`${m[1]}${m[2]!.split(group).join("")}${m[3] ? `.${m[3]}` : ""}`);
}

/** A number for an input's value in the User's language ("5000.5" → "5000,5" in pt-BR), without grouping. */
export const formatDecimalInput = (value: number | null | undefined, locale: Locale): string =>
  value === null || value === undefined ? "" : String(value).replace(".", SEPARATORS[locale].decimal);
