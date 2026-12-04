import { useCallback, useEffect, useId, useMemo, useRef, useState, type KeyboardEvent, type ReactNode } from "react";
import { Link } from "react-router";

import { useApiClient } from "@/api/http";
import {
  DataGrid,
  type DataGridHandle,
  type FocusChange,
  type GridColumn,
  type GridSlot,
} from "@/components/grid/data-grid";
import { GroupLayout, type CellFocus } from "@/components/grid/grid-model";
import { GridPager } from "@/components/grid/grid-pager";
import { ColumnsMenu, DensityMenu } from "@/components/grid/grid-view";
import { useGridView } from "@/components/grid/use-grid-view";
import { gridMessages } from "@/components/grid/messages";
import { DataFooter } from "@/components/list/data-page";
import { Badge } from "@/components/ui/badge";
import { Banner } from "@/components/ui/banner";
import { Button } from "@/components/ui/button";
import { useConfirm } from "@/components/ui/confirm-dialog";
import {
  DropdownMenu,
  DropdownMenuContent,
  DropdownMenuItem,
  DropdownMenuTrigger,
} from "@/components/ui/dropdown-menu";
import { Checkbox, Input } from "@/components/ui/form";
import { Icon } from "@/components/ui/icon";
import { formatDuration } from "@/features/time-entries/duration";
import { SINGLE_KEY_PREFERENCE } from "@/help/types";
import { useI18n } from "@/i18n/i18n";
import { usePreferences } from "@/shell/preferences-context";
import { intlLocaleFor } from "@/i18n/locale";
import { cn } from "@/lib/utils";

import {
  convertedValue,
  correctionOf,
  instalmentOf,
  LINES_PAGE,
  minimumOf,
  pageQuery,
  reviewStates,
  summaryPath,
  type LinesSummary,
  type NavRow,
  type PrebillLine,
  type PrebillLinePage,
} from "./api";
import { editMessages, type EditMessages } from "./edit-messages";
import { gridLineMessages, type GridLineMessages } from "./grid-messages";
import { LineEditDialog, type DialogAction } from "./line-edit-dialog";
import {
  billingReview,
  keptFields,
  MAX_SELECTION,
  parseMinutes,
  refusals,
  replaceLines,
  reviewBody,
  sectionWhyNot,
  whyNot,
  type EditContext,
  type EditValue,
  type LineEditAction,
  type ReviewEditResult,
  type WhyNot,
} from "./line-edits";
import { nextRead, pagesInView, pagesToKeepNear, pageKey, splitRead } from "./line-pages";
import { CorrectionMemory } from "./correction-memory";
import { prebillMessages, type PrebillMessages } from "./messages";
import { useGet } from "./use-get";

/** What the grid needs to edit lines (docs/specs/prebill-review.md §3.4, §3.15); without it the grid is read-only. */
export type GridEditing = {
  matterId: string;
  /** The section's `content_version` as the page read it; the grid keeps the one each save answers. */
  contentVersion: number;
  ctx: EditContext;
  /** The section's gross before a save, for the confirmation ("caso: 12.340,00 → 12.100,00"). */
  feesGross: number | null;
  /** After a save: the page reads the section and the Pre-bill again. */
  /**
   * After a save: the page reads the section and the Pre-bill again, and patches the navigator with the touched sections' totals
   * and states from the answer (none after a stale refusal: then it reads the navigator again).
   */
  onEdited: (sections?: ReviewEditResult["sections"]) => void;
};

/**
 * Which lines the grid shows: one section (its position and its rows, non-billable ones included), or Todos os casos — every line
 * of the navigator's listed sections, a header row before each (§2.1). `everything`: the list is every section of the Pre-bill.
 */
export type GridScope =
  | { kind: "section"; position: number; rows: number; code: string }
  | {
      kind: "all";
      sections: readonly NavRow[];
      everything: boolean;
      reviewerName: (id: string | null) => string | null;
      stateLabel: (row: NavRow) => string;
      hrefOf: (matterId: string) => string;
    };

/** The grid's kind for the User's preferences (density, optional columns). */
const GRID_KIND = "prebill-lines";
const OPTIONAL = ["matter", "worker", "invoiceCategory", "approval", "billingReview", "originalValue", "id"] as const;

type Category = { id: string; code: string; name: string };

/**
 * The Pre-bill review grid v2 (docs/specs/prebill-review-ux-v2.md §3, §2.5, build step 3): 14 columns at 24 px rows (compact,
 * normal or comfortable, the User's choice) plus optional columns, the marks column, the column header and the totals row stuck to
 * the grid, and the pager always on screen. Rows are virtualized and read in keyset pages of 100 per section (at most 5 kept, or as
 * many as are in view); a jump reads the page in view by its place in the section, never OFFSET. The focused cell moves as in a
 * spreadsheet (←→↑↓, Home/End, PgUp/PgDn, Ctrl+Home/End), "Ir para a linha" jumps.
 * <p>
 * With `editing` (one section the User may review), the lines are also reviewed in place as before: a checkbox per row, the toolbar
 * acting on the checked lines (or the focused one), the Billable Time and the Narrative edited in their cells, a dialog for the
 * other fields, and the keys Space, Enter, Shift+Enter, R, N, Esc and ?. Every save sends the section's version and an
 * `Idempotency-Key`, replaces the saved lines in place, and confirms or explains each refusal.
 */
