/**
 * The pure rules of editing a data grid's cells (docs/specs/prebill-review-ux-v2.md §4.1, §4.4; docs/specs/ux-v2-other-screens.md §0):
 * which key starts an editor, where Tab and Enter take the focus after a save, the ↑/↓ step of a time editor, a day typed short, and
 * a combobox's matching. Kept apart from React so they run in `node --test`; the Pre-bill grid, the Timesheet and *Revisão por caso*
 * share them.
 */
import { daysIn, parseDate, type DateOrder } from "../ui/date-text.ts";

/** What a cell editor edits: a time (type-to-edit with digits, ↑/↓ step), a day (digits), text, or one of a list. */
export type CellKind = "time" | "day" | "text" | "choice";

/** Where the focus goes after a commit: the next or previous editable cell (Tab, Shift+Tab), a row down or up (Enter), or nowhere. */
export type CellMove = "next" | "prev" | "down" | "up" | "stay";

/**
 * Whether a key pressed on a focused cell starts its editor with that key typed (type-to-edit, §4.1): only digits, only on times and
 * days. Letters never do, so the one-key shortcuts (R, N, W…) stay safe.
 */
export function typesToEdit(key: string, kind: CellKind | undefined, modifiers = false): boolean {
  return !modifiers && (kind === "time" || kind === "day") && /^[0-9]$/.test(key);
}

/** The key an editor saves with, and where it moves: Tab / Shift+Tab, Enter / Shift+Enter; null for any other key. */
export function commitKey(key: string, shift: boolean): CellMove | null {
  if (key === "Tab") return shift ? "prev" : "next";
  if (key === "Enter") return shift ? "up" : "down";
  return null;
}

/**
 * The cell the focus goes to after a commit (§4.1): Tab walks the editable columns of the row in order and then the next row's first
 * one (Shift+Tab the other way); Enter goes a row down in the same column (Shift+Enter up). Rows that can't hold the focus (a group's
 * header) are stepped over; at the grid's edge the focus stays.
 */
export function nextCell(
  focus: { row: number; col: number },
  move: CellMove,
  options: { rows: number; editable: readonly number[]; focusable?: (row: number) => boolean },
): { row: number; col: number } {
  const ok = options.focusable ?? (() => true);
  const stepRow = (from: number, step: 1 | -1): number | null => {
    for (let r = from + step; r >= 0 && r < options.rows; r += step) if (ok(r)) return r;
    return null;
  };
  const cols = [...options.editable].sort((a, b) => a - b);
  switch (move) {
    case "down":
    case "up": {
      const row = stepRow(focus.row, move === "down" ? 1 : -1);
      return row === null ? focus : { row, col: focus.col };
    }
    case "next": {
      const col = cols.find((c) => c > focus.col);
      if (col !== undefined) return { row: focus.row, col };
      const row = stepRow(focus.row, 1);
      return row === null || cols.length === 0 ? focus : { row, col: cols[0]! };
    }
    case "prev": {
      const col = [...cols].reverse().find((c) => c < focus.col);
      if (col !== undefined) return { row: focus.row, col };
      const row = stepRow(focus.row, -1);
      return row === null || cols.length === 0 ? focus : { row, col: cols.at(-1)! };
    }
    default:
      return focus;
  }
}

/**
 * A time stepped by the Billing Increment (↑/↓ in a time editor, as LegalDesk 12 does): up to the next multiple above, down to the
 * one below, never under 0 nor over 24 hours. A time off the increment (a migrated 65 minutes) lands on the increment's grid.
 */
export function stepMinutes(minutes: number, increment: number, direction: 1 | -1): number {
  const step = Number.isInteger(increment) && increment >= 1 ? increment : 1;
  const whole = Math.max(0, Math.trunc(minutes));
  const next = direction > 0 ? (Math.floor(whole / step) + 1) * step : (Math.ceil(whole / step) - 1) * step;
  return Math.max(0, Math.min(24 * 60, next));
}

/**
 * The ISO day of a day typed in a cell (§3 "Data"): "15" is that day of the line's month, "15/11" (or "11/15" month first) that day and
 * month of the line's year, and a whole date as `DateInput` reads it. Null when it isn't a real day.
 */
export function parseCellDay(text: string, base: string, order: DateOrder): string | null {
  const t = text.trim();
  const [year, month] = base.split("-").map(Number) as [number, number];
  const pad = (n: number) => String(n).padStart(2, "0");
  const day = /^(\d{1,2})$/.exec(t);
  if (day) {
    const d = Number(day[1]);
    return d >= 1 && d <= daysIn(year, month) ? `${year}-${pad(month)}-${pad(d)}` : null;
  }
  const short = /^(\d{1,2})\s*[/.-]\s*(\d{1,2})$/.exec(t);
  if (short) {
    const [first, second] = [Number(short[1]), Number(short[2])];
    const [d, m] = order === "dmy" ? [first, second] : [second, first];
    return m >= 1 && m <= 12 && d >= 1 && d <= daysIn(year, m) ? `${year}-${pad(m)}-${pad(d)}` : null;
  }
  return parseDate(t, order);
}

/** One option of a combobox cell: `code` matches by prefix (initials), `hint` is shown after the label, `disabled` says why not. */
export type CellChoice = { id: string; label: string; code?: string; hint?: string; disabled?: string };

/** Lower case without accents: "Reunião" matches "reuniao". */
export function foldText(text: string): string {
  return text.normalize("NFD").replace(/\p{M}/gu, "").toLowerCase();
}

/**
 * The options a combobox shows for what was typed (§4.1): every word of the query found anywhere in the label (accents and case
 * ignored), or the code starting with it; code matches first, then in the list's order. At most `limit`, so a list of 2,000
 * Professionals renders a short list.
 */
export function matchChoices(choices: readonly CellChoice[], query: string, limit = 50): CellChoice[] {
  const q = foldText(query.trim());
  if (!q) return choices.slice(0, limit);
  const words = q.split(/\s+/);
  const byCode: CellChoice[] = [];
  const byLabel: CellChoice[] = [];
  for (const choice of choices) {
    if (choice.code && foldText(choice.code).startsWith(q)) byCode.push(choice);
    else {
      const label = foldText(`${choice.code ?? ""} ${choice.label}`);
      if (words.every((w) => label.includes(w))) byLabel.push(choice);
    }
    if (byCode.length >= limit) break;
  }
  return [...byCode, ...byLabel].slice(0, limit);
}
