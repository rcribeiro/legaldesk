/** Rate Tables, Matter Rate Terms and a Client's default table, as the API sends them (docs/specs/rates-and-valuation.md). */

export type RateTableSummary = {
  id: string;
  version: number;
  code: string;
  name: string;
  currency: string;
  active: boolean;
  /** First day of the latest version's month (yyyy-MM-dd). */
  latestVersion: string;
  legacyId: string | null;
};

export type CategoryRate = { categoryId: string; rate: number };

export type RateVersion = { effectiveFrom: string; rates: CategoryRate[] };

export type RateTable = RateTableSummary & { versions: RateVersion[] };

export type RateCategory = { id: string; code: string; name: string; active: boolean };

export type RateChange = {
  id: string;
  kind: "Created" | "Updated" | "VersionSaved" | "VersionRemoved" | "Removed";
  month: string | null;
  detail: string | null;
  changedBy: string;
  changedAt: string;
};

export const HOURLY_TARIFFS = ["None", "Flat", "Maximum"] as const;
export type HourlyTariff = (typeof HOURLY_TARIFFS)[number];

export type RateTableRef = { id: string; code: string; name: string; currency: string; active: boolean };

export type MatterRateTermsRow = {
  id: string;
  version: number;
  effectiveFrom: string;
  rateTable: RateTableRef;
  hourlyTariff: HourlyTariff;
  tariffAmount: number | null;
  inheritParentRules: boolean;
  legacyId: string | null;
};

export type MatterRateTerms = {
  matterId: string;
  hasParent: boolean;
  terms: MatterRateTermsRow[];
  clientDefault: RateTableRef | null;
};

export type ClientRateDefault = { clientId: string; version: number; rateTable: RateTableRef | null };

/** yyyy-MM of an ISO date. */
export const monthOf = (iso: string) => iso.slice(0, 7);

/** A month as screens show it, MM/yyyy (the way SISJURI and LegalDesk 12 write a month). */
export const monthLabel = (iso: string) => `${iso.slice(5, 7)}/${iso.slice(0, 4)}`;

/**
 * A rate as typed (pt-BR "1.234,56", en "1,234.56", or plain "450.5"), or null when it isn't a number ≥ 0 with at most four
 * decimals. The server checks again; this only gives the User the error before saving.
 */
export function parseRate(text: string, locale: string): number | null {
  const t = text.trim().replace(/\s/g, "");
  if (!t) return null;
  const comma = locale === "en" ? "," : ".";
  const decimal = locale === "en" ? "." : ",";
  let normalized = t;
  if (t.includes(decimal)) normalized = t.split(comma).join("").replace(decimal, ".");
  else if (!t.includes(".") || locale === "en") normalized = t.split(comma).join("");
  if (!/^\d+(\.\d{1,4})?$/.test(normalized)) return null;
  return Number(normalized);
}