export function LinesGrid({
  prebillId,
  scope,
  currency,
  amounts,
  label,
  hours,
  categories,
  version,
  editing,
}: {
  prebillId: string;
  scope: GridScope;
  currency: string;
  amounts: boolean;
  label: string;
  hours: (minutes: number) => string;
  /** The Tenant's Categories (a short list, read once by the workspace): the Cat. column's code and name. */
  categories: ReadonlyMap<string, Category>;
  /** Changes after an edit: the totals row is read again. */
  version: unknown;
  editing?: GridEditing;
}) {
  const api = useApiClient();
  const preferences = usePreferences();
  const singleKeys = preferences.values[SINGLE_KEY_PREFERENCE] !== "off";
  const { m, format, date, money, number, count, locale } = useI18n(prebillMessages);
  const { m: e } = useI18n(editMessages);
  const { m: g } = useI18n(gridLineMessages);
  const { m: gm } = useI18n(gridMessages);
  const grid = useRef<DataGridHandle>(null);
  const view = useGridView(GRID_KIND, OPTIONAL);
  const shortDate = useMemo(() => {
    const f = new Intl.DateTimeFormat(intlLocaleFor(locale, navigator.languages ?? [navigator.language]), {
      day: "2-digit",
      month: "2-digit",
      year: "2-digit",
      timeZone: "UTC",
    });
    return (iso: string) => f.format(new Date(`${iso}T00:00:00Z`));
  }, [locale]);

  // The sections in the grid, in the list's order, and the totals row's answer (which also counts each section's rows).
  const grouped = scope.kind === "all";
  const sections = useMemo(
    () => (scope.kind === "all" ? scope.sections.map((s) => s.position) : [scope.position]),
    [scope],
  );
  const summary = useGet<LinesSummary>(
    scope.kind === "all" && scope.sections.length === 0
      ? null
      : summaryPath(prebillId, scope.kind === "all" && scope.everything ? null : sections),
    version,
  );
  const rowsOf = useMemo(() => {
    const map = new Map<number, number>();
    if (summary.status === "ok") for (const s of summary.data.sections) map.set(s.position, s.rows);
    return map;
  }, [summary]);
  const sizesKey = scope.kind === "section" ? String(scope.rows) : sections.map((p) => rowsOf.get(p) ?? 0).join(",");
  const layout = useMemo(() => new GroupLayout(sizesKey.split(",").map(Number), grouped), [sizesKey, grouped]);
  const groupOfPosition = useMemo(() => new Map(sections.map((p, i) => [p, i])), [sections]);

  const [pages, setPages] = useState<ReadonlyMap<string, PrebillLine[]>>(new Map());
  const [cursors, setCursors] = useState<ReadonlyMap<string, ReadonlyMap<number, string>>>(new Map());
  const [error, setError] = useState(false);
  const loading = useRef(new Set<string>());
  const [range, setRange] = useState({ first: 0, last: -1 });
  const [viewRows, setViewRows] = useState({ top: 0, bottom: 0 });
  const [selected, setSelected] = useState<ReadonlyMap<string, PrebillLine>>(new Map());
  const [focus, setFocus] = useState<CellFocus>({ row: grouped ? 1 : 0, col: 0 });
  const [anchor, setAnchor] = useState<number | null>(null);
  const [cell, setCell] = useState<{ id: string; field: "minutes" | "narrative"; text: string } | null>(null);
  const [dialog, setDialog] = useState<DialogAction | null>(null);
  const [message, setMessage] = useState<{ text: string; error: boolean; reload?: boolean } | null>(null);
  const [busy, setBusy] = useState(false);
  const [help, setHelp] = useState(false);
  const { confirm, dialog: confirmDialog } = useConfirm();
  const [contentVersion, setContentVersion] = useState(editing?.contentVersion ?? 0);
  const [readVersion, setReadVersion] = useState(editing?.contentVersion ?? 0);
  if (editing && editing.contentVersion !== readVersion) {
    // The page read the section again: its version is the one to send from now on.
    setReadVersion(editing.contentVersion);
    setContentVersion(editing.contentVersion);
  }

  // Fetch the pages in view, one request at a time (the next render asks for what is still missing); drop the far ones. It runs
  // after every render, which is cheap: it only looks at the few pages in view. Small neighbouring sections come in one request.
  const wanted = pagesInView(layout, sections, range.first, range.last);
  useEffect(() => {
    if (error || loading.current.size > 0) return;
    const read = nextRead(
      wanted,
      (key) => pages.has(key),
      (position) => rowsOf.get(position) ?? 0,
    );
    if (!read) return;
    const keys = read.kind === "section" ? [read.page.key] : read.pages.map((p) => p.key);
    for (const key of keys) loading.current.add(key);
    const path =
      read.kind === "section"
        ? `matterPosition=${read.page.position}&pageSize=${LINES_PAGE}${pageQuery(read.page.page, cursors.get(String(read.page.position)) ?? new Map<number, string>())}`
        : `fromPosition=${read.position}&pageSize=${read.pageSize}`;
    void api.get<PrebillLinePage>(`/api/prebills/${prebillId}/lines?${path}`).then((r) => {
      for (const key of keys) loading.current.delete(key);
      if (!r.ok) {
        setError(true);
        return;
      }
      if (read.kind === "section" && r.data.next) {
        const key = String(read.page.position);
        setCursors((c) => new Map(c).set(key, new Map(c.get(key) ?? []).set(read.page.page + 1, r.data.next!)));
      }
      const got =
        read.kind === "section"
          ? new Map([[read.page.key, r.data.items]])
          : splitRead(r.data.items, read.pages, (position) => rowsOf.get(position) ?? 0);
      if (read.kind === "from" && !got.has(read.pages[0]!.key)) {
        setError(true); // the first section came back short: never ask again in a loop
        return;
      }
      setPages((p) => {
        const next = new Map([...p, ...got]);
        const startOf = (key: string) => {
          const [position, page] = key.split(":").map(Number);
          const group = groupOfPosition.get(position!) ?? 0;
          return layout.startOf(group) + (grouped ? 1 : 0) + page! * LINES_PAGE;
        };
        const keep = pagesToKeepNear(
          [...next.keys()].map((key) => ({ key, start: startOf(key) })),
          new Set(wanted.map((w) => w.key)),
          range.first,
        );
        return new Map([...next].filter(([k]) => keep.has(k)));
      });
    });
  });

  const slotAt = (index: number) => layout.at(index);
  const lineAt = (index: number): PrebillLine | undefined => {
    const slot = slotAt(index);
    if (slot?.kind !== "row") return undefined;
    const position = sections[slot.group]!;
    return pages.get(pageKey(position, Math.floor(slot.offset / LINES_PAGE)))?.[slot.offset % LINES_PAGE];
  };
  const focused = lineAt(focus.row);
  const targets = selected.size > 0 ? [...selected.values()] : focused ? [focused] : [];
  const sectionWhy = editing ? sectionWhyNot(editing.ctx) : null;
  const canEdit = editing !== undefined && !sectionWhy;

  function reasonOf(why: WhyNot | null): string | undefined {
    return why ? e[`why.${why}`] : undefined;
  }

  function refusalText(code: string, fallback: string): string {
    const known: Record<string, WhyNot> = {
      "entry-billing-reviewed": "reviewed",
      "activity-zeroes-time": "zeroes-time",
      "section-concluded": "section-concluded",
      "not-section-reviewer": "not-reviewer",
      "already-original": "not-edited",
      "review-edit-not-permitted": "no-permission",
    };
    if (known[code]) return e[`why.${known[code]}`];
    const key = `refusal.${code}` as keyof EditMessages;
    return key in e ? e[key] : fallback;
  }

  function reload() {
    loading.current.clear();
    setPages(new Map());
    setCursors(new Map());
    setSelected(new Map());
  }

  /** Sends one act; true when the dialog that asked for it may close. */
  async function act(action: LineEditAction, lines: readonly PrebillLine[], value: EditValue, actionLabel: string) {
    if (!editing || busy || lines.length === 0) return false;
    setBusy(true);
    const r = await api.post<ReviewEditResult>(
      `/api/prebills/${prebillId}/review`,
      reviewBody(action, lines, editing.matterId, contentVersion, value),
      { "Idempotency-Key": crypto.randomUUID() },
    );
    setBusy(false);
    if (!r.ok) {
      if (r.code === "stale") {
        setMessage({ text: e.stale, error: true });
        reload();
        editing.onEdited();
        return true;
      }
      const text =
        r.code === "busy"
          ? e.busy
          : r.code === "prebill-not-in-review"
            ? e.notInReview
            : r.problems[0]?.code
              ? refusalText(r.problems[0].code, r.problems[0].message)
              : r.status === 403
                ? e["why.no-permission"]
                : e.failed;
      setMessage({ text, error: true });
      return r.status !== 422;
    }
    const result = r.data;
    setPages((p) => replaceLines(p, result.lines));
    setSelected((s) =>
      s.size === 0 ? s : new Map([...s].map(([id, l]) => [id, result.lines.find((x) => x.id === id) ?? l])),
    );
    const section = result.sections[0];
    if (section) setContentVersion(section.contentVersion);
    const parts: string[] = [];
    if (result.done > 0) {
      const after = section?.feesGross ?? null;
      parts.push(
        amounts && editing.feesGross !== null && after !== null && after !== editing.feesGross
          ? format(e.savedAmount, {
              action: actionLabel,
              n: String(result.done),
              before: money(editing.feesGross, currency),
              after: money(after, currency),
            })
          : format(e.saved, { action: actionLabel, n: String(result.done) }),
      );
      if (section?.spreadPending) parts.push(e.recalculating);
    }
    const kept = keptFields(result.results);
    if (kept.lines > 0) {
      const names = kept.fields.map((f) => {
        const key = `field.${f}` as keyof EditMessages;
        return key in e ? e[key] : f;
      });
      parts.push(format(e.kept, { n: String(kept.lines), fields: names.join(", ") }));
    }
    for (const refused of refusals(result.results)) {
      parts.push(format(e.refused, { n: String(refused.count), reason: refusalText(refused.code, refused.message) }));
    }
    setMessage({ text: parts.join(" "), error: result.done === 0 });
    if (result.done > 0) editing.onEdited(result.sections);
    return result.done > 0;
  }

  const labelOf = (action: LineEditAction) => e[`action.${action}` as keyof EditMessages];

  function run(
    action: LineEditAction,
    lines: readonly PrebillLine[],
    value: EditValue = {},
    actionLabel = labelOf(action),
  ) {
    if (!editing) return;
    const why = whyNot(action, lines, editing.ctx);
    if (why) {
      setMessage({ text: e[`why.${why}`], error: true });
      return;
    }
    void act(action, lines, value, actionLabel);
  }

  /** A keyboard act on more than this many lines asks first, with the count (R and N act at once on fewer). */
  const CONFIRM_ABOVE = 50;

  async function confirmed(lines: readonly PrebillLine[], actionLabel: string): Promise<boolean> {
    if (lines.length <= CONFIRM_ABOVE) return true;
    return confirm({
      title: format(e.confirmManyTitle, { action: actionLabel, n: String(lines.length) }),
      description: e.confirmManyBody,
      confirmLabel: e.confirm,
    });
  }

  async function toggleReviewed(lines: readonly PrebillLine[]) {
    const reviewed = lines.length > 0 && lines.every((l) => billingReview(l) === "Reviewed");
    const action = reviewed ? "undo-review" : "mark-reviewed";
    if (await confirmed(lines, labelOf(action))) run(action, lines);
  }

  async function toggleBillable(lines: readonly PrebillLine[]) {
    const off = lines.length > 0 && lines.every((l) => l.state === "NonBillable");
    const actionLabel = e[off ? "action.set-billable.true" : "action.set-billable.false"];
    if (await confirmed(lines, actionLabel)) run("set-billable", lines, { billable: off }, actionLabel);
  }

  function openDialog(action: DialogAction) {
    if (!editing) return;
    const why = whyNot(action, targets, editing.ctx);
    if (why) {
      setMessage({ text: e[`why.${why}`], error: true });
      return;
    }
    setDialog(action);
  }

  function startCell(line: PrebillLine, field: "minutes" | "narrative") {
    if (!editing) return;
    const why = whyNot(field === "minutes" ? "set-billable-time" : "edit-narrative", [line], editing.ctx);
    if (why) {
      setMessage({ text: e[`why.${why}`], error: true });
      return;
    }
    setCell({
      id: line.id,
      field,
      text: field === "minutes" ? formatDuration(line.minutes ?? 0) : (line.narrative ?? ""),
    });
  }

  function endCell() {
    setCell(null);
    grid.current?.focus();
  }

  async function saveCell(line: PrebillLine) {
    if (!cell) return;
    if (cell.field === "minutes") {
      const minutes = parseMinutes(cell.text);
      if (minutes === null) {
        setMessage({ text: e["refusal.out-of-range"], error: true });
        return;
      }
      if (
        minutes !== line.minutes &&
        !(await act("set-billable-time", [line], { minutes }, labelOf("set-billable-time")))
      )
        return;
    } else {
      const text = cell.text.trim();
      if (text === "") {
        setMessage({ text: e["refusal.blank"], error: true });
        return;
      }
      if (
        text !== line.narrative &&
        !(await act("edit-narrative", [line], { narrative: text }, labelOf("edit-narrative")))
      )
        return;
    }
    endCell();
  }

  /** The selection, at most MAX_SELECTION lines (the API's limit per act); beyond it, the User is told why. */
  function choose(next: Map<string, PrebillLine>) {
    if (next.size > MAX_SELECTION) {
      setMessage({ text: e.selectionCap, error: true });
      setSelected(new Map([...next].slice(0, MAX_SELECTION)));
      return;
    }
    setSelected(next);
  }

  function toggleSelected(line: PrebillLine) {
    const copy = new Map(selected);
    if (copy.has(line.id)) copy.delete(line.id);
    else copy.set(line.id, line);
    choose(copy);
  }

  function selectRange(from: number, to: number) {
    const lines = new Map<string, PrebillLine>();
    for (let i = Math.min(from, to); i <= Math.max(from, to); i++) {
      const l = lineAt(i);
      if (l && l.kind === "Time") lines.set(l.id, l);
    }
    choose(lines);
  }

  function onFocusChange(next: CellFocus, how: FocusChange) {
    setFocus(next);
    if (!canEdit) return;
    if (how.shift && next.row !== focus.row) {
      const from = anchor ?? focus.row;
      setAnchor(from);
      selectRange(from, next.row);
    } else if (how.pointer && how.ctrl) {
      const line = lineAt(next.row);
      if (line && line.kind === "Time") toggleSelected(line);
      setAnchor(next.row);
    } else if (next.row !== focus.row) {
      setAnchor(null);
    }
  }

  // The pager's jumps (a page, a line number): the line becomes the first on screen, so the pager shows its page.
  function goToLine(line: number) {
    const row = layout.indexOfLine(line);
    setFocus((f) => ({ row, col: f.col }));
    grid.current?.scrollToRow(row, "start");
    grid.current?.focus();
  }

  // The columns: the 14 of §3 (Taxa and Valor only with amounts; the checkbox only where the User may act), then the optional ones
  // the User turned on.
  const columns = buildColumns({
    g,
    m,
    e,
    format,
    date: shortDate,
    longDate: date,
    money,
    number,
    hours,
    amounts,
    currency,
    categories,
    shown: view.shown,
    selectable: canEdit,
    matterCode: (position) =>
      scope.kind === "all" ? (scope.sections.find((s) => s.position === position)?.code ?? "") : scope.code,
    offsetOf: (index) => {
      const slot = slotAt(index);
      return slot?.kind === "row" ? slot.offset : 0;
    },
    selection: {
      has: (id) => selected.has(id),
      toggle: toggleSelected,
      disabled: !canEdit,
    },
    editable: (line) => canEdit && line.kind === "Time",
    cell,
    onStart: startCell,
    onCellText: (text) => setCell((c) => (c ? { ...c, text } : c)),
    onSave: (line) => void saveCell(line),
    onCancel: endCell,
  });
  const col = Math.min(focus.col, columns.length - 1);
  const focusOn = { row: focus.row, col };
  const columnId = columns[col]?.id;

  function onKeyDown(event: KeyboardEvent<HTMLDivElement>) {
    if (cell || dialog) return;
    const key = event.key;
    if (key === "?" && singleKeys) {
      event.preventDefault();
      setHelp((h) => !h);
    } else if (key === "Escape") {
      setSelected(new Map());
      setHelp(false);
    } else if (!canEdit || !focused || event.ctrlKey || event.metaKey || event.altKey) {
      return;
    } else if (key === " ") {
      event.preventDefault();
      if (focused.kind === "Time") toggleSelected(focused);
    } else if (key === "Enter" || key === "F2") {
      event.preventDefault();
      startCell(focused, event.shiftKey || columnId === "narrative" ? "narrative" : "minutes");
    } else if (!singleKeys) {
      return; // one-key shortcuts off (the User Preference, §13.1): the buttons still do it
    } else if (key === "r" || key === "R") {
      event.preventDefault();
      void toggleReviewed(targets);
    } else if (key === "n" || key === "N") {
      event.preventDefault();
      void toggleBillable(targets);
    }
  }

  const rowAt = (index: number): GridSlot<PrebillLine> => {
    const slot = slotAt(index);
    if (!slot) return undefined;
    if (slot.kind === "group") {
      return { kind: "group", key: `group-${sections[slot.group]}`, content: groupHeader(slot.group) };
    }
    const line = lineAt(index);
    return line ? { kind: "row", key: line.id, value: line } : undefined;
  };

  function groupHeader(group: number): ReactNode {
    if (scope.kind !== "all") return null;
    const row = scope.sections[group]!;
    const reviewer = scope.reviewerName(row.reviewerId);
    return (
      <span className="flex min-w-0 items-center gap-2">
        <Link
          to={scope.hrefOf(row.matterId)}
          className="text-[var(--ds-foreground-brand)] hover:underline"
          title={format(g.groupOpen, { code: row.code })}
          onMouseDown={(ev) => ev.stopPropagation()}
          data-testid="grid-group-open"
        >
          {row.code}
        </Link>
        <span className="truncate">{row.title}</span>
        <span className="shrink-0 font-normal text-muted-foreground">
          {" · "}
          {linesText(g, format, count, rowsOf.get(row.position) ?? 0, "group")}
          {amounts && row.net !== null && <> · {money(row.net, currency)}</>}
          {reviewer && <> · {format(g.groupReviewer, { name: reviewer })}</>}
          {" · "}
          {scope.stateLabel(row)}
        </span>
      </span>
    );
  }

  const handleRange = useCallback((first: number, last: number) => {
    setRange((r) => (r.first === first && r.last === last ? r : { first, last }));
  }, []);
  const handleView = useCallback((top: number, bottom: number) => {
    setViewRows((v) => (v.top === top && v.bottom === bottom ? v : { top, bottom }));
  }, []);

  const summaryData = summary.status === "ok" ? summary.data : null;
  const totals: Partial<Record<string, ReactNode>> = summaryData
    ? {
        billedAs: (
          <span data-testid="grid-totals-lines">
            {grouped
              ? format(g.totalsLinesInMatters, {
                  lines: linesText(g, format, count, summaryData.rows, "totals"),
                  matters:
                    sections.length === 1 ? g.totalsMattersOne : format(g.totalsMatters, { k: count(sections.length) }),
                })
              : linesText(g, format, count, summaryData.rows, "totals")}
          </span>
        ),
        narrative: (
          <span className="w-full text-right font-normal text-muted-foreground" title={g.totalsHint}>
            {g.totalsHint}
          </span>
        ),
        billable: <span data-testid="grid-totals-billable">{hours(summaryData.minutes)}</span>,
        value: summaryData.value !== null && (
          // The amount with its currency for screen readers and the tooltip; the column header already says it on screen.
          <span title={money(summaryData.value, currency)}>
            <span aria-hidden="true" data-testid="grid-totals-value">
              {number(summaryData.value, 2)}
            </span>
            <span className="sr-only">{money(summaryData.value, currency)}</span>
          </span>
        ),
      }
    : {
        billedAs: (
          <span className="font-normal text-muted-foreground">
            {summary.status === "error" ? g.totalsUnavailable : g.totalsLoading}
          </span>
        ),
      };

  const loadingRows = grouped && summary.status !== "ok";
  if (scope.kind === "all" && scope.sections.length === 0) {
    return <p className="text-sm text-muted-foreground">{g.allLinesEmpty}</p>;
  }
  if (scope.kind === "section" && scope.rows === 0)
    return <p className="text-sm text-muted-foreground">{m.linesEmpty}</p>;
  if (error || (grouped && summary.status === "error")) {
    return (
      <p role="alert" className="flex flex-wrap items-center gap-2 text-sm text-destructive">
        {m.linesError}
        <Button
          variant="outline"
          size="sm"
          onClick={() => {
            loading.current.clear();
            setError(false);
          }}
        >
          <Icon name="refresh" size="sm" /> {m.retry}
        </Button>
      </p>
    );
  }

  const whyOf = (action: LineEditAction) =>
    editing ? (busy ? undefined : reasonOf(whyNot(action, targets, editing.ctx))) : undefined;
  const focusedSlot = slotAt(focus.row);
  const shortcuts = canEdit
    ? (["move", "cells", "select", "time", "narrative", "reviewed", "billable", "cancel", "help"] as const)
    : (["move", "cells", "help"] as const);

  return (
    <div className="flex min-h-0 min-w-0 flex-1 flex-col gap-1.5">
      {confirmDialog}
      <div className="flex shrink-0 flex-wrap items-center gap-2" data-tour="lines-toolbar">
        {editing && sectionWhy && (
          <p className="text-xs text-muted-foreground" data-testid="lines-read-only">
            {format(e.readOnly, { why: e[`why.${sectionWhy}`] })}
          </p>
        )}
        {!editing && (
          <p className="text-xs text-muted-foreground" data-testid="lines-read-only">
            {g.allLinesReadOnly}
          </p>
        )}
        {canEdit && editing && (
          <div role="toolbar" aria-label={e.toolbar} className="flex flex-wrap items-center gap-2">
            <span className="text-xs text-muted-foreground" data-testid="lines-selected">
              {selected.size > 0 ? format(e.selected, { n: String(selected.size) }) : e.focusedLine}
            </span>
            <ActButton
              text={e["action.mark-reviewed"]}
              icon="task_alt"
              busy={busy}
              why={whyOf("mark-reviewed")}
              onClick={() => void toggleReviewed(targets)}
              testId="line-mark-reviewed"
            />
            <ActButton
              text={e["action.zero"]}
              icon="timer_off"
              busy={busy}
              why={whyOf("set-billable-time")}
              onClick={() => run("set-billable-time", targets, { minutes: 0 }, e["action.zero"])}
              testId="line-zero"
            />
            <ActButton
              text={
                targets.length > 0 && targets.every((l) => l.state === "NonBillable")
                  ? e["action.set-billable.true"]
                  : e["action.set-billable.false"]
              }
              icon="money_off"
              busy={busy}
              why={whyOf("set-billable")}
              onClick={() => void toggleBillable(targets)}
              testId="line-billable"
            />
            <span data-tour="lines-more">
              <DropdownMenu>
                <DropdownMenuTrigger asChild>
                  <Button variant="outline" size="sm" disabled={busy} data-testid="line-more">
                    <Icon name="more_horiz" size="sm" /> {e.more}
                  </Button>
                </DropdownMenuTrigger>
                <DropdownMenuContent>
                  {(
                    [
                      "set-billable-time",
                      "edit-narrative",
                      "set-productive-time",
                      "set-day",
                      "set-activity-type",
                      "set-billed-as",
                    ] as const
                  ).map((action) => {
                    const why = reasonOf(whyNot(action, targets, editing.ctx));
                    return (
                      <DropdownMenuItem
                        key={action}
                        disabled={why !== undefined}
                        reason={why}
                        onSelect={() => openDialog(action)}
                        data-testid={`line-${action}`}
                      >
                        {labelOf(action)}
                      </DropdownMenuItem>
                    );
                  })}
                  <DropdownMenuItem
                    disabled={whyNot("undo-review", targets, editing.ctx) !== null}
                    reason={reasonOf(whyNot("undo-review", targets, editing.ctx))}
                    onSelect={() => run("undo-review", targets)}
                    data-testid="line-undo-review"
                  >
                    {labelOf("undo-review")}
                  </DropdownMenuItem>
                  <DropdownMenuItem
                    disabled={whyNot("restore-original", targets, editing.ctx) !== null}
                    reason={reasonOf(whyNot("restore-original", targets, editing.ctx))}
                    onSelect={() => run("restore-original", targets)}
                    data-testid="line-restore-original"
                  >
                    {labelOf("restore-original")}
                  </DropdownMenuItem>
                </DropdownMenuContent>
              </DropdownMenu>
            </span>
            {selected.size > 0 && (
              <Button variant="ghost" size="sm" onClick={() => setSelected(new Map())}>
                {e.clearSelection}
              </Button>
            )}
          </div>
        )}
        <div className="ml-auto flex items-center gap-1">
          <DensityMenu density={view.density} onChange={view.setDensity} tour="lines-density" />
          <ColumnsMenu
            columns={OPTIONAL.filter((c) => amounts || c !== "originalValue").map((c) => ({
              id: c,
              label: g[`col.${c}`],
            }))}
            shown={view.shown}
            onToggle={view.toggle}
            tour="lines-columns"
          />
          <Button
            variant="ghost"
            size="sm"
            aria-expanded={help}
            aria-controls="lines-shortcuts"
            onClick={() => setHelp((h) => !h)}
            data-tour="lines-shortcuts"
          >
            <Icon name="keyboard" size="sm" /> <span className="hidden xl:inline">{e.shortcuts}</span>
          </Button>
        </div>
      </div>
      {message && (
        <div role="status" className="shrink-0" data-testid="lines-message">
          <Banner error={message.error}>{message.text}</Banner>
        </div>
      )}
      {help && (
        <ul
          id="lines-shortcuts"
          className="shrink-0 list-disc pl-6 text-xs text-muted-foreground"
          data-testid="lines-shortcuts"
        >
          {shortcuts.map((k) => (
            <li key={k}>{e[`shortcut.${k}`]}</li>
          ))}
        </ul>
      )}
      {loadingRows ? (
        <p className="text-sm text-muted-foreground" aria-busy>
          {gm.loadingRow}
        </p>
      ) : (
        <DataGrid
          id={`lines-${prebillId}`}
          label={label}
          columns={columns}
          rowCount={layout.count}
          rowAt={rowAt}
          density={view.density}
          focus={focusOn}
          onFocusChange={onFocusChange}
          onKeyDown={onKeyDown}
          onRange={handleRange}
          onView={handleView}
          rowProps={(line) => ({
            "data-testid": "prebill-line",
            "data-state": line.state,
            "aria-selected": canEdit ? selected.has(line.id) : undefined,
            className: cn(
              line.edited && "border-l-[3px] border-l-[var(--ds-foreground-warning)]",
              selected.has(line.id) && "bg-secondary",
              editing && sectionWhy && "text-muted-foreground",
            ),
          })}
          onRowDoubleClick={(line, _index, at) => {
            if (columns[at]?.id === "narrative") startCell(line, "narrative");
            else if (columns[at]?.id === "billable") startCell(line, "minutes");
          }}
          totals={totals}
          totalsTour="lines-totals"
          multiselectable={canEdit}
          loadingLabel={m.loadingLines}
          handle={grid}
          data-testid="prebill-lines"
          data-tour="lines-grid"
        />
      )}
      <p className="shrink-0 text-xs text-muted-foreground">{canEdit ? e.editHint : m.gridHelp}</p>
      {/* Where the view is, always on screen in the page's footer. */}
      {layout.totalLines > 0 && (
        <DataFooter>
          <GridPager
            total={layout.totalLines}
            top={layout.lineAt(viewRows.top)}
            bottom={layout.lineAt(viewRows.bottom)}
            focusedLine={focusedSlot?.kind === "row" ? focusedSlot.line : null}
            rangeText={(from, to, total) => format(g.range, { from, to, total })}
            onGo={goToLine}
            tour="lines-pager"
          />
        </DataFooter>
      )}
      {dialog && editing && (
        <LineEditDialog
          action={dialog}
          lines={targets}
          onClose={() => setDialog(null)}
          onSubmit={(value) => act(dialog, targets, value, labelOf(dialog))}
        />
      )}
      {message?.reload && (
        <Button variant="outline" size="sm" onClick={reload}>
          {e.reload}
        </Button>
      )}
    </div>
  );
}

