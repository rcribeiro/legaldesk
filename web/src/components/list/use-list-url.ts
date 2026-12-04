import { useEffect } from "react";
import { useLocation, useSearchParams } from "react-router";

import { useI18n } from "@/i18n/i18n";

import {
  apiListParams,
  formatSort,
  parseCondition,
  parseSort,
  takesNoValue,
  withChanges,
  type Condition,
  type FilterField,
  type Operator,
  type SortKey,
} from "./list-query";
import { listMessages } from "./messages";

/**
 * A list page's state in the URL: the sort, the advanced-filter conditions and every other parameter (docs/ux/list-parity.md).
 * `defaultSort` is the API's own default order for the list (its SortByDefault), shown on the headers when the URL names none.
 * `go` changes parameters (an empty string removes one) and, when given, replaces the conditions.
 */
export function useListUrl(defaultSort = "") {
  const [params, setParams] = useSearchParams();
  const explicit = parseSort(params.get("sort") ?? "");
  const sort = explicit.length ? explicit : parseSort(defaultSort);
  const conditions = params.getAll("f").flatMap((raw) => parseCondition(raw) ?? []);
  return {
    params,
    sort,
    /** The list shows its default order (no sort in the URL). */
    isDefaultSort: explicit.length === 0,
    conditions,
    /**
     * A change that takes the list back to its first page (one that sets `page`, as the filter bar, status tabs and page size
     * do, or new conditions) also drops a keyset list's cursor, which belongs to the old filters; other changes (an open
     * record, a panel) keep the page.
     */
    go: (changes: Record<string, string>, next?: Condition[]) =>
      setParams(withChanges(params, "page" in changes || next ? { ...changes, after: "", at: "" } : changes, next)),
    /** Sorts by the keys (none, or the default's: the list's default) and goes back to the first page. */
    setSort: (keys: SortKey[]) => {
      const text = formatSort(keys);
      setParams(
        withChanges(params, {
          sort: text === formatSort(parseSort(defaultSort)) ? "" : text,
          page: "",
          after: "",
          at: "",
        }),
      );
    },
    /** Leaves only the page itself: no filters, sort, search or paging (for a link the API refuses). */
    clearAll: () => setParams(new URLSearchParams()),
    /** "&sort=…&f=…" for the API call: only what parses. */
    api: apiListParams(params),
  };
}

/** How a condition reads in a chip, e.g. "Abertura é a partir de 01/01/2024". */
export function useConditionText(fields: FilterField[]) {
  const { m, date } = useI18n(listMessages);
  const opLabel = (field: FilterField, op: Operator): string => {
    if (field.type === "date") {
      const dated: Partial<Record<Operator, string>> = {
        eq: m.opDateEq,
        ne: m.opDateNe,
        gt: m.opDateGt,
        gte: m.opDateGte,
        lt: m.opDateLt,
        lte: m.opDateLte,
      };
      if (dated[op]) return dated[op];
    }
    const labels: Record<Operator, string> = {
      contains: m.opContains,
      notContains: m.opNotContains,
      startsWith: m.opStartsWith,
      eq: m.opEq,
      ne: m.opNe,
      gt: m.opGt,
      gte: m.opGte,
      lt: m.opLt,
      lte: m.opLte,
      between: m.opBetween,
      in: m.opIn,
      notIn: m.opNotIn,
      empty: m.opEmpty,
      notEmpty: m.opNotEmpty,
    };
    return labels[op] ?? op;
  };
  const one = (field: FilterField, value: string) => {
    if (field.type === "date" && /^\d{4}-\d{2}-\d{2}$/.test(value)) return date(value);
    if (field.type === "boolean") return value === "true" ? m.yes : m.no;
    if (field.options) return field.options.find((o) => o.value === value)?.label ?? "…";
    return field.type === "text" || field.type === "longText" || field.type === "code" ? `“${value}”` : value;
  };
  const text = (c: Condition) => {
    const field = fields.find((f) => f.key === c.field);
    if (!field) return `${c.field} ${c.op} ${c.value}`;
    const values = c.value.split(",");
    const value = takesNoValue(c.op)
      ? ""
      : c.op === "between"
        ? `${one(field, values[0] ?? "")} ${m.and} ${one(field, values[1] ?? "")}`
        : c.op === "in" || c.op === "notIn"
          ? values.map((v) => one(field, v)).join(` ${m.or} `)
          : one(field, c.value);
    return `${field.label} ${opLabel(field, c.op)}${value ? ` ${value}` : ""}`;
  };
  return { text, opLabel };
}

