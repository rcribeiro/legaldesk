/**
 * The pure rules of the data grid (docs/specs/prebill-review-ux-v2.md §2.5, §3, §4.4; docs/specs/ux-v2-other-screens.md §0): row
 * heights per density, where the focused cell goes for each navigation key, the pager's pages over keyset pages of 100, and the
 * layout of a grouped grid (a header row per group, then its rows). Kept apart from React so they are tested on their own.
 */

/** Row density, a User Preference per kind of grid: compact by default (LegalDesk 12's density or better). */
export type Density = "compact" | "normal" | "comfortable";

export const DENSITIES: readonly Density[] = ["compact", "normal", "comfortable"];

/** Row height in px per density (§3 "Densities"): 24 px at a 12 px font, 30 px at 13 px, 44 px with two lines of text. */
export const ROW_HEIGHT: Readonly<Record<Density, number>> = { compact: 24, normal: 30, comfortable: 44 };

/** The column header's and the totals row's heights, both sticky inside the grid's scroll box. */
export const HEADER_HEIGHT = 28;
export const TOTALS_HEIGHT = 26;

/** Lines per keyset page: the pager's "Página x de y" counts these (§11). */
export const GRID_PAGE = 100;

export function isDensity(value: string | undefined): value is Density {
  return value !== undefined && (DENSITIES as readonly string[]).includes(value);
}

/** The focused cell: a row of the grid (header rows included) and a visible column. */
export type CellFocus = { row: number; col: number };

/**
 * Where a navigation key moves the focused cell (§4.4 "Navigate"), or null when the key isn't one: ↑/↓ a row, ←/→ a cell,
 * Home/End the first or last cell of the row, Ctrl+Home/End the first or last row, PgUp/PgDn a screen (`pageRows`). Rows that
 * can't hold the focus (a group's header row) are stepped over in the direction of the move.
 */
export function moveCell(
  focus: CellFocus,
  key: string,
  options: { rows: number; cols: number; pageRows: number; ctrl?: boolean; focusable?: (row: number) => boolean },
): CellFocus | null {
  const { rows, cols, ctrl = false } = options;
  if (rows === 0 || cols === 0) return null;
  const lastRow = rows - 1;
  const clampRow = (row: number) => Math.max(0, Math.min(lastRow, row));
  const clampCol = (col: number) => Math.max(0, Math.min(cols - 1, col));
  const settle = (row: number, step: 1 | -1): number => {
    const ok = options.focusable ?? (() => true);
    let r = clampRow(row);
    while (!ok(r) && r + step >= 0 && r + step <= lastRow) r += step;
    if (ok(r)) return r;
    // Nothing focusable that way: look back the other way from where we stopped.
    let back = r;
    while (!ok(back) && back - step >= 0 && back - step <= lastRow) back -= step;
    return ok(back) ? back : focus.row;
  };
  const page = Math.max(1, options.pageRows);
  switch (key) {
    case "ArrowDown":
      return { row: settle(focus.row + 1, 1), col: clampCol(focus.col) };
    case "ArrowUp":
      return { row: settle(focus.row - 1, -1), col: clampCol(focus.col) };
    case "ArrowRight":
      return { row: focus.row, col: clampCol(focus.col + 1) };
    case "ArrowLeft":
      return { row: focus.row, col: clampCol(focus.col - 1) };
    case "Home":
      return ctrl ? { row: settle(0, 1), col: clampCol(focus.col) } : { row: focus.row, col: 0 };
    case "End":
      return ctrl ? { row: settle(lastRow, -1), col: clampCol(focus.col) } : { row: focus.row, col: cols - 1 };
    case "PageDown":
      return { row: settle(focus.row + page, 1), col: clampCol(focus.col) };
    case "PageUp":
      return { row: settle(focus.row - page, -1), col: clampCol(focus.col) };
    default:
      return null;
  }
}

/** The pager's page (1-based) of a line (0-based), and the number of pages of `size` lines. */
export function pagerOf(line: number, total: number, size = GRID_PAGE): { page: number; pages: number } {
  const pages = Math.max(1, Math.ceil(total / size));
  return { page: Math.min(pages, Math.floor(Math.max(0, line) / size) + 1), pages };
}