/** A toolbar act; disabled, it says why (as a tooltip and to screen readers). */
function ActButton({
  text,
  icon,
  busy,
  why,
  onClick,
  testId,
}: {
  text: string;
  icon: string;
  busy: boolean;
  why: string | undefined;
  onClick: () => void;
  testId: string;
}) {
  const whyId = useId();
  return (
    <>
      <Button
        variant="outline"
        size="sm"
        disabled={busy || why !== undefined}
        title={why}
        aria-describedby={why ? whyId : undefined}
        onClick={onClick}
        data-testid={testId}
      >
        <Icon name={icon} size="sm" /> {text}
      </Button>
      {why && (
        <span id={whyId} hidden>
          {why}
        </span>
      )}
    </>
  );
}

type ColumnContext = {
  g: GridLineMessages;
  m: PrebillMessages;
  e: EditMessages;
  format: (text: string, values: Record<string, string>) => string;
  date: (iso: string) => string;
  longDate: (iso: string) => string;
  money: (value: number, currency: string) => string;
  number: (value: number, digits?: number) => string;
  hours: (minutes: number) => string;
  amounts: boolean;
  currency: string;
  categories: ReadonlyMap<string, Category>;
  shown: ReadonlySet<string>;
  selectable: boolean;
  matterCode: (position: number) => string;
  offsetOf: (index: number) => number;
  selection: { has: (id: string) => boolean; toggle: (line: PrebillLine) => void; disabled: boolean };
  editable: (line: PrebillLine) => boolean;
  cell: { id: string; field: "minutes" | "narrative"; text: string } | null;
  onStart: (line: PrebillLine, field: "minutes" | "narrative") => void;
  onCellText: (text: string) => void;
  onSave: (line: PrebillLine) => void;
  onCancel: () => void;
};

