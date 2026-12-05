import { useCallback, useEffect, useMemo, useState } from "react";

import { type ApiProblem, useApiClient } from "@/api/http";

import { navCounts, type NavCounts, type NavRow, type NavSegment, type SectionNav } from "./api";

/** The rows of one server-filtered list (a large Pre-bill): its segment and search, the pages read so far, where to go on. */
type ServerList = {
  key: string;
  items: NavRow[];
  reviewers: SectionNav["reviewers"];
  clients: NonNullable<SectionNav["clients"]>;
  next: number | null;
  /** A sorted or filtered list goes on with the server's cursor instead of a position. */
  cursor: string | null;
};

export type SectionNavState = {
  /** The Pre-bill's first answer (every section when it fits in one page), patched by acts and edits; null while loading. */
  nav: SectionNav | null;
  failed: boolean;
  /** More sections than one page (`NAV_PAGE`): the segments and the search go to the server, and the list grows page by page. */
  partial: boolean;
  /** On a large Pre-bill, the segment's (and search's) rows read so far, in position order; null otherwise. */
  serverRows: NavRow[] | null;
  /** The reviewers and Responsible Partners named by every row shown. */
  reviewers: SectionNav["reviewers"];
  /** The Clients named by every row shown. */
  clients: NonNullable<SectionNav["clients"]>;
  /** The whole Pre-bill's segment counts and the User's progress. */
  counts: NavCounts | null;
  /**
   * The server refused this sort or filter (400, e.g. a link with a field it does not know or a cursor of another sort): its
   * message and problems, shown with "Limpar filtros" instead of an endless skeleton. Null otherwise.
   */
  refused: { message: string; problems: ApiProblem[] } | null;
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
 * `version` reads everything again (after an act that the answer alone cannot describe). `columns` is the navigator's sort and
 * filter as API parameters (`sort=…&f=…`, ux-v2 §6 "Other grids"): on a large Pre-bill the server applies them; up to 400 sections
 * the browser does (nav-query.ts) and they are not sent.
 */
export function useSectionNav(
  prebillId: string,
  version: number,
  segment: NavSegment,
  search: string,
  columns = "",
): SectionNavState {
  const api = useApiClient();
  const [nav, setNav] = useState<SectionNav | null>(null);
  const [failed, setFailed] = useState(false);
  const [list, setList] = useState<ServerList | null>(null);
  const [loadingMore, setLoadingMore] = useState(false);
  const [refusal, setRefusal] = useState<{ key: string; message: string; problems: ApiProblem[] } | null>(null);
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
  const key = `${segment}|${query}|${columns}|${read}`;
  const plainAll = segment === "all" && query === "" && columns === "";

  // A segment or a search on a large Pre-bill: its first page from the server.
  useEffect(() => {
    if (!partial || plainAll) return;
    const controller = new AbortController();
    const params = new URLSearchParams(columns);
    params.set("segment", segment);
    if (query) params.set("q", query);
    void api.get<SectionNav>(`${base}?${params}`, controller.signal).then((r) => {
      if (controller.signal.aborted) return;
      if (!r.ok) {
        if (r.status !== 0) setRefusal({ key, message: refusalMessage(r), problems: r.problems });
        return;
      }
      setList({
        key,
        items: r.data.items,
        reviewers: r.data.reviewers,
        clients: r.data.clients ?? [],
        next: r.data.next ?? null,
        cursor: r.data.cursor ?? null,
      });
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
            ? {
                key,
                items: nav.items,
                reviewers: nav.reviewers,
                clients: nav.clients ?? [],
                next: nav.next ?? null,
                cursor: null,
              }
            : null,
    [partial, list, key, plainAll, nav],
  );

  const loadMore = useCallback(() => {
    if (!current || (current.next === null && current.cursor === null) || loadingMore) return;
    setLoadingMore(true);
    const params = new URLSearchParams(columns);
    params.set("segment", segment);
    if (current.cursor !== null) params.set("cursor", current.cursor);
    else params.set("after", String(current.next));
    if (query) params.set("q", query);
    const from = current;
    void api.get<SectionNav>(`${base}?${params}`).then((r) => {
      setLoadingMore(false);
      if (!r.ok) {
        if (r.status !== 0) setRefusal({ key: from.key, message: refusalMessage(r), problems: r.problems });
        return;
      }
      setList((l) => {
        const at = l?.key === from.key ? l : from;
        if (at.key !== from.key) return l;
        const known = new Set(at.reviewers.map((x) => x.id));
        const knownClients = new Set(at.clients.map((x) => x.id));
        return {
          ...at,
          items: [...at.items, ...r.data.items],
          reviewers: [...at.reviewers, ...r.data.reviewers.filter((x) => !known.has(x.id))],
          clients: [...at.clients, ...(r.data.clients ?? []).filter((x) => !knownClients.has(x.id))],
          next: r.data.next ?? null,
          cursor: r.data.cursor ?? null,
        };
      });
    });
  }, [api, base, current, loadingMore, segment, query, columns]);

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
    clients: current ? current.clients : (nav?.clients ?? []),
    counts,
    refused: partial && refusal?.key === key ? { message: refusal.message, problems: refusal.problems } : null,
    more: refusal?.key !== key && current !== null && (current.next !== null || current.cursor !== null),
    loadingMore,
    loadMore,
    patch,
  };
}

/** "HTTP 400" / "HTTP 403" let `ListError` choose its words (a refused filter, no access); any other failure keeps the API's text. */
function refusalMessage(r: { status: number; message: string }): string {
  return r.status === 400 || r.status === 403 ? `HTTP ${r.status}` : r.message;
}
