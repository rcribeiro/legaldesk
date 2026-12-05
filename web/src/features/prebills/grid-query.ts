import { useCallback, useMemo } from "react";
import { useSearchParams } from "react-router";

import type { Join } from "@/components/list/sort-filter";
import {
  type Condition,
  formatCondition,
  formatSort,
  parseCondition,
  parseSort,
  type SortKey,
} from "@/components/list/list-query";

/**
 * The sort and filter of one of the review workspace's grids, kept in the address (docs/specs/prebill-review-ux-v2.md §6 "Other
 * grids"), so a link or a reload shows the same view: `<prefix>sort` and repeated `<prefix>f`, in the list grammar
 * (list-query.ts). Prefixes: `n` the navigator, `p` Profissionais, `y` the Caso tab's Payors, `l` the entries (which also keep
 * `ljoin=or` when any condition is enough, §6), and (step 8c) `g` Pagadores, `i` Instruções, `h` Histórico. Changes replace the
 * history entry.
 */
export function useGridQuery(prefix: "n" | "p" | "y" | "l" | "g" | "i" | "h") {
  const [search, setSearch] = useSearchParams();
  const sortParam = search.get(`${prefix}sort`) ?? "";
  const filterParams = search.getAll(`${prefix}f`).join("\n");
  const join: Join = search.get(`${prefix}join`) === "or" ? "or" : "and";
  const sort = useMemo(() => parseSort(sortParam), [sortParam]);
  const conditions = useMemo(
    () =>
      filterParams
        .split("\n")
        .filter(Boolean)
        .map(parseCondition)
        .filter((c): c is Condition => c !== null),
    [filterParams],
  );
  const setSort = useCallback(
    (keys: SortKey[]) =>
      setSearch(
        (current) => {
          const next = new URLSearchParams(current);
          const text = formatSort(keys);
          if (text) next.set(`${prefix}sort`, text);
          else next.delete(`${prefix}sort`);
          return next;
        },
        { replace: true },
      ),
    [prefix, setSearch],
  );
  const setConditions = useCallback(
    (list: Condition[], nextJoin?: Join) =>
      setSearch(
        (current) => {
          const next = new URLSearchParams(current);
          next.delete(`${prefix}f`);
          for (const c of list) next.append(`${prefix}f`, formatCondition(c));
          if (nextJoin === "or" && list.length > 1) next.set(`${prefix}join`, "or");
          else if (nextJoin !== undefined || list.length < 2) next.delete(`${prefix}join`);
          return next;
        },
        { replace: true },
      ),
    [prefix, setSearch],
  );
  /** Drops both the sort and the filter in one change (two separate calls would each start from the same address). */
  const clear = useCallback(
    () =>
      setSearch(
        (current) => {
          const next = new URLSearchParams(current);
          next.delete(`${prefix}sort`);
          next.delete(`${prefix}f`);
          next.delete(`${prefix}join`);
          return next;
        },
        { replace: true },
      ),
    [prefix, setSearch],
  );
  /** The pair as API parameters ("sort=…&f=…"), empty when neither is set. */
  const api = useMemo(() => {
    const out = new URLSearchParams();
    const text = formatSort(sort);
    if (text) out.set("sort", text);
    for (const c of conditions) out.append("f", formatCondition(c));
    if (join === "or" && conditions.length > 1) out.set("join", "or");
    return out.toString();
  }, [sort, conditions, join]);
  return { sort, conditions, join, setSort, setConditions, clear, api, active: api !== "" };
}
