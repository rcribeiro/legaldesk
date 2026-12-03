/**
 * The options of the currency picker (billing-methods-m3b.md §3.5): the Tenant's active currencies whose code is their ISO 4217
 * code, named in the app's language ("BRL — Real brasileiro"), plus the value a record already holds when it is no longer offered.
 * Pure functions, so `node --test` runs them.
 */

/** A currency as `GET /api/currencies` returns it. */
export type TenantCurrency = {
  code: string;
  isoCode: string | null;
  name: string;
  symbol: string | null;
  decimals: number;
  active: boolean;
  isIso: boolean;
};

export type CurrencyOption = {
  code: string;
  /** The currency's name in the app's language (the ISO name), else the Tenant's own name. */
  name: string;
  /** "BRL — Real brasileiro". */
  label: string;
  /** Held by the record but no longer offered (inactive, or not an ISO currency): shown, never offered. */
  unavailable: boolean;
};

/** The ISO name of a code in `intlLocale` ("Real brasileiro", "Brazilian Real"); null when the runtime doesn't know it. */
export function isoName(code: string, intlLocale: string): string | null {
  try {
    const name = new Intl.DisplayNames([intlLocale], { type: "currency", fallback: "none" }).of(code);
    return name && name !== code ? name : null;
  } catch {
    return null;
  }
}

const label = (code: string, name: string) => (name && name !== code ? `${code} — ${name}` : code);

/**
 * The options offered (active ISO currencies, by code), then each of `held` that isn't one of them, marked unavailable.
 * `held` is the record's current values (empty strings ignored), so an existing row always shows its own currency.
 */
export function currencyOptions(
  all: readonly TenantCurrency[],
  intlLocale: string,
  held: readonly string[] = [],
): CurrencyOption[] {
  const named = (c: { code: string; name?: string }) => isoName(c.code, intlLocale) ?? c.name ?? c.code;
  const offered = all
    .filter((c) => c.active && c.isIso)
    .map((c) => ({ code: c.code, name: named(c), unavailable: false }))
    .sort((a, b) => a.code.localeCompare(b.code));
  const codes = new Set(offered.map((o) => o.code));
  const extra = [...new Set(held.map((h) => h.trim().toUpperCase()).filter((h) => h && !codes.has(h)))].map((code) => ({
    code,
    name: named(all.find((c) => c.code === code) ?? { code }),
    unavailable: true,
  }));
  return [...offered, ...extra].map((o) => ({ ...o, label: label(o.code, o.name) }));
}

/** Lower case without accents, so "dolar" finds "Dólar". */
export function searchKey(text: string): string {
  return text
    .normalize("NFD")
    .replace(/\p{Diacritic}/gu, "")
    .toLowerCase()
    .trim();
}

/**
 * The offered options matching what was typed: codes starting with it first, then names containing it (accents and case
 * ignored). Unavailable options are never offered. Empty text: every offered option.
 */
export function filterCurrencies(options: readonly CurrencyOption[], text: string): CurrencyOption[] {
  const offered = options.filter((o) => !o.unavailable);
  const key = searchKey(text);
  if (!key) return offered;
  const byCode = offered.filter((o) => o.code.toLowerCase().startsWith(key));
  const byName = offered.filter(
    (o) => !byCode.includes(o) && (searchKey(o.name).includes(key) || searchKey(o.label).includes(key)),
  );
  return [...byCode, ...byName];
}

/** The offered option whose code or label is exactly what was typed (so "usd" then Tab picks USD); else null. */
export function exactCurrency(options: readonly CurrencyOption[], text: string): CurrencyOption | null {
  const key = searchKey(text);
  if (!key) return null;
  return options.find((o) => !o.unavailable && (o.code.toLowerCase() === key || searchKey(o.label) === key)) ?? null;
}
