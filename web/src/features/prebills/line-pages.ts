import type { GroupLayout } from "../../components/grid/grid-model.ts";

import { LINES_PAGE, LINES_PAGES_KEPT } from "./api.ts";

/**
 * Which keyset pages of lines the review grid needs (docs/specs/prebill-review-ux-v2.md §11): a section's lines are read 100 at a
 * time by its position, so a page is (section position, page number). In Todos os casos the rows in view may span several sections,
 * each with its own pages.
 */
export type LinePage = {
  key: string;
  position: number;
  page: number;
  /** The grid row of its first line. */
  start: number;
};

export function pageKey(position: number, page: number): string {
  return `${position}:${page}`;
}

/** The pages holding rows `first`–`last` of the grid, in order, each once. `positions[g]` is group g's section position. */
export function pagesInView(
  layout: GroupLayout,
  positions: readonly number[],
  first: number,
  last: number,
): LinePage[] {
  const pages: LinePage[] = [];
  const seen = new Set<string>();
  for (let index = Math.max(0, first); index <= Math.min(layout.count - 1, last); index++) {
    const slot = layout.at(index);
    if (slot?.kind !== "row") continue;
    const position = positions[slot.group]!;
    const page = Math.floor(slot.offset / LINES_PAGE);
    const key = pageKey(position, page);
    if (seen.has(key)) continue;
    seen.add(key);
    pages.push({ key, position, page, start: index - (slot.offset - page * LINES_PAGE) });
  }
  return pages;
}

/**
 * The loaded pages to keep: every page in view, then the nearest others, at most `max` in all (or as many as are in view, when more
 * sections than that show at once). Memory stays bounded by the view, never by the Pre-bill.
 */
export function pagesToKeepNear(
  loaded: readonly { key: string; start: number }[],
  inView: ReadonlySet<string>,
  first: number,
  max = LINES_PAGES_KEPT,
): Set<string> {
  const limit = Math.max(max, inView.size);
  const ordered = [...loaded].sort(
    (a, b) =>
      Number(inView.has(b.key)) - Number(inView.has(a.key)) || Math.abs(a.start - first) - Math.abs(b.start - first),
  );
  return new Set(ordered.slice(0, limit).map((p) => p.key));
}

/** At most this many lines in one read across sections (the server's page limit). */
export const CROSS_PAGE = 200;

/** One request for lines: a page of one section, or several whole small sections read together from the first one's position. */
export type LineRead =
  | {
      kind: "section";
      page: LinePage;
      /**
       * Under a filter or a view sort (`viewRead`): after the cursor the page before gave (page 0 needs none), before the cursor
       * the page after gave (a page read from the end), or the section's last page itself (`last=`).
       */
      from?: "after" | "before" | "last";
    }
  | { kind: "from"; position: number; pageSize: number; pages: LinePage[] };

/**
 * What lets a filtered section be read from its end (docs/specs/prebill-review-ux-v2.md §11 "Última página"): the cursors of the pages
 * read backwards (page → its `before` cursor, the `previous` of the page after it) and the section's last page, null when it may not
 * be read from the end (Descrição, read only forward; or a count still growing).
 */
export type ViewEnds = {
  back: ReadonlyMap<string, ReadonlyMap<number, string>>;
  lastPage: (position: number) => number | null;
};

/**
 * The next request (docs/specs/prebill-review-ux-v2.md §11), for the first page in view not loaded yet. When it is the whole of a small
 * section and the sections right after it (the next positions) are also in view and missing, they are read together in one keyset page
 * from that section's first line (`fromPosition`), up to `CROSS_PAGE` lines: Todos os casos over many one-line Matters is one request
 * per screen, not one per Matter. Section ordinals run 1..n, so the lines read are exactly those sections' lines.
 */
export function nextRead(
  wanted: readonly LinePage[],
  loaded: (key: string) => boolean,
  rowsOf: (position: number) => number,
): LineRead | null {
  const missing = wanted.filter((p) => !loaded(p.key));
  const first = missing[0];
  if (!first) return null;
  const whole = (p: LinePage) => p.page === 0 && rowsOf(p.position) > 0 && rowsOf(p.position) <= LINES_PAGE;
  if (!whole(first)) return { kind: "section", page: first };
  const run = [first];
  let lines = rowsOf(first.position);
  for (const next of missing.slice(1)) {
    const last = run[run.length - 1]!;
    if (next.position !== last.position + 1 || !whole(next) || lines + rowsOf(next.position) > CROSS_PAGE) break;
    run.push(next);
    lines += rowsOf(next.position);
  }
  return run.length === 1
    ? { kind: "section", page: first }
    : { kind: "from", position: first.position, pageSize: lines, pages: run };
}

/** A read across sections, split into the section pages it was for; a section that came back short is left out (read again alone). */
export function splitRead<L extends { matterPosition: number }>(
  items: readonly L[],
  pages: readonly LinePage[],
  rowsOf: (position: number) => number,
): Map<string, L[]> {
  const byPosition = new Map<number, L[]>();
  for (const item of items) {
    const list = byPosition.get(item.matterPosition);
    if (list) list.push(item);
    else byPosition.set(item.matterPosition, [item]);
  }
  const result = new Map<string, L[]>();
  for (const p of pages) {
    const lines = byPosition.get(p.position) ?? [];
    if (lines.length === rowsOf(p.position)) result.set(p.key, lines);
  }
  return result;
}

/**
 * The next request under a filter or a view sort (docs/specs/prebill-review-ux-v2.md §11): the matching lines have no place to seek
 * to (never OFFSET, ADR-0048), so a page is read only after the one before it, by its cursor. For the first page in view not loaded,
 * the nearest page at or before it whose cursor is known is read; the pages between come one after another as the grid asks again.
 * Never across sections. Null when nothing more can be read.
 */
export function viewRead(
  wanted: readonly LinePage[],
  loaded: (key: string) => boolean,
  cursors: ReadonlyMap<string, ReadonlyMap<number, string>>,
  ends?: ViewEnds,
): LineRead | null {
  for (const first of wanted) {
    if (loaded(first.key)) continue;
    // Forward: the nearest page at or before it whose cursor is known (page 0 needs none).
    const known = cursors.get(String(first.position));
    let page = first.page;
    while (page > 0 && !known?.has(page)) page--;
    const forward = page === first.page || !loaded(pageKey(first.position, page)) ? page : null; // loaded: it had no next
    // Backward (step 8b2b): the nearest page at or after it read from the end, or the last page itself.
    const last = ends?.lastPage(first.position) ?? null;
    let backward: number | null = null;
    let fromLast = false;
    if (last !== null && first.page <= last) {
      const backs = ends!.back.get(String(first.position));
      let q = first.page;
      while (q < last && !backs?.has(q)) q++;
      if (q === first.page || !loaded(pageKey(first.position, q))) {
        backward = q;
        fromLast = !backs?.has(q);
      }
    }
    if (forward === null && backward === null) continue;
    const back = backward !== null && (forward === null || backward - first.page < first.page - forward);
    const at = back ? backward! : forward!;
    return {
      kind: "section",
      page: {
        key: pageKey(first.position, at),
        position: first.position,
        page: at,
        start: first.start + (at - first.page) * LINES_PAGE,
      },
      from: back ? (fromLast ? "last" : "before") : "after",
    };
  }
  return null;
}
