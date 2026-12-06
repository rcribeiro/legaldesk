/**
 * Integrity Findings as the API sends them (docs/specs/billing-integrity-check.md §2, §3; GET /api/billing/integrity-findings) and
 * how a finding's detail reads on the page. The detail holds ids, numbers and amounts only; this turns it into labelled parts
 * the page renders in the User's language, never raw JSON alone. Kept free of React so `node --test` runs it.
 */

export const INTEGRITY_TABS = ["open", "pending", "resolved"] as const;
export type IntegrityTab = (typeof INTEGRITY_TABS)[number];

export const CHECK_CODES = [
  "prebill-totals-sections",
  "prebill-totals-payors",
  "invoice-number-gap",
  "invoice-highest-issued",
  "invoice-live-duplicate",
  "issuance-amounts",
  "draft-invoice-mismatch",
  "entries-not-billed",
  "entries-billed-by-canceled",
  "entries-still-marking",
] as const;
export type CheckCode = (typeof CHECK_CODES)[number];

export type SubjectKind = "prebill" | "series" | "invoice" | "draft-invoice" | "issuance";

export type IntegrityFinding = {
  id: string;
  checkCode: string;
  subjectKind: string;
  subjectId: string;
  subjectNumber: number | null;
  detail: unknown;
  firstSeenAt: string;
  lastSeenAt: string;
  occurrences: number;
  confirmed: boolean;
  resolvedAt: string | null;
};

export type IntegrityRun = {
  startedAt: string;
  endedAt: string | null;
  checked: number;
  found: number;
  resolved: number;
  /** Findings over the check's caps, counted and not stored. */
  dropped: number;
  skipped: number;
};

export type IntegrityPage = {
  items: IntegrityFinding[];
  /** The cursor of the next page (after=), null on the last one: keyset pages, never OFFSET (ADR-0048). */
  next: string | null;
  counts: { open: number; pending: number; resolved: number } | null;
  /** The last run, on the first page (null before the first run, or on later pages). */
  lastRun: IntegrityRun | null;
};

export const isCheckCode = (code: string): code is CheckCode => (CHECK_CODES as readonly string[]).includes(code);

export const tabOf = (value: string | null): IntegrityTab =>
  (INTEGRITY_TABS as readonly string[]).includes(value ?? "") ? (value as IntegrityTab) : "open";

/** The page a finding's subject opens: a Pre-bill, an Invoice, the series list; a Draft Invoice shows its number only. */
export function subjectHref(kind: string, id: string): string | null {
  switch (kind) {
    case "prebill":
      return `/prebills/${id}`;
    case "invoice":
      return `/invoices/${id}`;
    case "series":
      return "/invoice-series";
    default:
      return null;
  }
}

export type Amounts = { gross: number; discounts: number; net: number };
export const AMOUNT_FIELDS = ["gross", "discounts", "net"] as const;

/** One readable part of a finding's detail; the page gives each its words and formats. */
export type DetailPart =
  /** Two copies of the same amounts side by side; `field` is the first that differs. */
  | { kind: "amounts"; against: string; stored: Amounts; sum: Amounts; field: string | null }
  /** A list of numbers (missing invoice numbers), `total` when there are more than listed. */
  | { kind: "numbers"; key: string; values: number[]; total: number }
  /** Missing numbers as ranges [from, to]; `total` is every missing number, `truncated` when more ranges than listed. */
  | { kind: "ranges"; key: string; values: [number, number][]; total: number; truncated: boolean }
  /** Ids (Time Entries), `total` when there are more than listed. */
  | { kind: "ids"; key: string; values: string[]; total: number }
  | { kind: "money"; key: string; value: number }
  | { kind: "count"; key: string; value: number }
  /** A document or position number, shown as is (no grouping). */
  | { kind: "number"; key: string; value: number }
  /** A coded value with words on the page (`problem`, `field`). */
  | { kind: "code"; key: string; value: string }
  | { kind: "id"; key: string; value: string }
  | { kind: "payors"; values: { payorPosition: number; count: number }[] }
  /** Anything the page has no words for yet: its key and value as text. */
  | { kind: "other"; key: string; value: string };

