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
