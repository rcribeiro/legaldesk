import { type Condition, type FieldType, type SortKey, takesNoValue } from "./list-query.ts";

/**
 * The list grammar (`sort`, `f`: list-query.ts) applied in the browser to a list it already holds whole, such as a Pre-bill's
 * navigator of up to 400 sections (docs/specs/prebill-review-ux-v2.md §6 "Other grids"). The same meaning as the server's
 * in-memory ListCriteria: text ignores case and accents; a set operator matches any of the comma-separated values; nulls sort
 * last ascending. A condition on a field the list doesn't declare is ignored.
 */

/** A value a field reads from a row: text, a number, a boolean, a reference id, or null. */
export type LocalValue = string | number | boolean | null | undefined;

/** How a list reads a field from a row: its type, and the value it filters by and sorts by (a reference sorts by its name). */
export type LocalField<R> = { type: FieldType; value: (row: R) => LocalValue; sortValue?: (row: R) => LocalValue };

const plain = (text: string) => text.normalize("NFD").replace(/\p{M}/gu, "").toLowerCase();

function matches(type: FieldType, value: LocalValue, c: Condition): boolean {
  const empty = value === null || value === undefined || value === "";
  if (c.op === "empty") return empty;
  if (c.op === "notEmpty") return !empty;
  if (takesNoValue(c.op)) return true;
  const parts = c.value.split(",").map((v) => v.trim());
  if (c.op === "in" || c.op === "notIn") {
    const hit = !empty && parts.includes(String(value));
    return c.op === "in" ? hit : !hit;
  }
  if (type === "boolean") return value === (c.value === "true");
  if (type === "number") {
    if (typeof value !== "number") return false;
    const [a, b] = parts.map(Number);
    if (a === undefined || Number.isNaN(a)) return false;
    switch (c.op) {
      case "eq":
        return value === a;
      case "ne":
        return value !== a;
      case "gt":
        return value > a;
      case "gte":
        return value >= a;
      case "lt":
        return value < a;
      case "lte":
        return value <= a;
      case "between":
        return b !== undefined && !Number.isNaN(b) && value >= Math.min(a, b) && value <= Math.max(a, b);
      default:
        return false;
    }
  }
  const text = empty ? "" : plain(String(value));
  const want = plain(c.value.trim());
  switch (c.op) {
    case "contains":
      return text.includes(want);
    case "notContains":
      return !text.includes(want);
    case "startsWith":
      return text.startsWith(want);
    case "eq":
      return text === want;
    case "ne":
      return text !== want;
    default:
      return false;
  }
}

/** The rows that meet every condition (AND), in their order. */
export function filterLocal<R>(
  rows: readonly R[],
  conditions: readonly Condition[],
  fields: Record<string, LocalField<R>>,
): R[] {
  const known = conditions.filter((c) => fields[c.field]);
  if (known.length === 0) return [...rows];
  return rows.filter((row) => known.every((c) => matches(fields[c.field]!.type, fields[c.field]!.value(row), c)));
}

function compare(a: LocalValue, b: LocalValue): number {
  const aNull = a === null || a === undefined || a === "";
  const bNull = b === null || b === undefined || b === "";
  if (aNull || bNull) return aNull === bNull ? 0 : aNull ? 1 : -1; // nulls last ascending
  if (typeof a === "number" && typeof b === "number") return a - b;
  if (typeof a === "boolean" && typeof b === "boolean") return Number(a) - Number(b);
  return plain(String(a)).localeCompare(plain(String(b)), "pt-BR", { numeric: true });
}

/**
 * The rows in the order of `keys` (the column clicked, then the Shift+clicked ones), ties by `tiebreak` (the list's own order);
 * with no key, the rows as given. Descending reverses a key, nulls included (first), as the databases do.
 */
export function sortLocal<R>(
  rows: readonly R[],
  keys: readonly SortKey[],
  fields: Record<string, LocalField<R>>,
  tiebreak: (a: R, b: R) => number,
): R[] {
  const known = keys.filter((k) => fields[k.field]);
  if (known.length === 0) return [...rows];
  return [...rows].sort((a, b) => {
    for (const k of known) {
      const f = fields[k.field]!;
      const read = f.sortValue ?? f.value;
      const order = compare(read(a), read(b));
      if (order !== 0) return k.descending ? -order : order;
    }
    return tiebreak(a, b);
  });
}
