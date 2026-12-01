/**
 * A Billing Arrangement history row's changes in the User's language (docs/specs/billing-arrangements.md §7, "History"). The
 * API stores them as data (`{"v":1,"items":[...],"more":n}`); rows written before that hold plain text, shown as it is. Pure,
 * so `node --test` runs it.
 */

type Span = { from: string; to: string | null } | null;
type Payor = { name: string; share: string; po: string | null };
type Item =
  | { field: "payors"; before: Payor[]; after: Payor[] }
  | { field: "coverage"; matter: string; kind: string; before: Span; after: Span }
  | { field: string; before: string; after: string };

/** The words a history line needs; `{name}` placeholders are filled here. */
export type HistoryWords = {
  /** Field labels by key: name, feeType, currency, invoiceLanguage, coverLetterLanguage, narrative, notes, payors. */
  fields: Record<string, string>;
  /** Item kinds by name (Fees, Services, Expenses, SuccessFees). */
  kinds: Record<string, string>;
  /** Language names by code (pt-BR, en, es). */
  languages: Record<string, string>;
  empty: string;
  /** "{kind} – {matter}: {before} → {after}" */
  coverage: string;
  /** "{from} em diante" */
  openFrom: string;
  /** "{from} a {to}" */
  range: string;
  /** "sem cobertura" */
  none: string;
  /** "+{count} alterações" */
  more: string;
};

export type HistoryFormat = {
  /** A decimal share ("60.00") as a percentage in the User's language ("60,00%"). */
  percent: (share: number) => string;
};

/** The lines to show, or null when the row holds plain text from before the structured format. */
export function historyLines(detail: string | null, words: HistoryWords, format: HistoryFormat): string[] | null {
  if (!detail) return [];
  // Anything unexpected (a newer format, a damaged row) falls back to the text as stored, never breaking the history.
  try {
    const parsed = JSON.parse(detail) as { v?: number; items?: Item[]; more?: number };
    if (parsed?.v !== 1 || !Array.isArray(parsed.items)) return null;
    const lines = parsed.items.map((item) => line(item, words, format));
    if (parsed.more) lines.push(fill(words.more, { count: String(parsed.more) }));
    return lines;
  } catch {
    return null;
  }
}

function line(item: Item, words: HistoryWords, format: HistoryFormat): string {
  if (item.field === "coverage" && "matter" in item) {
    return fill(words.coverage, {
      kind: words.kinds[item.kind] ?? item.kind,
      matter: item.matter,
      before: span(item.before, words),
      after: span(item.after, words),
    });
  }
  const label = words.fields[item.field] ?? item.field;
  if (item.field === "payors" && Array.isArray(item.before)) {
    const payors = item as { before: Payor[]; after: Payor[] };
    return `${label}: ${payorList(payors.before, words, format)} → ${payorList(payors.after, words, format)}`;
  }
  const plain = item as { field: string; before: string; after: string };
  const value = (v: string) => (!v ? words.empty : plain.field.endsWith("Language") ? (words.languages[v] ?? v) : v);
  return `${label}: ${value(plain.before)} → ${value(plain.after)}`;
}

function payorList(payors: Payor[], words: HistoryWords, format: HistoryFormat): string {
  if (payors.length === 0) return words.empty;
  return payors.map((p) => `${p.name} ${format.percent(Number(p.share))}${p.po ? ` (PO ${p.po})` : ""}`).join("; ");
}

/** "2026-11" → "11/2026" in every language the product speaks. */
export const monthText = (iso: string) => `${iso.slice(5, 7)}/${iso.slice(0, 4)}`;

function span(value: Span, words: HistoryWords): string {
  if (!value) return words.none;
  return value.to
    ? fill(words.range, { from: monthText(value.from), to: monthText(value.to) })
    : fill(words.openFrom, { from: monthText(value.from) });
}

function fill(template: string, values: Record<string, string>): string {
  return template.replace(/\{(\w+)\}/g, (whole, name: string) => values[name] ?? whole);
}
