import { useCallback, useEffect, useMemo, useSyncExternalStore } from "react";

import { detectLocale, interpolate, intlLocaleFor, type Locale, type LocalizedText } from "./locale.ts";

/**
 * The User's language, remembered in this browser and applied to <html lang>. Later this becomes a User preference
 * stored by the API (the same three values).
 */
const STORAGE_KEY = "legaldesk.locale";
const listeners = new Set<() => void>();

function readLocale(): Locale {
  let stored: string | null = null;
  try {
    stored = localStorage.getItem(STORAGE_KEY);
  } catch {
    // storage blocked: use the browser language
  }
  return detectLocale(stored, navigator.languages ?? [navigator.language]);
}

function subscribe(listener: () => void) {
  listeners.add(listener);
  return () => listeners.delete(listener);
}

export function useLocale() {
  const locale = useSyncExternalStore(subscribe, readLocale, () => "pt-BR" as const);

  useEffect(() => {
    document.documentElement.lang = locale;
  }, [locale]);

  const setLocale = useCallback((next: Locale) => {
    try {
      localStorage.setItem(STORAGE_KEY, next);
    } catch {
      // storage blocked: the choice lasts until the page reloads
    }
    listeners.forEach((listener) => listener());
  }, []);

  return { locale, setLocale };
}

/**
 * Messages and formatters for the current language.
 * `const { m, format } = useI18n(messages)`, then `m.signIn` or `format(m.signedInAs, { name })`.
 */
export function useI18n<T extends Record<string, string>>(messages: Record<Locale, T>) {
  const { locale, setLocale } = useLocale();
  return useMemo(() => {
    const intl = intlLocaleFor(locale, navigator.languages ?? [navigator.language]);
    return {
      locale,
      setLocale,
      m: messages[locale],
      format: interpolate,
      /** Text stored in configuration (Custom Field labels, Layout sections). */
      text: (value: LocalizedText) => value[locale],
      /** An ISO date (yyyy-MM-dd) in the User's language, e.g. 28/11/2026, 11/28/2026. */
      date: (iso: string) => new Intl.DateTimeFormat(intl, { timeZone: "UTC" }).format(new Date(`${iso}T00:00:00Z`)),
      /** An ISO timestamp as a short date and time in the User's time zone, e.g. 29/11/2026 03:15. */
      dateTime: (iso: string) =>
        new Intl.DateTimeFormat(intl, { dateStyle: "short", timeStyle: "short" }).format(new Date(iso)),
      /** An ISO timestamp as a short time of day in the User's time zone, e.g. 14:05 or 2:05 PM. */
      time: (iso: string) => new Intl.DateTimeFormat(intl, { timeStyle: "short" }).format(new Date(iso)),
      /** A month (an ISO date of any of its days) with its year, as the language writes it, e.g. dezembro de 2026, December 2026. */
      monthYear: (iso: string) =>
        new Intl.DateTimeFormat(intl, { month: "long", year: "numeric", timeZone: "UTC" }).format(
          new Date(`${iso.slice(0, 10)}T00:00:00Z`),
        ),
      /** A whole number with the language's grouping, e.g. 1.234 or 1,234. */
      count: (value: number) => new Intl.NumberFormat(intl, { maximumFractionDigits: 0 }).format(value),
      number: (value: number, digits = 2) =>
        new Intl.NumberFormat(intl, { minimumFractionDigits: digits, maximumFractionDigits: digits }).format(value),
      /** An exchange rate or factor: up to 10 decimal places, none forced (5,1234; 0,1951828864). */
      rate: (value: number) => new Intl.NumberFormat(intl, { maximumFractionDigits: 10 }).format(value),
      money: (value: number, currency = "BRL") =>
        new Intl.NumberFormat(intl, { style: "currency", currency }).format(value),
    };
  }, [locale, setLocale, messages]);
}
