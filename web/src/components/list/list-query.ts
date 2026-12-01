/**
 * How a list's sort and advanced-filter conditions live in the URL (docs/ux/list-parity.md), so a sorted, filtered list can be
 * bookmarked and shared:
 * - `sort=name,-openedOn`: the column clicked (then up to two more with Shift); "-" means descending;
 * - `f=field:operator:value`, repeated: every condition must hold; lists and ranges separate values with commas.
 * The server whitelists the fields and operators (ListFields in Tenancy.Contracts).
 */

export type FieldType = "text" | "longText" | "code" | "number" | "date" | "enum" | "boolean" | "reference";

/** A field the advanced filter offers. `options` lists the values of an enum or reference field. */
export type FilterField = {
  key: string;
  label: string;
  type: FieldType;
  options?: { value: string; label: string }[];
  /** The field may be empty, which adds "is empty" and "is not empty". */
  nullable?: boolean;
  /**
   * A reference field whose values are searched on the server (too many to list, e.g. Professionals): the panel offers a
   * search box instead of every option, and `options` holds only the labels of the values already chosen
   * (`useResolvedOptions`).
   */
  search?: (text: string) => Promise<{ value: string; label: string }[]>;
};

export type Operator =
  | "contains"
  | "notContains"
  | "startsWith"
  | "eq"
  | "ne"
  | "gt"
  | "gte"
  | "lt"
  | "lte"
  | "between"
  | "in"
  | "notIn"
  | "empty"
  | "notEmpty";

export type Condition = { field: string; op: Operator; value: string };

/** Every operator the API knows; a condition with any other is dropped, never sent. */
export const OPERATORS: readonly Operator[] = [
  "contains",
  "notContains",
  "startsWith",
  "eq",
  "ne",
  "gt",
  "gte",
  "lt",
  "lte",
  "between",
  "in",
  "notIn",
  "empty",
  "notEmpty",
];

const FIELD_NAME = /^[A-Za-z][A-Za-z0-9]{0,40}$/;

export type SortKey = { field: string; descending: boolean };

/** At most this many sort keys (the server refuses more). */
export const MAX_SORT_KEYS = 3;

const TEXT: [Operator, ...Operator[]] = ["contains", "notContains", "startsWith", "eq", "empty", "notEmpty"];
const RANGE: [Operator, ...Operator[]] = ["eq", "ne", "gt", "gte", "lt", "lte", "between"];
const SET: [Operator, ...Operator[]] = ["in", "notIn"];
const PRESENCE: Operator[] = ["empty", "notEmpty"];

/** The operators a field accepts, the same as the server's (ListField.Operators). */
export function operatorsFor(field: FilterField): [Operator, ...Operator[]] {
  switch (field.type) {
    case "text":
    case "code":
      return TEXT;
    case "longText":
      return ["contains", "notContains", "empty", "notEmpty"];
    case "number":
    case "date":
      return field.nullable ? [...RANGE, ...PRESENCE] : RANGE;
    case "enum":
      return SET;
    case "reference":
      return field.nullable ? [...SET, ...PRESENCE] : SET;
    case "boolean":
      return ["eq"];
  }
}

/** Whether the operator takes no value (empty, notEmpty). */
export const takesNoValue = (op: Operator) => op === "empty" || op === "notEmpty";

/** The sort keys in `sort`; anything that isn't a field name is dropped, and at most MAX_SORT_KEYS are kept. */
export function parseSort(sort: string): SortKey[] {
  return sort
    .split(",")
    .map((s) => s.trim())
    .filter(Boolean)
    .map((s) => (s.startsWith("-") ? { field: s.slice(1), descending: true } : { field: s, descending: false }))
    .filter((k) => FIELD_NAME.test(k.field))
    .slice(0, MAX_SORT_KEYS);
}

export function formatSort(keys: SortKey[]): string {
  return keys.map((k) => (k.descending ? `-${k.field}` : k.field)).join(",");
}

/**
 * The sort after clicking a column header. A click sorts by that column alone: ascending, then descending, then back to the
 * list's default. With Shift (`additive`), the column is added as the next key, or toggled where it already is.
 */
export function nextSort(current: SortKey[], field: string, additive: boolean, isDefault = false): SortKey[] {
  const at = current.findIndex((k) => k.field === field);
  const key = current[at];
  if (!additive) {
    if (at === 0 && key) {
      if (!key.descending) return [{ field, descending: true }];
      // Back to the default, unless this already is the default (then the other direction, so both stay reachable).
      return isDefault ? [{ field, descending: false }] : [];
    }
    return [{ field, descending: false }];
  }
  if (key) {
    return key.descending
      ? current.filter((_, i) => i !== at)
      : current.map((k, i) => (i === at ? { field, descending: true } : k));
  }
  return [...current, { field, descending: false }].slice(-MAX_SORT_KEYS);
}

/** A condition from the URL, or null when it isn't one (unknown operator, bad field name or a missing value). */
export function parseCondition(raw: string): Condition | null {
  const first = raw.indexOf(":");
  if (first < 1) return null;
  const second = raw.indexOf(":", first + 1);
  const field = raw.slice(0, first);
  const op = (second < 0 ? raw.slice(first + 1) : raw.slice(first + 1, second)) as Operator;
  const value = second < 0 ? "" : raw.slice(second + 1);
  const condition = { field, op, value };
  return FIELD_NAME.test(field) && OPERATORS.includes(op) && isComplete(condition) ? condition : null;
}

export function formatCondition(c: Condition): string {
  return takesNoValue(c.op) ? `${c.field}:${c.op}` : `${c.field}:${c.op}:${c.value}`;
}

/** Whether a condition is complete: a value (two for "between", at least one for a list) unless the operator needs none. */
export function isComplete(c: Condition): boolean {
  if (takesNoValue(c.op)) return true;
  if (c.op === "between") {
    const [from, to] = c.value.split(",");
    return !!from?.trim() && !!to?.trim();
  }
  return c.value.split(",").some((v) => v.trim() !== "");
}

/**
 * The URL after `changes` (empty string removes a key) and, when given, the new conditions. Keeps every other parameter,
 * including the repeated `f`.
 */
export function withChanges(
  params: URLSearchParams,
  changes: Record<string, string>,
  conditions?: Condition[],
): URLSearchParams {
  const next = new URLSearchParams(params);
  for (const [key, value] of Object.entries(changes)) {
    if (value === "") next.delete(key);
    else next.set(key, value);
  }
  if (conditions) {
    next.delete("f");
    for (const c of conditions) next.append("f", formatCondition(c));
  }
  return next;
}

/**
 * The `sort` and `f` parameters to pass on to the API, e.g. "&sort=-code&f=name:contains:silva": only what parses, so a
 * hand-edited URL never sends the API something it would refuse for its shape.
 */
export function apiListParams(params: URLSearchParams): string {
  const out = new URLSearchParams();
  const sort = formatSort(parseSort(params.get("sort") ?? ""));
  if (sort) out.set("sort", sort);
  for (const raw of params.getAll("f")) {
    const condition = parseCondition(raw);
    if (condition) out.append("f", formatCondition(condition));
  }
  const text = out.toString();
  return text ? `&${text}` : "";
}

/** True when a list's request was refused with 403: the User's Active Profile may not see it (no filter will help). */
export function isForbidden(state: { status: string; message?: string }): boolean {
  return state.status === "error" && !!state.message?.includes("HTTP 403");
}
