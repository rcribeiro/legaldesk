import { useCallback, useEffect, useMemo, useState } from "react";

import { useApiClient } from "@/api/http";

import { navCounts, type NavCounts, type NavRow, type NavSegment, type SectionNav } from "./api";

/** The rows of one server-filtered list (a large Pre-bill): its segment and search, the pages read so far, where to go on. */
type ServerList = { key: string; items: NavRow[]; reviewers: SectionNav["reviewers"]; next: number | null };

export type SectionNavState = {
  /** The Pre-bill's first answer (every section when it fits in one page), patched by acts and edits; null while loading. */
  nav: SectionNav | null;
  failed: boolean;
  /** More sections than one page (`NAV_PAGE`): the segments and the search go to the server, and the list grows page by page. */
  partial: boolean;
  /** On a large Pre-bill, the segment's (and search's) rows read so far, in position order; null otherwise. */
  serverRows: NavRow[] | null;
  /** The reviewers named by every row shown. */
  reviewers: SectionNav["reviewers"];
  /** The whole Pre-bill's segment counts and the User's progress. */
  counts: NavCounts | null;
  /** Whether more rows follow on the server (a large Pre-bill). */
  more: boolean;
  loadingMore: boolean;
  loadMore: () => void;
  /** Applies an answer (a section act, a line edit) to the rows in place, without reading the list again. */
  patch: (fn: (nav: SectionNav) => SectionNav) => void;
};

/**
 * The navigator's data (docs/specs/prebill-review-ux-v2.md §2.1, §11). The first `GET …/sections/nav` brings every section of a
 * Pre-bill of up to 400, and the screen then counts, sorts and searches in the browser. A larger Pre-bill answers with its first
 * page, a `next` position and the whole Pre-bill's counts: then each segment and search is asked of the server, and the list grows
 * one keyset page at a time as the User scrolls (never OFFSET, ADR-0048), so the browser holds only what was shown.
 * `version` reads everything again (after an act that the answer alone cannot describe).
 */
export function useSectionNav(
  prebillId: string,
  version: number,
  segment: NavSegment,
  search: string,
): SectionNavState {
  const api = useApiClient();
  const [nav, setNav] = useState<SectionNav | null>(null);
  const [failed, setFailed] = useState(false);
  const [list, setList] = useState<ServerList | null>(null);
  const [loadingMore, setLoadingMore] = useState(false);
  const base = `/api/prebills/${prebillId}/sections/nav`;

  const [read, setRead] = useState(0); // which server answer `nav` is (a patch keeps it)
  useEffect(() => {
    const controller = new AbortController();
    void api.get<SectionNav>(base, controller.signal).then((r) => {
      if (controller.signal.aborted) return;
      if (r.ok) {
        setNav(r.data);
        setRead((n) => n + 1);
        setFailed(false);
      } else setFailed((was) => was || r.status !== 0);
    });
    return () => controller.abort();
  }, [api, base, version]);

  const partial = (nav?.next ?? null) !== null;
  // A search waits for a pause in typing before it goes to the server.
  const [query, setQuery] = useState(search.trim());
  useEffect(() => {
    const t = setTimeout(() => setQuery(search.trim()), 300);
    return () => clearTimeout(t);
  }, [search]);
  const key = `${segment}|${query}|${read}`;
  const plainAll = segment === "all" && query === "";

  // A segment or a search on a large Pre-bill: its first page from the server.
  useEffect(() => {
    if (!partial || plainAll) return;
    const controller = new AbortController();
    const params = new URLSearchParams({ segment });
    if (query) params.set("q", query);
    void api.get<SectionNav>(`${base}?${params}`, controller.signal).then((r) => {
      if (controller.signal.aborted || !r.ok) return;
      setList({ key, items: r.data.items, reviewers: r.data.reviewers, next: r.data.next ?? null });
    });
    return () => controller.abort();
    // eslint-disable-next-line react-hooks/exhaustive-deps -- the key names segment, query and the answer read
  }, [api, base, partial, key]);

  // The list shown on a large Pre-bill: the pages read for this key, or (Todos, no search) the first answer itself.
  const current = useMemo<ServerList | null>(
    () =>
      !partial
        ? null
        : list?.key === key
          ? list
          : plainAll && nav
            ? { key, items: nav.items, reviewers: nav.reviewers, next: nav.next ?? null }
            : null,
    [partial, list, key, plainAll, nav],
  );

  const loadMore = useCallback(() => {
    if (!current || current.next === null || loadingMore) return;
    setLoadingMore(true);
    const params = new URLSearchParams({ segment, after: String(current.next) });
    if (query) params.set("q", query);
    const from = current;
    void api.get<SectionNav>(`${base}?${params}`).then((r) => {
      setLoadingMore(false);
      if (!r.ok) return;
      setList((l) => {
        const at = l?.key === from.key ? l : from;
        if (at.key !== from.key) return l;
        const known = new Set(at.reviewers.map((x) => x.id));
        return {
          ...at,
          items: [...at.items, ...r.data.items],
          reviewers: [...at.reviewers, ...r.data.reviewers.filter((x) => !known.has(x.id))],
          next: r.data.next ?? null,
        };
      });
    });
  }, [api, base, current, loadingMore, segment, query]);

  const me = nav?.me ?? null;
  const patch = useCallback(
    (fn: (nav: SectionNav) => SectionNav) => {
      setNav((n) => (n ? { ...fn(n), next: n.next, counts: n.counts } : n));
      setList((l) => (l ? { ...l, items: fn({ items: l.items, reviewers: l.reviewers, me }).items } : l));
    },
    [me],
  );

  const counts = useMemo(
    () => (!nav ? null : partial && nav.counts ? nav.counts : navCounts(nav.items)),
    [nav, partial],
  );

  return {
    nav,
    failed,
    partial,
    serverRows: current ? current.items : null,
    reviewers: current ? current.reviewers : (nav?.reviewers ?? []),
    counts,
    more: current !== null && current.next !== null,
    loadingMore,
    loadMore,
    patch,
  };
}
