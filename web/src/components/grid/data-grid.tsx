import { useVirtualizer } from "@tanstack/react-virtual";
import {
  useEffect,
  useImperativeHandle,
  useLayoutEffect,
  useRef,
  useState,
  type CSSProperties,
  type HTMLAttributes,
  type KeyboardEvent,
  type MouseEvent,
  type ReactNode,
  type Ref,
} from "react";

import { useRestoredScroll } from "@/components/list/data-page-context";
import { cn } from "@/lib/utils";

import { HEADER_HEIGHT, moveCell, ROW_HEIGHT, TOTALS_HEIGHT, type CellFocus, type Density } from "./grid-model";

/** One column of a data grid. Fixed columns have `width` px; a `flex` column takes a share of the room left, never under `width`. */
export type GridColumn<T> = {
  id: string;
  /** The header's text (abbreviated where the column is narrow: "Trab."). */
  header: ReactNode;
  /** The column's full name: the header's tooltip, and its name for screen readers when the header is abbreviated. */
  title?: string;
  width: number;
  flex?: number;
  align?: "end" | "center";
  /** Long text that may take two lines in the comfortable density (one line, cut, in the others). */
  wrap?: boolean;
  cell: (value: T, index: number) => ReactNode;
  cellClassName?: (value: T) => string | undefined;
  cellTitle?: (value: T) => string | undefined;
  /**
   * A cell whose value differs from its original (prebill-review-ux-v2 §8): the words for it ("Original: 2,50 h"), added to the cell's
   * tooltip and read by screen readers; the cell is tinted and gets a corner mark. Undefined when the value is the original.
   */
  changed?: (value: T) => string | undefined;
};

/** A changed cell: the warning surface and an amber corner triangle (colour is never alone: the tooltip and screen readers say it). */
const CHANGED_CELL =
  "bg-warning-surface after:pointer-events-none after:absolute after:top-0 after:right-0 after:border-t-[6px] after:border-l-[6px] after:border-t-[var(--ds-foreground-warning)] after:border-l-transparent after:content-['']";

/** What the grid shows at a row: a record, a group's header row (Todos os casos), or nothing yet (a skeleton while its page loads). */
export type GridSlot<T> =
  { kind: "row"; key: string; value: T } | { kind: "group"; key: string; content: ReactNode } | undefined;

export type DataGridHandle = {
  /**
   * Brings a row into view (under the sticky header, above the totals row): by the least scroll (`auto`), or as the first row on
   * screen (`start`), as a jump to a line or page does, so the pager's page is the page of the line jumped to.
   */
  scrollToRow: (index: number, align?: "auto" | "start") => void;
  focus: () => void;
  /** How many rows fit in the view: what PgUp/PgDn move. */
  pageRows: () => number;
};

export type FocusChange = { shift: boolean; ctrl: boolean; pointer: boolean };

type Props<T> = {
  /** Prefix of the cells' ids (the grid points at the focused one with aria-activedescendant). */
  id: string;
  label: string;
  columns: readonly GridColumn<T>[];
  rowCount: number;
  rowAt: (index: number) => GridSlot<T>;
  density: Density;
  focus: CellFocus;
  onFocusChange: (focus: CellFocus, how: FocusChange) => void;
  /** Called first with every key the grid itself gets (not its cells' inputs); `preventDefault()` keeps the grid from acting. */
  onKeyDown?: (event: KeyboardEvent<HTMLDivElement>) => void;
  /** The rows rendered (the visible ones and a margin): what to fetch. */
  onRange?: (first: number, last: number) => void;
  /** The rows on screen: the pager's position. */
  onView?: (top: number, bottom: number) => void;
  rowProps?: (
    value: T,
    index: number,
  ) => HTMLAttributes<HTMLDivElement> & { [data: `data-${string}`]: string | undefined };
  onRowDoubleClick?: (value: T, index: number, col: number) => void;
  /** The sticky totals row, by column id; none when absent. */
  totals?: Partial<Record<string, ReactNode>>;
  /** The totals row's Guided Tour anchor. */
  totalsTour?: string;
  /** Rows can be selected (they carry aria-selected). */
  multiselectable?: boolean;
  loadingLabel: string;
  handle?: Ref<DataGridHandle>;
  className?: string;
  "data-testid"?: string;
  "data-tour"?: string;
};