const isRecord = (v: unknown): v is Record<string, unknown> => typeof v === "object" && v !== null && !Array.isArray(v);
const isAmounts = (v: unknown): v is Amounts =>
  isRecord(v) && AMOUNT_FIELDS.every((f) => typeof v[f] === "number" || typeof v[f] === "string");
const amounts = (v: Amounts): Amounts => ({
  gross: Number(v.gross),
  discounts: Number(v.discounts),
  net: Number(v.net),
});

const MONEY_KEYS = new Set(["gross", "discounts", "net", "stored", "sum"]);
const NUMBER_KEYS = new Set(["highestIssued", "largestNumber", "nextNumber", "payorPosition", "generation", "done"]);
const ID_KEYS = new Set(["draftId", "invoiceId", "prebillId"]);
const CODE_KEYS = new Set(["problem", "field", "against"]);

/** A finding's detail as readable parts, in a stable order: amounts first, then lists, then single values. */
export function describeDetail(detail: unknown): DetailPart[] {
  if (!isRecord(detail))
    return detail === null || detail === undefined ? [] : [{ kind: "other", key: "", value: text(detail) }];
  const parts: DetailPart[] = [];
  const used = new Set<string>();
  const { stored, sum, against, field } = detail;

  if (isAmounts(stored) && isAmounts(sum)) {
    parts.push({
      kind: "amounts",
      against: typeof against === "string" ? against : "",
      stored: amounts(stored),
      sum: amounts(sum),
      field: typeof field === "string" ? field : null,
    });
    ["stored", "sum", "against", "field"].forEach((k) => used.add(k));
  }

  const count = typeof detail.count === "number" ? detail.count : null;
  if (Array.isArray(detail.missing)) {
    const values = detail.missing.filter((n): n is number => typeof n === "number");
    parts.push({ kind: "numbers", key: "missing", values, total: count ?? values.length });
    used.add("missing").add("count");
  }
  if (Array.isArray(detail.ranges)) {
    const values = detail.ranges
      .filter((r): r is [number, number] => Array.isArray(r) && r.length === 2 && r.every((n) => typeof n === "number"))
      .map(([from, to]): [number, number] => [from, to]);
    const listed = values.reduce((sum, [from, to]) => sum + (to - from + 1), 0);
    parts.push({
      kind: "ranges",
      key: "ranges",
      values,
      total: count ?? listed,
      truncated: detail.truncated === true || (count ?? listed) > listed,
    });
    // `first` is the first range's start, shown by the list.
    used.add("ranges").add("count").add("first").add("truncated");
  }
  if (Array.isArray(detail.entries)) {
    const values = detail.entries.map(text);
    parts.push({ kind: "ids", key: "entries", values, total: count ?? values.length });
    used.add("entries").add("count");
  }
  if (Array.isArray(detail.payors)) {
    parts.push({
      kind: "payors",
      values: detail.payors.filter(isRecord).map((p) => ({
        payorPosition: Number(p.payorPosition ?? p.PayorPosition),
        count: Number(p.count ?? p.Count),
      })),
    });
    used.add("payors");
  }

  for (const [key, value] of Object.entries(detail)) {
    if (used.has(key) || value === null || value === undefined) continue;
    if (CODE_KEYS.has(key) && typeof value === "string") parts.push({ kind: "code", key, value });
    else if (typeof value === "boolean") parts.push({ kind: "code", key, value: String(value) });
    else if (MONEY_KEYS.has(key) && typeof value === "number") parts.push({ kind: "money", key, value });
    else if (NUMBER_KEYS.has(key) && typeof value === "number") parts.push({ kind: "number", key, value });
    else if (key === "count" && typeof value === "number") parts.push({ kind: "count", key, value });
    else if (ID_KEYS.has(key) && typeof value === "string") parts.push({ kind: "id", key, value });
    else parts.push({ kind: "other", key, value: text(value) });
  }
  return parts;
}

function text(value: unknown): string {
  return typeof value === "string" ? value : JSON.stringify(value);
}
