import type { GridColumn } from "@/components/grid/data-grid";
import { cn } from "@/lib/utils";

/**
 * A grid column that can mark a changed cell (prebill-review-ux-v2 §8): `changed` gives the words for the original ("Original: 2,50 h"),
 * or undefined when the value is the original.
 */
export type ChangedColumn<T> = GridColumn<T> & { changed?: (value: T) => string | undefined };

/** A changed cell: the warning surface and a yellow corner triangle (colour is never alone: the tooltip and screen readers say it). */
const CHANGED_CELL =
  "bg-warning-surface after:pointer-events-none after:absolute after:top-0 after:right-0 after:border-t-[6px] after:border-l-[6px] after:border-t-[var(--ds-foreground-warning)] after:border-l-transparent after:content-['']";

/**
 * Turns `changed` into the grid's own cell props: the tint and corner mark, the original added to the tooltip, and the same words for
 * screen readers (with `data-changed`). Kept out of the shared grid so the entry JavaScript doesn't carry it.
 */
export function markChanged<T>({ changed, ...column }: ChangedColumn<T>): GridColumn<T> {
  if (!changed) return column;
  const { cell, cellClassName, cellTitle } = column;
  return {
    ...column,
    cellClassName: (value) => cn(cellClassName?.(value), changed(value) && CHANGED_CELL),
    cellTitle: (value) => [cellTitle?.(value), changed(value)].filter(Boolean).join(" · ") || undefined,
    cell: (value, index) => {
      const was = changed(value);
      return (
        <>
          {cell(value, index)}
          {was && <span className="sr-only" data-changed="">{` (${was})`}</span>}
        </>
      );
    },
  };
}
