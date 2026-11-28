/**
 * Product languages (ADR-0008): pt-BR (default), English (North American usage) and Spanish (South American usage).
 * Pure functions, so they run in `node --test` as well as in the browser.
 */
export const LOCALES = ["pt-BR", "en", "es"] as const;
export type Locale = (typeof LOCALES)[number];

/** Each language's own name, for the language picker. */
export const LOCALE_NAMES: Record<Locale, string> = { "pt-BR": "Português (Brasil)", en: "English", es: "Español" };

/** Intl locale used for dates, numbers and money: Brazil, the United States, Latin America. */
export const INTL_LOCALE: Record<Locale, string> = { "pt-BR": "pt-BR", en: "en-US", es: "es-419" };

/** Text in the three languages, as configuration stores it (LocalizedText on the server). */
export type LocalizedText = Record<Locale, string>;

/** A remembered choice wins; then the first browser language we support; then pt-BR. */
export function detectLocale(stored: string | null, browserLanguages: readonly string[]): Locale {
  if (stored && (LOCALES as readonly string[]).includes(stored)) return stored as Locale;
  for (const language of browserLanguages) {
    const base = language.toLowerCase().split("-")[0];
    if (base === "pt") return "pt-BR";
    if (base === "en") return "en";
    if (base === "es") return "es";
  }
  return "pt-BR";
}

/** Replaces `{name}` placeholders; unknown placeholders are left as they are. */
export function interpolate(template: string, values: Record<string, string | number> = {}): string {
  return template.replace(/\{(\w+)\}/g, (match, name: string) => (name in values ? String(values[name]) : match));
}

/**
 * Declares a set of messages in all three languages. TypeScript rejects a missing or extra key in any language,
 * so no text ships untranslated.
 */
export function defineMessages<const T extends Record<string, string>>(messages: {
  "pt-BR": T;
  en: { [K in keyof T]: string };
  es: { [K in keyof T]: string };
}): Record<Locale, { [K in keyof T]: string }> {
  return messages;
}