/** A typed line number ("1.207", "1207", "#12"), 1-based and within 1–total; null when it isn't one. */
export function parseLineNumber(text: string, total: number): number | null {
  const digits = text.replace(/[\s.,#]/g, "");
  if (!/^\d{1,9}$/.test(digits)) return null;
  const n = Number(digits);
  return n >= 1 && n <= total ? n : null;
}

/** What sits at a row of a grouped grid: a group's header row, or the `offset`-th row of a group (`line` counts rows from 0). */
export type GroupSlot = { kind: "group"; group: number } | { kind: "row"; group: number; offset: number; line: number };

/**
 * A grid of groups (Todos os casos, §2.1: every line of the listed sections, a header row per section). Each group has `rows`;
 * with `headers` a header row comes before each group's rows. Lookups are binary searches over prefix sums: a Pre-bill has at most
 * 500 sections, and the grid asks for each row it renders.
 */
export class GroupLayout {
  /** Row index where each group starts (its header row, or its first row without headers). */
  private readonly starts: number[];
  /** Lines before each group (header rows not counted). */
  private readonly lines: number[];
  readonly count: number;
  readonly totalLines: number;
  readonly sizes: readonly number[];
  readonly headers: boolean;

  constructor(sizes: readonly number[], headers: boolean) {
    this.sizes = sizes;
    this.headers = headers;
    this.starts = [];
    this.lines = [];
    let row = 0;
    let line = 0;
    for (const size of sizes) {
      this.starts.push(row);
      this.lines.push(line);
      row += size + (headers ? 1 : 0);
      line += size;
    }
    this.count = row;
    this.totalLines = line;
  }

  /** The group that holds row `index` (the last group starting at or before it). */
  private groupOf(index: number): number {
    let lo = 0;
    let hi = this.starts.length - 1;
    while (lo < hi) {
      const mid = (lo + hi + 1) >> 1;
      if (this.starts[mid]! <= index) lo = mid;
      else hi = mid - 1;
    }
    return lo;
  }

  at(index: number): GroupSlot | undefined {
    if (index < 0 || index >= this.count || this.starts.length === 0) return undefined;
    const group = this.groupOf(index);
    const offset = index - this.starts[group]! - (this.headers ? 1 : 0);
    if (offset < 0) return { kind: "group", group };
    return { kind: "row", group, offset, line: this.lines[group]! + offset };
  }

  /** The row index of a line (0-based, header rows not counted). */
  indexOfLine(line: number): number {
    const target = Math.max(0, Math.min(this.totalLines - 1, line));
    // The last group starting at or before the line: never an empty one, since the next group would start at the same line.
    let lo = 0;
    let hi = this.lines.length - 1;
    while (lo < hi) {
      const mid = (lo + hi + 1) >> 1;
      if (this.lines[mid]! <= target) lo = mid;
      else hi = mid - 1;
    }
    return this.starts[lo]! + (this.headers ? 1 : 0) + (target - this.lines[lo]!);
  }

  /** The line shown at row `index`: a header row counts as its group's first line (the pager's position). */
  lineAt(index: number): number {
    const slot = this.at(Math.max(0, Math.min(this.count - 1, index)));
    if (!slot) return 0;
    return slot.kind === "row" ? slot.line : Math.min(this.lines[slot.group]!, Math.max(0, this.totalLines - 1));
  }

  /** The row index of a group's header row (or its first row without headers). */
  startOf(group: number): number {
    return this.starts[group] ?? 0;
  }
}

/** One cell of the totals row: the column that owns it (its total, or none), and the columns it covers. */
export type TotalsCell = { owner: number | null; col: number; span: number };

/**
 * The totals row's cells (§2.5): each total covers its own column and the empty columns beside it on the side it grows towards
 * (a number, aligned to the end, to its left; a text to its right), so a big total (1.234.567,50 h or 987.654.321,00 over a million
 * lines) is never cut by a column sized for one line's value. Numbers claim first; a text takes what is left. A column no total
 * reaches stays an empty cell of its own.
 */
export function totalsCells(
  columns: readonly { align?: "end" | "center" }[],
  filled: (col: number) => boolean,
): TotalsCell[] {
  const owner: (number | null)[] = columns.map((_, i) => (filled(i) ? i : null));
  const claim = (from: number, step: 1 | -1) => {
    for (let j = from + step; j >= 0 && j < columns.length && owner[j] === null; j += step) owner[j] = from;
  };
  columns.forEach((c, i) => filled(i) && c.align === "end" && claim(i, -1));
  columns.forEach((c, i) => filled(i) && c.align === undefined && claim(i, 1));
  const cells: TotalsCell[] = [];
  for (let i = 0; i < columns.length; i++) {
    const last = cells.at(-1);
    if (last && owner[i] !== null && last.owner === owner[i]) last.span++;
    else cells.push({ owner: owner[i]!, col: i, span: 1 });
  }
  return cells;
}