/** A cell's target that takes its own clicks: the grid doesn't take the focus from it. */
const INTERACTIVE = "button, a, input, textarea, select, [role='checkbox'], [role='combobox']";

/**
 * The v2 data grid (docs/specs/prebill-review-ux-v2.md §3, §4.1, §9; docs/specs/ux-v2-other-screens.md §0): virtualized rows (about
 * 40–60 in the DOM at any size), its own one scroll box with the column header stuck on top and the totals row at the bottom, row
 * density from the User's preference, and a spreadsheet's focus: one focused cell inside a focused row, moved by ←→↑↓, Home/End,
 * Ctrl+Home/End and PgUp/PgDn, or a click. The rows come from `rowAt`, so the screen keeps only the keyset pages near the view.
 * Columns never scroll the page sideways: on a narrow screen the grid scrolls inside its box.
 */
export function DataGrid<T>({
  id,
  label,
  columns,
  rowCount,
  rowAt,
  density,
  focus,
  onFocusChange,
  onKeyDown,
  onRange,
  onView,
  rowProps,
  onRowDoubleClick,
  totals,
  totalsTour,
  multiselectable = false,
  loadingLabel,
  handle,
  className,
  ...data
}: Props<T>) {
  const scroller = useRef<HTMLDivElement | null>(null);
  const [element, setElement] = useState<HTMLDivElement | null>(null);
  const [focused, setFocused] = useState(false);
  useRestoredScroll(element);
  const rowHeight = ROW_HEIGHT[density];
  const totalsHeight = totals ? TOTALS_HEIGHT : 0;

  // The virtualizer's functions aren't stable, which React Compiler warns about; the grid isn't memoized.
  // eslint-disable-next-line react-hooks/incompatible-library
  const virtualizer = useVirtualizer({
    count: rowCount,
    getScrollElement: () => scroller.current,
    estimateSize: () => rowHeight,
    overscan: 12,
    scrollMargin: HEADER_HEIGHT,
    scrollPaddingStart: HEADER_HEIGHT,
    scrollPaddingEnd: totalsHeight,
  });
  // A new density changes every row's height.
  useLayoutEffect(() => virtualizer.measure(), [virtualizer, rowHeight]);

  const pageRows = () => {
    const box = scroller.current;
    return box ? Math.max(1, Math.floor((box.clientHeight - HEADER_HEIGHT - totalsHeight) / rowHeight)) : 10;
  };
  useImperativeHandle(handle, () => ({
    scrollToRow: (index, align = "auto") =>
      virtualizer.scrollToIndex(Math.max(0, Math.min(rowCount - 1, index)), { align }),
    focus: () => scroller.current?.focus({ preventScroll: true }),
    pageRows,
  }));

  const items = virtualizer.getVirtualItems();
  const first = items[0]?.index ?? 0;
  const last = items.at(-1)?.index ?? -1;
  useEffect(() => {
    if (last >= first) onRange?.(first, last);
  }, [first, last, onRange]);
  // Rows have one height, so the rows on screen follow from the scroll position (the header and totals row hide the rest).
  const offset = virtualizer.scrollOffset ?? 0;
  const view = Math.max(rowHeight, (virtualizer.scrollRect?.height ?? 0) - HEADER_HEIGHT - totalsHeight);
  const top = Math.floor(offset / rowHeight);
  const bottom = Math.max(top, Math.ceil((offset + view) / rowHeight) - 1);
  useEffect(() => {
    if (rowCount > 0) onView?.(top, Math.min(bottom, rowCount - 1));
  }, [top, bottom, rowCount, onView]);

  // The focused cell stays in view sideways too (the sticky header and totals row are kept clear by scroll-padding).
  const cellId = (row: number, col: number) => `${id}-r${row}-c${col}`;
  useLayoutEffect(() => {
    document.getElementById(cellId(focus.row, focus.col))?.scrollIntoView({ block: "nearest", inline: "nearest" });
    // eslint-disable-next-line react-hooks/exhaustive-deps -- only when the focus moves
  }, [focus.row, focus.col]);

  function move(next: CellFocus, how: FocusChange) {
    onFocusChange(next, how);
    if (next.row !== focus.row) virtualizer.scrollToIndex(next.row, { align: "auto" });
  }

  function keys(event: KeyboardEvent<HTMLDivElement>) {
    if (event.target !== scroller.current) return; // a cell's input or button takes its own keys
    onKeyDown?.(event);
    if (event.defaultPrevented) return;
    const ctrl = event.ctrlKey || event.metaKey;
    if (event.altKey) return; // Alt+↓/↑ belong to the screen (next section)
    const next = moveCell(focus, event.key, {
      rows: rowCount,
      cols: columns.length,
      pageRows: pageRows(),
      ctrl,
      focusable: (row) => rowAt(row)?.kind !== "group",
    });
    if (!next) return;
    event.preventDefault();
    move(next, { shift: event.shiftKey, ctrl, pointer: false });
  }

  function pointer(event: MouseEvent<HTMLDivElement>, row: number, col: number) {
    const target = event.target as HTMLElement;
    move({ row, col }, { shift: event.shiftKey, ctrl: event.ctrlKey || event.metaKey, pointer: true });
    if (target.closest(INTERACTIVE)) return;
    // The grid takes the focus itself: the browser's own focus move would come after a cell editor the click opened, and close it.
    event.preventDefault();
    scroller.current?.focus({ preventScroll: true });
  }

  const minWidth = columns.reduce((sum, c) => sum + c.width, 0);
  const template: CSSProperties = {
    gridTemplateColumns: columns.map((c) => (c.flex ? `minmax(${c.width}px, ${c.flex}fr)` : `${c.width}px`)).join(" "),
  };
  const align = (c: GridColumn<T>) =>
    c.align === "end" ? "justify-end text-right" : c.align === "center" ? "justify-center" : "";
  const focusedSlot = rowCount > 0 ? rowAt(focus.row) : undefined;
  const active = focusedSlot?.kind === "row" ? cellId(focus.row, focus.col) : undefined;

  return (
    <div
      ref={(el) => {
        scroller.current = el;
        setElement(el);
      }}
      role="grid"
      aria-label={label}
      aria-rowcount={rowCount + 1 + (totals ? 1 : 0)}
      aria-colcount={columns.length}
      aria-activedescendant={focused ? active : undefined}
      aria-multiselectable={multiselectable || undefined}
      tabIndex={0}
      onKeyDown={keys}
      onFocus={(e) => e.target === e.currentTarget && setFocused(true)}
      onBlur={(e) => e.target === e.currentTarget && setFocused(false)}
      className={cn(
        "relative min-h-0 min-w-0 flex-1 overflow-auto rounded-sm border bg-background tabular-nums focus-visible:outline-2 focus-visible:outline-ring",
        density === "compact" ? "text-xs" : "text-[13px]",
        className,
      )}
      style={{ scrollPaddingTop: HEADER_HEIGHT, scrollPaddingBottom: totalsHeight }}
      data-density={density}
      {...data}
    >
      <div style={{ minWidth }}>
        <div role="rowgroup" className="sticky top-0 z-10 border-b bg-muted font-semibold">
          <div role="row" aria-rowindex={1} className="grid" style={{ ...template, height: HEADER_HEIGHT }}>
            {columns.map((c, i) => (
              <div
                key={c.id}
                role="columnheader"
                aria-colindex={i + 1}
                aria-label={c.title}
                title={c.title}
                className={cn("flex items-center overflow-hidden px-1.5 whitespace-nowrap", align(c))}
                data-column={c.id}
              >
                {c.header}
              </div>
            ))}
          </div>
        </div>
        <div role="rowgroup" className="relative" style={{ height: virtualizer.getTotalSize() }}>
          {items.map((item) => {
            const slot = rowAt(item.index);
            const position: CSSProperties = {
              height: rowHeight,
              transform: `translateY(${item.start - HEADER_HEIGHT}px)`,
            };
            if (!slot) {
              return (
                <div
                  key={item.key}
                  role="row"
                  aria-rowindex={item.index + 2}
                  className="absolute left-0 flex w-full items-center border-b px-1.5"
                  style={position}
                >
                  <div role="gridcell" aria-busy="true" className="h-2.5 w-full animate-pulse rounded-xs bg-muted">
                    <span className="sr-only">{loadingLabel}</span>
                  </div>
                </div>
              );
            }
            if (slot.kind === "group") {
              return (
                <div
                  key={slot.key}
                  role="row"
                  aria-rowindex={item.index + 2}
                  className="absolute left-0 flex w-full items-center border-b bg-secondary px-1.5 font-semibold text-secondary-foreground"
                  style={position}
                  data-testid="grid-group"
                >
                  <div role="gridcell" aria-colspan={columns.length} className="min-w-0 truncate">
                    {slot.content}
                  </div>
                </div>
              );
            }
            const isFocusedRow = item.index === focus.row;
            const extra = rowProps?.(slot.value, item.index) ?? {};
            return (
              <div
                key={slot.key}
                role="row"
                aria-rowindex={item.index + 2}
                {...extra}
                className={cn(
                  "absolute left-0 grid w-full border-b",
                  isFocusedRow && "shadow-[inset_0_0_0_1px_var(--primary)]",
                  extra.className,
                )}
                style={{ ...template, ...position }}
                onDoubleClick={() => onRowDoubleClick?.(slot.value, item.index, focus.col)}
              >
                {columns.map((c, col) => {
                  const isFocusedCell = isFocusedRow && col === focus.col;
                  const was = c.changed?.(slot.value);
                  const title = c.cellTitle?.(slot.value);
                  return (
                    <div
                      key={c.id}
                      id={cellId(item.index, col)}
                      role="gridcell"
                      aria-colindex={col + 1}
                      title={was ? [title, was].filter(Boolean).join(" · ") : title}
                      onMouseDown={(e) => pointer(e, item.index, col)}
                      className={cn(
                        "relative flex min-w-0 items-center overflow-hidden px-1.5 whitespace-nowrap",
                        align(c),
                        c.wrap &&
                          density === "comfortable" &&
                          "[&_[data-wrap]]:line-clamp-2 [&_[data-wrap]]:whitespace-normal",
                        isFocusedCell && focused && "outline-2 -outline-offset-2 outline-ring",
                        c.cellClassName?.(slot.value),
                        was && CHANGED_CELL,
                      )}
                      data-column={c.id}
                      data-changed={was ? "" : undefined}
                    >
                      {c.cell(slot.value, item.index)}
                      {was && <span className="sr-only">{` (${was})`}</span>}
                    </div>
                  );
                })}
              </div>
            );
          })}
        </div>
        {totals && (
          <div
            role="rowgroup"
            className="sticky bottom-0 z-10 border-t bg-muted font-semibold"
            data-testid="grid-totals"
            data-tour={totalsTour}
          >
            <div
              role="row"
              aria-rowindex={rowCount + 2}
              className="grid"
              style={{ ...template, height: TOTALS_HEIGHT }}
            >
              {columns.map((c, i) => (
                <div
                  key={c.id}
                  role="gridcell"
                  aria-colindex={i + 1}
                  className={cn("flex min-w-0 items-center overflow-hidden px-1.5 whitespace-nowrap", align(c))}
                  data-column={c.id}
                >
                  {totals[c.id]}
                </div>
              ))}
            </div>
          </div>
        )}
      </div>
    </div>
  );
}
