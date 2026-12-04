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
  /** Unconfirmed: the pre-load kept a placeholder currency; Matters valued with it aren't billed until confirmed. */
  currencyCheck?: "None" | "Unconfirmed" | "Confirmed";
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

export const RATE_SCOPES = ["RateTable", "Client", "Matter"] as const;
export type RateScope = (typeof RATE_SCOPES)[number];
export const RATE_TARGETS = ["Category", "Professional"] as const;
export type RateTarget = (typeof RATE_TARGETS)[number];
export const RATE_ADJUSTMENTS = ["AddPercent", "AddAmount", "Fixed", "UseCategoryRate"] as const;
export type RateAdjustment = (typeof RATE_ADJUSTMENTS)[number];
export type RateCombine = "Stack" | "Replace";
export type RateRuleStatus = "InForce" | "Scheduled" | "Ended";

export type RateRef = { id: string; code: string; name: string };

export type RateRule = {
  id: string;
  version: number;
  scopeKind: RateScope;
  scope: RateRef;
  targetKind: RateTarget;
  target: RateRef;
  adjustment: RateAdjustment;
  amount: number | null;
  percent: number | null;
  currency: string | null;
  combine: RateCombine | null;
  invoiceCategory: RateRef | null;
  startMonth: string;
  endMonth: string | null;
  note: string | null;
  status: RateRuleStatus;
  legacyId: string | null;
};

export type RateRulePage = {
  items: RateRule[];
  /** With `counts`, on the first page only (null on later keyset pages). */
  total: number | null;
  /** The cursor of the next page (after=), null on the last one: keyset pages, never OFFSET (ADR-0048). */
  next: string | null;
  pageSize: number;
  counts: { inForce: number; scheduled: number; ended: number; all: number };
};

/** "−10%", "+50,00 BRL", "700,00 BRL", in the User's language (`number` formats with the locale). */
export function adjustmentText(
  r: Pick<RateRule, "adjustment" | "amount" | "percent" | "currency">,
  number: (value: number, digits?: number) => string,
  useCategoryLabel: string,
): string {
  const sign = (v: number) => (v < 0 ? "−" : "+");
  switch (r.adjustment) {
    case "AddPercent":
      return `${sign(r.percent ?? 0)}${number(Math.abs(r.percent ?? 0), decimals(r.percent ?? 0))}%`;
    case "AddAmount":
      return `${sign(r.amount ?? 0)}${number(Math.abs(r.amount ?? 0))} ${r.currency ?? ""}`.trim();
    case "Fixed":
      return `${number(r.amount ?? 0)} ${r.currency ?? ""}`.trim();
    default:
      return useCategoryLabel;
  }
}

const decimals = (v: number) => Math.min(4, (String(v).split(".")[1] ?? "").length);