/**
 * Keyset pages of a list kept in the URL (ADR-0048: never OFFSET): `after` is the cursor the API gave for this page and `at` the
 * place of its first row, so a link, a reload and Back from a record show the same rows. The cursors of the pages before are
 * kept in the history entry's state for *Anteriores*; a page opened from a link without them goes back to the first page.
 * Filters, sort and page size changed through `useListUrl` start again at the first page.
 *
 * The API counts (total, status tabs, sums) on the first page only: `next` keeps the first page's in the history entry, and
 * `withSummary` puts them back into a later page's answer. A page opened from a link without them asks the API to count
 * (`count=true`).
 */
export function useKeysetUrl() {
  const [params, setParams] = useSearchParams();
  const location = useLocation();
  const after = params.get("after") ?? "";
  const at = Number(params.get("at") ?? "1");
  const from = after && Number.isInteger(at) && at > 1 ? at : 1;
  const state = location.state as { cursors?: unknown; summary?: unknown; restarted?: unknown } | null;
  const cursors = Array.isArray(state?.cursors) ? state.cursors.filter((c): c is string => typeof c === "string") : [];
  const summary =
    state?.summary && typeof state.summary === "object" ? (state.summary as Record<string, unknown>) : undefined;
  return {
    /** This page's cursor ("" on the first page). */
    after,
    /** "&after=…" for the API call (with "&count=true" when the first page's counts aren't known), or nothing on the first page. */
    api: after ? `&after=${encodeURIComponent(after)}${summary ? "" : "&count=true"}` : "",
    /** A later page whose first page's counts aren't known (opened from a link): its API call should ask `count=true`. */
    needsCount: after !== "" && !summary,
    /** The first row's place (1-based). */
    from,
    hasPrevious: after !== "",
    /**
     * To the page after this one, which starts `shown` rows later; `summary` holds this page's counts (the fields the API leaves
     * null after the first page), kept for the next pages.
     */
    next: (cursor: string, shown: number, summary?: Record<string, unknown>) =>
      setParams(withChanges(params, { after: cursor, at: String(from + shown) }), {
        state: { cursors: [...cursors, after], summary },
      }),
    /** To the page before (`pageSize` rows earlier), or the first page when its cursor isn't known. */
    previous: (pageSize: number) => {
      const before = cursors.at(-1);
      const back = before === undefined ? "" : before;
      setParams(withChanges(params, { after: back, at: back ? String(Math.max(1, from - pageSize)) : "" }), {
        state: { cursors: cursors.slice(0, -1), summary },
      });
    },
    /** The answer with the counts it left null (after the first page) taken from the first page's. */
    withSummary: <T extends object>(data: T): T => {
      if (!summary) return data;
      const merged = { ...data } as Record<string, unknown>;
      for (const [key, value] of Object.entries(summary))
        if (merged[key] === null || merged[key] === undefined) merged[key] = value;
      return merged as T;
    },
    /** Back to the first page, in place of this history entry (a cursor the API no longer reads). */
    restart: () => setParams(withChanges(params, { after: "", at: "" }), { replace: true, state: { restarted: true } }),
    /** This first page replaced a page whose cursor the API refused (see `useCursorRecovery`). */
    restarted: after === "" && state?.restarted === true,
  };
}

/**
 * A cursor the API refuses (`invalid-cursor`: a bookmarked page after the list's order changed, or a tampered link) takes the
 * list back to its first page; `restarted` says so, for a notice on the page, until the User pages again.
 */
export function useCursorRecovery(
  result: { status: string; problems?: { code: string }[] },
  keyset: { after: string; restarted: boolean; restart: () => void },
) {
  const invalid =
    keyset.after !== "" &&
    result.status === "error" &&
    (result.problems ?? []).some((p) => p.code === "invalid-cursor");
  const { restart } = keyset;
  useEffect(() => {
    if (invalid) restart();
  }, [invalid, restart]);
  return { invalid, restarted: keyset.restarted };
}