const struck = (line: PrebillLine) => (line.state === "NonBillable" ? "line-through text-muted-foreground" : undefined);

/** The grid's columns in the order of §3, with the optional ones the User turned on. */
function buildColumns(c: ColumnContext): GridColumn<PrebillLine>[] {
  const { g, m, e, format, hours, money, number } = c;
  const lineCurrency = (line: PrebillLine) => line.rateCurrency ?? c.currency;
  const original = (line: PrebillLine) =>
    line.edited && line.originalMinutes !== undefined
      ? line.originalValue !== null && c.amounts
        ? format(e.originalHint, {
            minutes: line.originalMinutes === null ? e.followsWorked : hours(line.originalMinutes),
            value: money(line.originalValue, lineCurrency(line)),
          })
        : format(e.originalHintNoValue, {
            minutes: line.originalMinutes === null ? e.followsWorked : hours(line.originalMinutes),
          })
      : undefined;
  const editorKeys = (line: PrebillLine) => (event: KeyboardEvent<HTMLInputElement>) => {
    if (event.key === "Enter") {
      event.preventDefault();
      c.onSave(line);
    } else if (event.key === "Escape") {
      event.preventDefault();
      c.onCancel();
    }
  };
  const time = (minutes: number | null) => (minutes === null ? "" : hours(minutes));

  const columns: (GridColumn<PrebillLine> | false)[] = [
    c.selectable && {
      id: "sel",
      header: <span className="sr-only">{g["col.sel"]}</span>,
      title: g["col.sel"],
      width: 26,
      align: "center",
      cell: (line) => (
        <Checkbox
          aria-label={format(e.selectLine, { day: c.longDate(line.day) })}
          checked={c.selection.has(line.id)}
          disabled={c.selection.disabled || line.kind !== "Time"}
          onChange={() => c.selection.toggle(line)}
          className="size-3.5"
          data-testid="line-select"
        />
      ),
    },
    {
      id: "ord",
      header: g["col.ord"],
      title: g["col.ord.title"],
      width: 44,
      align: "end",
      cell: (_line, index) => <span className="text-muted-foreground">{c.offsetOf(index) + 1}</span>,
    },
    {
      id: "marks",
      header: <span aria-hidden>●</span>,
      title: g["col.marks.title"],
      width: 34,
      align: "center",
      cell: (line) => (
        <span className="flex gap-0.5">
          {line.edited && (
            <span
              className="text-[var(--ds-foreground-warning)]"
              title={[g.markEdited, original(line)].filter(Boolean).join(" · ")}
              data-testid="line-edited"
            >
              <span aria-hidden>●</span>
              <span className="sr-only">{g.markEdited}</span>
            </span>
          )}
          {reviewStates(line.reviewState).billingReview === "Reviewed" && (
            <span className="font-bold text-success" title={g.markReviewed} data-testid="line-reviewed">
              <span aria-hidden>✓</span>
              <span className="sr-only">{g.markReviewed}</span>
            </span>
          )}
        </span>
      ),
    },
    c.shown.has("matter") && {
      id: "matter",
      header: g["col.matter"],
      width: 90,
      cell: (line) => <span className="truncate">{c.matterCode(line.matterPosition)}</span>,
    },
    {
      id: "day",
      header: g["col.day"],
      width: 62,
      cell: (line) => c.date(line.day),
      cellTitle: (line) => c.longDate(line.day),
    },
    {
      id: "billedAs",
      header: g["col.billedAs"],
      title: g["col.billedAs.title"],
      width: 118,
      flex: 1,
      cell: (line) => {
        if (!line.billedAs) return "";
        const [initials, ...rest] = line.billedAs.split(" · ");
        const other = line.workedBy && line.professionalId && line.professionalId !== line.billedAsId;
        return (
          <span className="truncate">
            <b>{initials}</b> {rest.join(" · ")}
            {other && (
              <span className="ml-1 text-[10px] text-muted-foreground" data-testid="line-worked-by">
                {format(g.workedBy, { initials: line.workedBy!.split(" · ")[0]! })}
              </span>
            )}
          </span>
        );
      },
      cellTitle: (line) =>
        line.billedAs && line.workedBy && line.professionalId !== line.billedAsId
          ? format(g.workedByTitle, { billedAs: line.billedAs, worker: line.workedBy })
          : (line.billedAs ?? undefined),
    },
    {
      id: "cat",
      header: g["col.cat"],
      title: g["col.cat.title"],
      width: 50,
      cell: (line) => (line.categoryId ? (c.categories.get(line.categoryId)?.code ?? "") : ""),
      cellTitle: (line) => (line.categoryId ? c.categories.get(line.categoryId)?.name : undefined),
    },
    {
      id: "activity",
      header: g["col.activity"],
      width: 118,
      flex: 1,
      cell: (line) => <span className="truncate">{line.activityType ?? ""}</span>,
      cellTitle: (line) => line.activityType ?? undefined,
    },
    {
      id: "narrative",
      header: g["col.narrative"],
      width: 170,
      flex: 2,
      wrap: true,
      cellClassName: struck,
      cell: (line) => {
        const text = line.kind === "Time" ? (line.narrative ?? "") : kindLabel(line, m, format, c.longDate);
        const correction = c.amounts ? correctionOf(line.instalment) : null;
        if (c.cell?.id === line.id && c.cell.field === "narrative") {
          return (
            <Input
              aria-label={format(e.editNarrativeLabel, { day: c.longDate(line.day) })}
              className="h-full rounded-none px-1 text-xs"
              value={c.cell.text}
              maxLength={4000}
              autoFocus
              onChange={(ev) => c.onCellText(ev.target.value)}
              onKeyDown={editorKeys(line)}
              onBlur={c.onCancel}
            />
          );
        }
        return c.editable(line) ? (
          <button
            type="button"
            className="w-full min-w-0 text-left hover:underline"
            onClick={() => c.onStart(line, "narrative")}
            data-testid="line-narrative"
          >
            <span data-wrap className="block truncate">
              {text || "—"}
            </span>
          </button>
        ) : (
          <span className="flex min-w-0 items-center gap-1">
            <span data-wrap className="block min-w-0 truncate">
              {text}
            </span>
            {correction && (
              <CorrectionMemory correction={correction} currency={correction.currency ?? lineCurrency(line)} />
            )}
          </span>
        );
      },
      cellTitle: (line) => (line.kind === "Time" ? (line.narrative ?? undefined) : undefined),
    },
    {
      id: "worked",
      header: g["col.worked"],
      title: g["col.worked.title"],
      width: 50,
      align: "end",
      cell: (line) => time(line.workedMinutes),
    },
    {
      id: "billable",
      header: g["col.billable"],
      title: g["col.billable.title"],
      width: 58,
      align: "end",
      cellClassName: struck,
      cell: (line) => {
        if (c.cell?.id === line.id && c.cell.field === "minutes") {
          return (
            <Input
              aria-label={format(e.editMinutesLabel, { day: c.longDate(line.day) })}
              className="h-full rounded-none px-1 text-right text-xs"
              value={c.cell.text}
              autoFocus
              inputMode="decimal"
              onChange={(ev) => c.onCellText(ev.target.value)}
              onKeyDown={editorKeys(line)}
              onBlur={c.onCancel}
            />
          );
        }
        const above = line.minutes !== null && line.workedMinutes !== null && line.minutes > line.workedMinutes;
        const shown = (
          <>
            {above && (
              <span aria-hidden className="text-destructive">
                ▲
              </span>
            )}
            {line.minutes === null ? "—" : hours(line.minutes)}
          </>
        );
        return c.editable(line) ? (
          <button
            type="button"
            className={cn("w-full text-right hover:underline", above && "font-semibold text-destructive")}
            onClick={() => c.onStart(line, "minutes")}
            data-testid="line-minutes"
          >
            {line.minutes === null ? "—" : hours(line.minutes)}
          </button>
        ) : (
          <span className={cn(above && "font-semibold text-destructive")}>{shown}</span>
        );
      },
      cellTitle: (line) =>
        [
          line.minutes !== null && line.workedMinutes !== null && line.minutes > line.workedMinutes
            ? format(g.aboveWorked, { worked: hours(line.workedMinutes) })
            : null,
          original(line),
        ]
          .filter(Boolean)
          .join(" · ") || undefined,
    },
    {
      id: "productive",
      header: g["col.productive"],
      title: g["col.productive.title"],
      width: 50,
      align: "end",
      cell: (line) => time(line.productiveMinutes),
    },
    c.amounts && {
      id: "rate",
      header: g["col.rate"],
      title: g["col.rate.title"],
      width: 62,
      align: "end",
      cell: (line) => (line.rate === null ? "" : number(line.rate, 2)),
      cellTitle: (line) => (line.rate === null ? undefined : money(line.rate, lineCurrency(line))),
    },
    c.amounts && {
      id: "value",
      header: g["col.value"],
      width: 80,
      align: "end",
      cellClassName: struck,
      cell: (line) =>
        line.value === null
          ? ""
          : lineCurrency(line) !== c.currency
            ? money(line.value, lineCurrency(line))
            : number(line.value, 2),
      cellTitle: (line) => {
        if (line.value === null) return undefined;
        const parts = [money(line.value, lineCurrency(line))];
        if (line.factor !== 1 && lineCurrency(line) !== c.currency)
          parts.push(
            format(m.lineConverted, {
              rate: String(line.factor),
              amount: money(convertedValue(line.value, line.factor), c.currency),
            }),
          );
        const o = original(line);
        if (o) parts.push(o);
        return parts.join(" · ");
      },
    },
    {
      id: "situation",
      header: g["col.situation"],
      width: 72,
      cell: (line) =>
        line.state === "NonBillable" ? (
          <Badge tone="neutral" className="px-1.5 py-0 text-[10px]" title={g.nonBillable}>
            <span aria-hidden>{g.nonBillableShort}</span>
            <span className="sr-only">{g.nonBillable}</span>
          </Badge>
        ) : (
          <span className="text-muted-foreground">{g.billable}</span>
        ),
    },
    c.shown.has("worker") && {
      id: "worker",
      header: g["col.worker"],
      width: 140,
      cell: (line) => <span className="truncate">{line.workedBy ?? ""}</span>,
      cellTitle: (line) => line.workedBy ?? undefined,
    },
    c.shown.has("invoiceCategory") && {
      id: "invoiceCategory",
      header: g["col.invoiceCategory"],
      width: 110,
      cell: (line) => (line.invoiceCategoryId ? (c.categories.get(line.invoiceCategoryId)?.code ?? "") : ""),
      cellTitle: (line) => (line.invoiceCategoryId ? c.categories.get(line.invoiceCategoryId)?.name : undefined),
    },
    c.shown.has("approval") && {
      id: "approval",
      header: g["col.approval"],
      width: 90,
      cell: (line) => {
        const value = reviewStates(line.reviewState).approval;
        return value ? reviewLabel(m, "approval", value) : "";
      },
    },
    c.shown.has("billingReview") && {
      id: "billingReview",
      header: g["col.billingReview"],
      width: 120,
      cell: (line) => {
        const value = reviewStates(line.reviewState).billingReview;
        return value ? reviewLabel(m, "billingReview", value) : "";
      },
    },
    c.amounts &&
      c.shown.has("originalValue") && {
        id: "originalValue",
        header: g["col.originalValue"],
        width: 90,
        align: "end",
        cell: (line) => {
          const value = line.edited && line.originalValue !== null ? line.originalValue : line.value;
          return value === null ? "" : number(value, 2);
        },
      },
    c.shown.has("id") && {
      id: "id",
      header: g["col.id"],
      width: 80,
      cell: (line) => <span className="truncate font-mono text-[10px]">{line.id.slice(0, 8)}</span>,
      cellTitle: (line) => line.id,
    },
  ];
  return columns.filter((x): x is GridColumn<PrebillLine> => x !== false);
}

