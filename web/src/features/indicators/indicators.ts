/** Shapes of /api/currencies, /api/exchange-rates and /api/correction-indexes (src/Platform/Indicators/Api/IndicatorsEndpoints.cs). */
export type Currency = {
  code: string;
  isoCode: string | null;
  name: string;
  symbol: string | null;
  decimals: number;
  active: boolean;
};

export type RateSource = "Ptax" | "Tenant" | "Legacy";

export type ExchangeRate = {
  id: string;
  from: string;
  to: string;
  date: string;
  rate: number;
  source: RateSource;
  bulletin: string | null;
  note: string | null;
};

export type IndexKind = "MonthlyPercent" | "AccumulatedDecreasing" | "AccumulatedIncreasing" | "Factor";

export const INDEX_KINDS: IndexKind[] = ["MonthlyPercent", "AccumulatedDecreasing", "AccumulatedIncreasing", "Factor"];

export type CorrectionIndex = {
  id: string;
  version: number;
  code: string;
  name: string;
  kind: IndexKind;
  source: "BcbSgs" | "Tenant";
  seriesCode: number | null;
  active: boolean;
};

export type IndexValue = { month: string; value: number; origin: "sgs" | "tenant" | "legacy"; note: string | null };

/**
 * A decimal typed with a comma or a point ("5,1234" or "5.1234"); null when it isn't one. `tooPrecise` when it has more than
 * 10 decimals or 15 significant digits (what a JSON number carries exactly; the server keeps 10 decimals, decision 37).
 */
export function parseDecimal(text: string): { value: number; tooPrecise: boolean } | null {
  const t = text.trim().replace(/\s/g, "");
  if (!/^-?\d+([.,]\d+)?$/.test(t)) return null;
  const [whole = "", fraction = ""] = t.replace("-", "").split(/[.,]/);
  const digits = (whole.replace(/^0+/, "") + fraction).length;
  return { value: Number(t.replace(",", ".")), tooPrecise: fraction.length > 10 || digits > 15 };
}
