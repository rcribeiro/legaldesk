/**
 * The shapes the Home Dashboard's visuals draw (docs/specs/home-dashboard.md §2), and the pure functions behind their text:
 * value formats, the "Outros" fold and the summaries screen readers hear. No React here, so `node --test` runs it.
 * Server shapes: Dashboard.Contracts `BarData`, `BarCategory` (keep in step).
 */
import { interpolate } from "../../i18n/locale.ts";

export type ValueUnit = "minutes" | "count" | "money";

/** The category key that carries the rest after the top 7 (Dashboard.Contracts DimensionValue.OthersKey). */
export const OTHERS_KEY = "__others__";

/** More categories than this fold into "Outros" (ADR-0040 §6). */
export const MAX_CATEGORIES = 7;

export type BarCategory = { key: string; label: string | null; value: number; link?: string | null };
export type BarData = { unit: ValueUnit; total: number; count: number | null; categories: BarCategory[] };

/** Minutes as h:mm in every language (docs/specs/home-dashboard.md §2, Formats): 990 → "16:30". */
export function clock(minutes: number): string {
  const total = Math.max(0, Math.round(minutes));
  return `${Math.floor(total / 60)}:${String(total % 60).padStart(2, "0")}`;
}

/** Minutes for summaries: 990 → "16 h 30 min", 960 → "16 h", 30 → "30 min", 0 → "0 h". */
export function spokenDuration(minutes: number): string {
  const total = Math.max(0, Math.round(minutes));
  const h = Math.floor(total / 60);
  const m = total % 60;
  if (h === 0 && m > 0) return `${m} min`;
  return m === 0 ? `${h} h` : `${h} h ${m} min`;
}

export type Formats = {
  count: (n: number) => string;
  money: (n: number) => string;
};

/** A value as it shows on screen: minutes as h:mm, counts with grouping, money with the currency. */
export function formatValue(unit: ValueUnit, value: number, f: Formats): string {
  if (unit === "minutes") return clock(value);
  if (unit === "money") return f.money(value);
  return f.count(value);
}

/** A value as a summary says it (minutes in words). */
export function spokenValue(unit: ValueUnit, value: number, f: Formats): string {
  return unit === "minutes" ? spokenDuration(value) : formatValue(unit, value, f);
}

/**
 * The browser-side fold, for data that arrives unfolded: the 7 largest categories, then one "Outros" with the rest. Order
 * is stable (value, then label, then key), so a filter never reorders equal bars. The server folds too (topN).
 */
export function fold(categories: BarCategory[], top = MAX_CATEGORIES): BarCategory[] {
  const ordered = categories
    .filter((c) => c.value !== 0)
    .sort((a, b) => b.value - a.value || (a.label ?? "").localeCompare(b.label ?? "") || a.key.localeCompare(b.key));
  if (ordered.length <= top) return ordered;
  const rest = ordered.slice(top).reduce((sum, c) => sum + c.value, 0);
  return [...ordered.slice(0, top), { key: OTHERS_KEY, label: null, value: rest }];
}

/** The label to show for a category: its own, or the language's "Outros" for the fold, or a fallback for a missing one. */
export function categoryLabel(c: BarCategory, others: string, unnamed: string): string {
  if (c.key === OTHERS_KEY) return others;
  return c.label ?? unnamed;
}

export type SummaryText = {
  /** "{title}: {first} {firstValue}, maior valor; {count} itens" */
  barSummary: string;
  /** "{title}: nada a mostrar" */
  emptySummary: string;
  others: string;
  unnamed: string;
};

/**
 * The bar chart's text alternative (role="img" aria-label and aria-describedby): the title, the largest category with its
 * value, and how many categories there are, e.g. "Horas por caso neste mês: Consultoria Fictícia 12 h 30 min, maior valor;
 * 5 casos". Categories are never told apart by colour, so the summary and the table view carry everything.
 */
export function barSummary(
  title: string,
  data: BarData,
  t: SummaryText,
  f: Formats,
  countLabel: (n: number) => string,
): string {
  const first = data.categories[0];
  if (!first) return interpolate(t.emptySummary, { title });
  const shown = data.categories.filter((c) => c.key !== OTHERS_KEY).length;
  const n = data.count ?? shown;
  return interpolate(t.barSummary, {
    title,
    first: categoryLabel(first, t.others, t.unnamed),
    firstValue: spokenValue(data.unit, first.value, f),
    count: countLabel(n),
  });
}

/** Progress against a target (the Hours Target Widget). */
export type ProgressData = {
  recordedMinutes: number;
  targetMinutes: number;
  targetToDateMinutes: number;
  status: "on-target" | "behind";
  behindMinutes: number;
  from: string;
  to: string;
};

/** Where the bar and the "to date" tick sit, as percentages of the track (the bar is capped at the full width). */
export function progressGeometry(p: Pick<ProgressData, "recordedMinutes" | "targetMinutes" | "targetToDateMinutes">) {
  if (p.targetMinutes <= 0) return { filled: p.recordedMinutes > 0 ? 100 : 0, tick: null as number | null };
  const pct = (x: number) => Math.min(100, Math.max(0, (x / p.targetMinutes) * 100));
  return { filled: pct(p.recordedMinutes), tick: pct(p.targetToDateMinutes) };
}