/** What a line bills, in words: time, an instalment, a minimum-fee or cap line with its period. */
function kindLabel(
  line: PrebillLine,
  m: PrebillMessages,
  format: (text: string, values: Record<string, string>) => string,
  date: (iso: string) => string,
): string {
  const period = (value: string | null) => {
    const [from, to] = (value ?? "").split("/");
    return from && to ? `${date(from)} – ${date(to)}` : "";
  };
  if (line.kind === "TimeInFixedFee") return m.includedInFixedFee;
  if (line.kind === "ExcessAllowance") {
    const a = minimumOf(line.instalment);
    return format(a?.late ? m.kindExcessLate : m.kindExcessAllowance, { period: period(a?.period ?? null) });
  }
  if (line.kind === "InvoiceCapExcess") return m.kindInvoiceCapExcess;
  if (line.kind === "CarriedBalanceDraw") return m.kindCarriedBalanceDraw;
  if (line.kind === "OverallCapExcess") return m.kindOverallCapExcess;
  if (line.kind === "MinimumAdjustment") {
    const a = minimumOf(line.instalment);
    // Late entries of a billed period: what they add to it. Without amounts the sign isn't known: a plain minimum only ever
    // tops up; the other calculations say "adjustment".
    const text = a?.late
      ? m.kindMinimumLate
      : line.value !== null && line.value < 0
        ? a?.variant === "MinimumDiscount"
          ? m.kindMinimumDiscount
          : m.kindMinimumAdjustment
        : line.value !== null || a?.variant === "Plain"
          ? m.kindMinimumComplement
          : m.kindMinimumAdjustment;
    return format(text, { period: period(a?.period ?? null) });
  }
  if (line.kind === "Instalment") {
    const i = instalmentOf(line.instalment);
    const head = i?.number ? format(m.kindInstalment, { number: String(i.number) }) : m.kindInstalmentNoNumber;
    return i?.description ? `${head} – ${i.description}` : head;
  }
  return m.kindTime;
}

function reviewLabel(m: PrebillMessages, kind: "approval" | "billingReview", value: string): string {
  const key = `${kind}.${value}` as keyof PrebillMessages;
  return key in m ? m[key] : value;
}

/** "1 lançamento" or "{n} lançamentos", in the totals row or a Matter's title row. */
function linesText(
  g: GridLineMessages,
  format: (text: string, values: Record<string, string>) => string,
  count: (value: number) => string,
  n: number,
  where: "totals" | "group",
): string {
  if (n === 1) return where === "totals" ? g.totalsLinesOne : g.groupLinesOne;
  return format(where === "totals" ? g.totalsLines : g.groupLines, { n: count(n) });
}
