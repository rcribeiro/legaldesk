import { useState } from "react";

import { useApiClient } from "@/api/http";

import { cursorStack, type CursorStack, type Page } from "./api";
import { useGet } from "./use-get";

/**
 * One keyset page of `path` at a time (docs/specs/prebill-review.md §4: never OFFSET), with *Anteriores* / *Próximas* as a stack of
 * cursors. `path` already carries its query; a new `path` (another sort, another Payor) starts again at the first page. `path`
 * null fetches nothing (a tab not shown, a panel closed).
 */
/** `E`: what the page carries beside its items (e.g. the Professionals summary's totals). */
export function useKeyset<T, E extends object = object>(path: string | null, version: unknown = 0) {
  const [cursors, setCursors] = useState<CursorStack>([]);
  const [base, setBase] = useState(path);
  if (base !== path) {
    setBase(path);
    setCursors([]);
  }

  const after = cursorStack.current(cursors);
  const separator = path?.includes("?") ? "&" : "?";
  const page = useGet<Page<T> & E>(
    path === null ? null : after ? `${path}${separator}after=${encodeURIComponent(after)}` : path,
    version,
  );
  return {
    page,
    /** How many pages back the first one is: the position shown is depth × page size + 1 on. */
    depth: cursors.length,
    hasPrevious: cursorStack.hasPrevious(cursors),
    hasNext: page.status === "ok" && page.data.next !== null,
    previous: () => setCursors((c) => cursorStack.previous(c)),
    next: () => {
      if (page.status === "ok") setCursors((c) => cursorStack.next(c, page.data.next));
    },
  };
}

/**
 * Pages of `path` appended as the User asks for more (*Carregar mais*): the history, a section's or a Payor's next 50. Bounded by
 * the User's clicks, each page by the server. `first`, when given, is the first page already fetched with something else.
 */
export function useAppendPages<T>(path: string | null, first?: Page<T>) {
  const api = useApiClient();
  const initial = useGet<Page<T>>(first || path === null ? null : path);
  const [more, setMore] = useState<Page<T>[]>([]);
  const [busy, setBusy] = useState(false);
  const [failed, setFailed] = useState<number | null>(null); // the HTTP status of a failed "more"
  const head = first ?? (initial.status === "ok" ? initial.data : null);
  const pages = head ? [head, ...more] : [];
  const last = pages.at(-1);
  return {
    items: pages.flatMap((p) => p.items),
    loading: busy || (!head && path !== null && initial.status === "loading"),
    error: failed !== null || initial.status === "error",
    /** The HTTP status of the failure (0: no answer), so a refused filter (400) can be told apart; null without one. */
    errorStatus: initial.status === "error" ? initial.httpStatus : failed,
    hasMore: last?.next != null,
    more: () => {
      const after = last?.next;
      if (!after || busy || path === null) return;
      setBusy(true);
      void api.get<Page<T>>(`${path}${path.includes("?") ? "&" : "?"}after=${encodeURIComponent(after)}`).then((r) => {
        setBusy(false);
        if (r.ok) setMore((m) => [...m, r.data]);
        else setFailed(r.status);
      });
    },
  };
}
